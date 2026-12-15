using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ZedNemesis
{
    internal sealed class NemesisBurstLine
    {
        public GameObject Go;
        public LineRenderer Lr;
        public Vector2 From;
        public Vector2 To;
        public Vector2 Mid;
        public bool Curved;
        public float Elapsed;
        public float Duration;
        public float StartW;
    }

    internal sealed class NemesisLobProjectile
    {
        public int Kind; // 0 = acid globule, 1 = EMP grenade, 2 = 40mm frag grenade, 3 = tactical smoke
        public Vector2 StartPos;
        public Vector2 EndPos;
        public float Elapsed;
        public float Duration;
        public float ArcHeight;
        public int StandVz;
        public SByte ZLevel;
        public float DamageScale;
        public int AttackerCamp;
        public BasicCharacterController Attacker;
        public GameObject Go;
        public SpriteRenderer Sr;
        public LineRenderer Trail;
        public LineRenderer Ring;
        public float BlastRadius;
        public float SparkTimer;
    }

    internal static class NemesisCombatEffects
    {
        private static readonly List<NemesisBurstLine> _lines = new List<NemesisBurstLine>(32);
        private static readonly List<NemesisLobProjectile> _lobs = new List<NemesisLobProjectile>(16);
        private static readonly Dictionary<IntPtr, float> _lastBulletDirectTick = new Dictionary<IntPtr, float>();
        private static readonly Dictionary<IntPtr, float> _lastBulletVehTick = new Dictionary<IntPtr, float>();
        private static float _playerWindowStart = -10f;
        private static int _playerWindowHitCount;
        private static float _lastPlayerFeedbackTime = -10f;
        private static int _buildingLayer = -2;
        private static int _buildingOccLayer = -2;
        private static int _doorsLayer = -2;
        private static bool _sightMaskCached;
        private static int _cachedSightMask;

        internal static void ClearAll()
        {
            for (int i = 0; i < _lines.Count; i++)
            {
                if (_lines[i].Go != null) UnityEngine.Object.Destroy(_lines[i].Go);
            }
            _lines.Clear();
            _sightMaskCached = false;
            _cachedSightMask = 0;
            for (int i = 0; i < _lobs.Count; i++)
            {
                if (_lobs[i].Go != null) UnityEngine.Object.Destroy(_lobs[i].Go);
                if (_lobs[i].Ring != null && _lobs[i].Ring.gameObject != null) UnityEngine.Object.Destroy(_lobs[i].Ring.gameObject);
            }
            _lobs.Clear();
            _lastBulletDirectTick.Clear();
            _lastBulletVehTick.Clear();
            _playerWindowHitCount = 0;
            NemesisMechVfx.ClearAll();
        }

        internal static LineRenderer CreateWorldLine(string name, Color c0, Color c1, float width, int sortingLayerId, int layer, int order)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.startColor = c0;
            lr.endColor = c1;
            var mat = NemesisAssets.GetOrCreateLineMaterial();
            if (mat != null) lr.sharedMaterial = mat;
            lr.sortingLayerID = sortingLayerId;
            lr.sortingOrder = order;
            return lr;
        }

        internal static void SpawnTracer(Vector2 from, Vector2 to, Color c0, Color c1, float width, float duration, int layer, int sortLayerId)
        {
            var lr = CreateWorldLine("NemesisTracer", c0, c1, width, sortLayerId, layer, 450);
            lr.SetPosition(0, new Vector3(from.x, from.y, 0f));
            lr.SetPosition(1, new Vector3(to.x, to.y, 0f));
            _lines.Add(new NemesisBurstLine
            {
                Go = lr.gameObject,
                Lr = lr,
                From = from,
                To = to,
                Elapsed = 0f,
                Duration = duration,
                StartW = width,
            });
        }

        internal static void SpawnVoltArc(Vector2 from, Vector2 to, float duration, int layer, int sortLayerId)
        {
            var lr = CreateWorldLine("NemesisVoltArc", new Color(0.28f, 0.94f, 1f, 0.96f), new Color(0.92f, 1f, 1f, 0.96f), 0.08f, sortLayerId, layer, 460);
            lr.positionCount = 3;
            Vector2 perp = new Vector2(-(to.y - from.y), to.x - from.x);
            if (perp.sqrMagnitude > 1e-4f) perp.Normalize();
            Vector2 mid = (from + to) * 0.5f + perp * UnityEngine.Random.Range(-0.28f, 0.28f) + new Vector2(0f, 0.22f);
            lr.SetPosition(0, new Vector3(from.x, from.y, 0f));
            lr.SetPosition(1, new Vector3(mid.x, mid.y, 0f));
            lr.SetPosition(2, new Vector3(to.x, to.y, 0f));
            _lines.Add(new NemesisBurstLine
            {
                Go = lr.gameObject,
                Lr = lr,
                From = from,
                To = to,
                Mid = mid,
                Curved = true,
                Elapsed = 0f,
                Duration = duration,
                StartW = 0.08f,
            });
        }

        internal static void SpawnAcidGlobule(
            Vector2 start,
            Vector2 target,
            int standVz,
            SByte zLevel,
            float dmgScale,
            int layer,
            int sortLayerId,
            int attackerCamp = NemesisCatalog.CampBiotech,
            BasicCharacterController attacker = null)
        {
            var go = new GameObject("NemesisAcidGlobule");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            go.transform.position = new Vector3(start.x, start.y, 0f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = NemesisAssets.WhiteGlowDiscSprite;
            sr.color = new Color(0.58f, 1.0f, 0.20f, 0.95f);
            sr.sortingLayerID = sortLayerId;
            sr.sortingOrder = 440;
            go.transform.localScale = new Vector3(0.45f, 0.45f, 1f);

            var trail = go.AddComponent<LineRenderer>();
            trail.useWorldSpace = true;
            trail.positionCount = 2;
            trail.startWidth = 0.06f;
            trail.endWidth = 0.14f;
            trail.startColor = new Color(0.4f, 0.95f, 0.12f, 0.15f);
            trail.endColor = new Color(0.75f, 1f, 0.3f, 0.9f);
            var mat = NemesisAssets.GetOrCreateLineMaterial();
            if (mat != null) trail.sharedMaterial = mat;
            trail.sortingLayerID = sortLayerId;
            trail.sortingOrder = 438;
            trail.SetPosition(0, start);
            trail.SetPosition(1, start);

            _lobs.Add(new NemesisLobProjectile
            {
                Kind = 0,
                StartPos = start,
                EndPos = target,
                Elapsed = 0f,
                Duration = 0.62f,
                ArcHeight = 2.15f,
                StandVz = standVz,
                ZLevel = zLevel,
                DamageScale = dmgScale,
                AttackerCamp = attackerCamp,
                Attacker = attacker,
                Go = go,
                Sr = sr,
                Trail = trail,
            });
        }

        internal static void SpawnEmpGrenade(
            Vector2 start,
            Vector2 target,
            int standVz,
            SByte zLevel,
            float dmgScale,
            int layer,
            int sortLayerId,
            int attackerCamp = NemesisCatalog.CampIronOrder,
            BasicCharacterController attacker = null)
        {
            var go = new GameObject("NemesisEmpCanister");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            go.transform.position = new Vector3(start.x, start.y, 0f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = NemesisAssets.WhiteGlowDiscSprite;
            sr.color = new Color(0.72f, 0.96f, 1.0f, 0.98f);
            sr.sortingLayerID = sortLayerId;
            sr.sortingOrder = 445;
            go.transform.localScale = new Vector3(0.22f, 0.22f, 1f);

            // Disable continuous slime-like trail on EMP canisters; use crisp electric spark arcs in Tick()
            _lobs.Add(new NemesisLobProjectile
            {
                Kind = 1,
                StartPos = start,
                EndPos = target,
                Elapsed = 0f,
                Duration = 0.44f,
                ArcHeight = 0.58f,
                StandVz = standVz,
                ZLevel = zLevel,
                DamageScale = dmgScale,
                AttackerCamp = attackerCamp,
                Attacker = attacker,
                Go = go,
                Sr = sr,
                Trail = null,
                SparkTimer = 0.04f,
            });
        }

        internal static void SpawnFragGrenade(
            Vector2 start,
            Vector2 target,
            int standVz,
            SByte zLevel,
            float dmgScale,
            int layer,
            int sortLayerId,
            int attackerCamp = NemesisCatalog.CampIronOrder,
            BasicCharacterController attacker = null,
            float duration = 1.05f,
            float radius = 3.25f)
        {
            var go = new GameObject("NemesisFragGrenade");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            go.transform.position = new Vector3(start.x, start.y, 0f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = NemesisAssets.WhiteGlowDiscSprite;
            sr.color = new Color(1.0f, 0.46f, 0.16f, 0.98f);
            sr.sortingLayerID = sortLayerId;
            sr.sortingOrder = 446;
            go.transform.localScale = new Vector3(0.24f, 0.24f, 1f);

            var trail = CreateWorldLine("NemesisFragTrail", new Color(1.0f, 0.65f, 0.22f, 0.85f), new Color(1f, 0.35f, 0.12f, 0.15f), 0.07f, sortLayerId, layer, 440);
            trail.SetPosition(0, start);
            trail.SetPosition(1, start);

            var ring = CreateBlastRingLine(target, radius, new Color(1.0f, 0.24f, 0.16f, 0.85f), sortLayerId, layer);

            _lobs.Add(new NemesisLobProjectile
            {
                Kind = 2,
                StartPos = start,
                EndPos = target,
                Elapsed = 0f,
                Duration = Mathf.Max(0.55f, duration),
                ArcHeight = 2.35f,
                StandVz = standVz,
                ZLevel = zLevel,
                DamageScale = dmgScale,
                AttackerCamp = attackerCamp,
                Attacker = attacker,
                Go = go,
                Sr = sr,
                Trail = trail,
                Ring = ring,
                BlastRadius = radius,
            });
        }

        internal static void SpawnTacticalSmoke(
            Vector2 start,
            Vector2 target,
            int standVz,
            SByte zLevel,
            int layer,
            int sortLayerId,
            int attackerCamp = NemesisCatalog.CampIronOrder,
            BasicCharacterController attacker = null)
        {
            var go = new GameObject("NemesisSmokeGrenade");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            go.transform.position = new Vector3(start.x, start.y, 0f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = NemesisAssets.WhiteGlowDiscSprite;
            sr.color = new Color(0.76f, 0.84f, 0.88f, 0.95f);
            sr.sortingLayerID = sortLayerId;
            sr.sortingOrder = 445;
            go.transform.localScale = new Vector3(0.20f, 0.20f, 1f);

            var trail = CreateWorldLine("NemesisSmokeTrail", new Color(0.78f, 0.86f, 0.88f, 0.65f), new Color(0.78f, 0.86f, 0.88f, 0.10f), 0.11f, sortLayerId, layer, 439);
            trail.SetPosition(0, start);
            trail.SetPosition(1, start);

            _lobs.Add(new NemesisLobProjectile
            {
                Kind = 3,
                StartPos = start,
                EndPos = target,
                Elapsed = 0f,
                Duration = 0.58f,
                ArcHeight = 1.65f,
                StandVz = standVz,
                ZLevel = zLevel,
                DamageScale = 1f,
                AttackerCamp = attackerCamp,
                Attacker = attacker,
                Go = go,
                Sr = sr,
                Trail = trail,
                BlastRadius = 2.8f,
            });
        }

        private static LineRenderer CreateBlastRingLine(Vector2 center, float radius, Color color, int sortLayerId, int layer)
        {
            const int segs = 28;
            var lr = CreateWorldLine("NemesisBlastRing", color, color, 0.08f, sortLayerId, layer, 436);
            lr.positionCount = segs + 1;
            for (int i = 0; i <= segs; i++)
            {
                float a = (i * Mathf.PI * 2f) / segs;
                lr.SetPosition(i, new Vector3(center.x + Mathf.Cos(a) * radius, center.y + Mathf.Sin(a) * radius, 0f));
            }
            return lr;
        }

        internal static void Tick(float dt)
        {
            for (int i = _lines.Count - 1; i >= 0; i--)
            {
                var l = _lines[i];
                l.Elapsed += dt;
                if (l.Elapsed >= l.Duration || l.Lr == null)
                {
                    if (l.Go != null) UnityEngine.Object.Destroy(l.Go);
                    _lines.RemoveAt(i);
                    continue;
                }
                float fade = 1f - (l.Elapsed / l.Duration);
                l.Lr.startWidth = l.StartW * fade;
                l.Lr.endWidth = l.StartW * fade;
            }

            for (int i = _lobs.Count - 1; i >= 0; i--)
            {
                var p = _lobs[i];
                p.Elapsed += dt;
                float u = Mathf.Clamp01(p.Elapsed / p.Duration);
                Vector2 cur = Vector2.Lerp(p.StartPos, p.EndPos, u) + new Vector2(0f, Mathf.Sin(u * Mathf.PI) * p.ArcHeight);
                float pu = Mathf.Max(0f, u - 0.12f);
                Vector2 prev = Vector2.Lerp(p.StartPos, p.EndPos, pu) + new Vector2(0f, Mathf.Sin(pu * Mathf.PI) * p.ArcHeight);

                if (p.Go != null)
                {
                    p.Go.transform.position = new Vector3(cur.x, cur.y, 0f);
                }
                if (p.Trail != null)
                {
                    p.Trail.SetPosition(0, new Vector3(prev.x, prev.y, 0f));
                    p.Trail.SetPosition(1, new Vector3(cur.x, cur.y, 0f));
                }

                if (p.Kind == 1 && u < 0.98f)
                {
                    p.SparkTimer -= dt;
                    if (p.SparkTimer <= 0f && p.Sr != null)
                    {
                        p.SparkTimer = 0.10f;
                        Vector2 jitter = UnityEngine.Random.insideUnitCircle.normalized * 0.34f;
                        SpawnVoltArc(cur, cur + jitter, 0.12f, p.Go != null ? p.Go.layer : 0, p.Sr.sortingLayerID);
                    }
                }

                if (p.Ring != null)
                {
                    float pulse = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(p.Elapsed * 14f));
                    Color rc = new Color(1.0f, 0.22f + 0.28f * (1f - u), 0.14f, 0.45f + 0.50f * pulse);
                    p.Ring.startColor = rc;
                    p.Ring.endColor = rc;
                    float rw = 0.06f + 0.07f * pulse;
                    p.Ring.startWidth = rw;
                    p.Ring.endWidth = rw;
                }

                if (u >= 1f)
                {
                    if (p.Kind == 0)
                    {
                        ImpactAcidGlobule(p.EndPos, p.StandVz, p.DamageScale, p.AttackerCamp, p.Attacker);
                    }
                    else if (p.Kind == 1)
                    {
                        DetonateEmpGrenade(p.EndPos, p.StandVz, p.DamageScale, p.AttackerCamp, p.Attacker);
                    }
                    else if (p.Kind == 2)
                    {
                        DetonateFragGrenade(p.EndPos, p.StandVz, p.ZLevel, p.DamageScale, p.BlastRadius > 0.5f ? p.BlastRadius : 3.25f, p.AttackerCamp, p.Attacker);
                    }
                    else if (p.Kind == 3)
                    {
                        DetonateTacticalSmoke(p.EndPos);
                    }
                    if (p.Ring != null && p.Ring.gameObject != null) UnityEngine.Object.Destroy(p.Ring.gameObject);
                    if (p.Go != null) UnityEngine.Object.Destroy(p.Go);
                    _lobs.RemoveAt(i);
                }
            }
            NemesisMechVfx.Tick(dt);
        }

        private static void ImpactAcidGlobule(
            Vector2 pos,
            int standVz,
            float dmgScale,
            int attackerCamp,
            BasicCharacterController attacker)
        {
            NemesisAcidPool.Spawn(pos, standVz, dmgScale, attackerCamp, attacker);

            var gc = GameController.instance;
            if (gc == null) return;

            NemesisHumanUnit attUnit = null;
            if (attacker != null) NemesisHumanUnit.TryGet(attacker, out attUnit);

            var player = gc.playerCharacter;
            if (player != null && !player.deadFlag && Mathf.Abs(player.standVz - standVz) <= 1)
            {
                if (NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(attackerCamp, player, attUnit))
                {
                    if (player.isDriving && player.drivingVehicle != null)
                    {
                        var veh = player.drivingVehicle;
                        Vector2 closest = veh.transform.position;
                        try { closest = veh.GetClosestBodyPoint(pos); } catch { }
                        if (Vector2.Distance(pos, closest) <= 2.65f && HasLineOfSight(pos, closest))
                        {
                            NemesisManager.ApplyAcidSlow(veh, 1.8f);
                            ApplyDamageToPlayerOrVehicle(220f * dmgScale, 0f, closest, Vector2.zero, attacker, 3);
                        }
                    }
                    else
                    {
                        Vector2 pPos = player.transform.position;
                        if (Vector2.Distance(pos, pPos) <= 2.55f && HasLineOfSight(pos, pPos))
                        {
                            ApplyDamageToPlayerOrVehicle(0f, 13f * dmgScale, pos, Vector2.zero, attacker, 2);
                        }
                    }
                }
            }

            var chars = gc.characterList;
            if (chars != null)
            {
                for (int i = 0; i < chars.Count; i++)
                {
                    var ch = chars[i];
                    if (ch == null || ch.deadFlag || ch == player || ch == attacker) continue;
                    if (Mathf.Abs(ch.standVz - standVz) > 1) continue;
                    if (!NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(attackerCamp, ch, attUnit)) continue;
                    Vector2 cPos = ch.transform.position;
                    if (Vector2.Distance(pos, cPos) <= 2.55f && HasLineOfSight(pos, cPos))
                    {
                        ApplyDamageToAnyCharacter(ch, 0f, 18f * dmgScale, pos, Vector2.zero, attacker, 2);
                    }
                }
            }
        }

        internal static void DetonateEmpGrenade(
            Vector2 pos,
            int standVz,
            float dmgScale,
            int attackerCamp = NemesisCatalog.CampIronOrder,
            BasicCharacterController attacker = null)
        {
            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipEmpBlast, pos, 0.72f);
            try { GameController.instance?.SonarWaveEffect(pos, 3.8f, 20f, 5f, 0.65f, 0.35f, true); } catch { }

            NemesisRenderHelper.ResolveFxLayerAndSorting(out int fxLayer, out int fxSortId, out _);
            for (int k = 0; k < 4; k++)
            {
                float ang = (k * 90f + 35f) * Mathf.Deg2Rad;
                Vector2 tip = pos + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 2.25f;
                SpawnVoltArc(pos, tip, 0.22f, fxLayer, fxSortId);
            }

            var gc = GameController.instance;
            if (gc == null) return;
            NemesisHumanUnit attUnit = null;
            if (attacker != null) NemesisHumanUnit.TryGet(attacker, out attUnit);

            var player = gc.playerCharacter;
            if (player != null && !player.deadFlag && Mathf.Abs(player.standVz - standVz) <= 1)
            {
                if (NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(attackerCamp, player, attUnit))
                {
                    if (player.isDriving && player.drivingVehicle != null)
                    {
                        var veh = player.drivingVehicle;
                        Vector2 closest = veh.transform.position;
                        try { closest = veh.GetClosestBodyPoint(pos); } catch { }
                        if (Vector2.Distance(pos, closest) <= 3.8f && HasLineOfSight(pos, closest))
                        {
                            NemesisManager.ApplyEmpSlow(veh, 3.0f);
                            ApplyDamageToPlayerOrVehicle(180f * dmgScale, 12f * dmgScale, closest, Vector2.zero, attacker);
                            NemesisManager.ShowAlertToast("【警告】遭敌方 EMP 电磁脉冲命中，机甲动力系统过载减速 3 秒！", true);
                        }
                    }
                    else
                    {
                        Vector2 pPos = player.transform.position;
                        if (Vector2.Distance(pos, pPos) <= 3.6f && HasLineOfSight(pos, pPos))
                        {
                            ApplyDamageToPlayerOrVehicle(0f, 11f * dmgScale, pos, Vector2.zero, attacker);
                        }
                    }
                }
            }

            // Affect rival AI factions / mutants within EMP blast radius
            var chars = gc.characterList;
            if (chars != null)
            {
                for (int i = 0; i < chars.Count; i++)
                {
                    var ch = chars[i];
                    if (ch == null || ch.deadFlag || ch == player || ch == attacker) continue;
                    if (Mathf.Abs(ch.standVz - standVz) > 1) continue;
                    if (!NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(attackerCamp, ch, attUnit)) continue;
                    Vector2 cPos = ch.transform.position;
                    if (Vector2.Distance(pos, cPos) <= 3.6f && HasLineOfSight(pos, cPos))
                    {
                        ApplyDamageToAnyCharacter(ch, 0f, 24f * dmgScale, pos, Vector2.zero, attacker, 3);
                    }
                }
            }
        }

        internal static void DetonateFragGrenade(
            Vector2 pos,
            int standVz,
            SByte zLevel,
            float dmgScale,
            float radius = 3.25f,
            int attackerCamp = NemesisCatalog.CampIronOrder,
            BasicCharacterController attacker = null)
        {
            try
            {
                var exp = NemesisAssets.GetCachedExplosionPrefab();
                if (exp != null)
                {
                    FactoryMechEffects.Explosion(exp, pos, null, 0.72f, zLevel, true, false, 0f, 0.14f, false);
                }
            }
            catch { }
            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipSacDetonate, pos, 0.78f);
            try { GameController.instance?.SonarWaveEffect(pos, radius + 1.2f, 24f, 6f, 0.55f, 0.30f, true); } catch { }

            NemesisCitadelRuntime.TryDamageStructuresFromExplosion(pos, radius + 0.8f, 180f * dmgScale);
            NemesisTacticalProps.ApplyExplosionDamage(pos, radius + 0.8f, 180f * dmgScale, attacker);

            var gc = GameController.instance;
            if (gc == null) return;
            NemesisHumanUnit attUnit = null;
            if (attacker != null) NemesisHumanUnit.TryGet(attacker, out attUnit);

            var player = gc.playerCharacter;
            if (player != null && !player.deadFlag && Mathf.Abs(player.standVz - standVz) <= 1)
            {
                if (NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(attackerCamp, player, attUnit))
                {
                    if (player.isDriving && player.drivingVehicle != null)
                    {
                        var veh = player.drivingVehicle;
                        Vector2 closest = veh.transform.position;
                        try { closest = veh.GetClosestBodyPoint(pos); } catch { }
                        float d = Vector2.Distance(pos, closest);
                        if (d <= radius + 0.6f && HasLineOfSight(pos, closest))
                        {
                            float falloff = Mathf.Clamp(1f - d / (radius + 1.4f), 0.35f, 1f);
                            Vector2 push = (closest - pos).sqrMagnitude > 1e-4f ? (closest - pos).normalized : Vector2.right;
                            ApplyDamageToPlayerOrVehicle(230f * dmgScale * falloff, 14f * dmgScale * falloff, closest, push * 210f, attacker, 4);
                        }
                    }
                    else
                    {
                        Vector2 pPos = player.transform.position;
                        float d = Vector2.Distance(pos, pPos);
                        if (d <= radius && HasLineOfSight(pos, pPos))
                        {
                            float falloff = Mathf.Clamp(1f - d / (radius + 0.8f), 0.35f, 1f);
                            Vector2 push = (pPos - pos).sqrMagnitude > 1e-4f
                                ? (pPos - pos).normalized
                                : Vector2.right;
                            ApplyDamageToPlayerOrVehicle(0f, 22f * dmgScale * falloff, pos, push * 180f, attacker, 4);
                        }
                    }
                }
            }

            var chars = gc.characterList;
            if (chars != null)
            {
                for (int i = 0; i < chars.Count; i++)
                {
                    var ch = chars[i];
                    if (ch == null || ch.deadFlag || ch == player || ch == attacker) continue;
                    if (Mathf.Abs(ch.standVz - standVz) > 1) continue;
                    if (!NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(attackerCamp, ch, attUnit)) continue;
                    Vector2 cPos = ch.transform.position;
                    float d = Vector2.Distance(pos, cPos);
                    if (d <= radius && HasLineOfSight(pos, cPos))
                    {
                        float falloff = Mathf.Clamp(1f - d / (radius + 0.8f), 0.40f, 1f);
                        Vector2 push = (cPos - pos).sqrMagnitude > 1e-4f
                            ? (cPos - pos).normalized
                            : Vector2.right;
                        ApplyDamageToAnyCharacter(ch, 195f * dmgScale * falloff, 24f * dmgScale * falloff, pos, push * 190f, attacker, 4);
                    }
                }
            }
        }

        internal static void DetonateTacticalSmoke(Vector2 pos)
        {
            try { GameController.instance?.SonarWaveEffect(pos, 3.2f, 12f, 4f, 0.55f, 0.35f, true); } catch { }
            NemesisRenderHelper.ResolveFxLayerAndSorting(out int layer, out int sortId, out _);
            SpawnTracer(pos + new Vector2(-1.4f, 0.1f), pos + new Vector2(1.4f, 0.7f),
                new Color(0.75f, 0.84f, 0.86f, 0.72f), new Color(0.85f, 0.92f, 0.94f, 0.12f),
                1.1f, 0.75f, layer, sortId);
            SpawnTracer(pos + new Vector2(-1.0f, 0.7f), pos + new Vector2(1.1f, -0.3f),
                new Color(0.72f, 0.82f, 0.85f, 0.68f), new Color(0.85f, 0.92f, 0.94f, 0.10f),
                0.95f, 0.80f, layer, sortId);
        }

        internal static float GetWeakpointCataclysmComp()
        {
            try
            {
                float dt = CataclysmLevel.DamageTakenFloat;
                if (dt > 0.05f && dt < 0.99f)
                {
                    return Mathf.Clamp(1.0f / Mathf.Max(0.40f, dt), 1.0f, 1.85f);
                }
            }
            catch { }
            return 1.0f;
        }

        internal static CharacterBodyPart PickAnyBodyPart(BasicCharacterController ch)
        {
            if (ch == null) return null;
            try
            {
                var hum = ch.TryCast<HumanCharacterController>();
                if (hum != null)
                {
                    var tp = hum.torseBodyparts;
                    if (tp != null)
                    {
                        for (int i = 0; i < tp.Length; i++)
                        {
                            if (tp[i] != null && !tp[i].IsClothingBodyPart) return tp[i];
                        }
                        if (tp.Length > 0 && tp[0] != null) return tp[0];
                    }
                }
                var all = ch.characterBodyParts;
                if (all != null)
                {
                    Transform torseTf = null;
                    Transform headTf = null;
                    try { torseTf = ch.torseTransform; headTf = ch.headTransform; } catch { }

                    if (torseTf != null)
                    {
                        for (int i = 0; i < all.Length; i++)
                        {
                            var bp = all[i];
                            if (bp == null || bp.IsClothingBodyPart || bp.transform == null) continue;
                            if (bp.transform.Pointer == torseTf.Pointer || bp.transform.IsChildOf(torseTf))
                                return bp;
                        }
                    }
                    if (headTf != null)
                    {
                        for (int i = 0; i < all.Length; i++)
                        {
                            var bp = all[i];
                            if (bp == null || bp.IsClothingBodyPart || bp.transform == null) continue;
                            if (bp.transform.Pointer == headTf.Pointer || bp.transform.IsChildOf(headTf))
                                return bp;
                        }
                    }
                    for (int i = 0; i < all.Length; i++)
                    {
                        if (all[i] != null && !all[i].IsClothingBodyPart) return all[i];
                    }
                    if (all.Length > 0) return all[0];
                }
            }
            catch { }
            return null;
        }

        private static void EnsureSightLayersAndMask()
        {
            if (_buildingLayer == -2) _buildingLayer = LayerMask.NameToLayer("Building");
            if (_buildingOccLayer == -2) _buildingOccLayer = LayerMask.NameToLayer("BuildingOcc");
            if (_doorsLayer == -2) _doorsLayer = LayerMask.NameToLayer("Doors");
            if (!_sightMaskCached)
            {
                _sightMaskCached = true;
                try
                {
                    _cachedSightMask = GameConfigs.aiCharacterSightBlockLayerMask | GameConfigs.sightOccLayerMask;
                }
                catch { _cachedSightMask = 0; }
            }
        }

        internal static bool IsOpaqueWallOrDoorCollider(Collider2D col)
        {
            if (col == null || col.isTrigger) return false;
            if (NemesisTacticalProps.IsOurSandbagCollider(col)) return false;
            if (NemesisCitadelBuildings.IsBuildingWallCollider(col)) return true;

            EnsureSightLayersAndMask();
            int layer = col.gameObject.layer;
            if (layer < 0) return false;
            if (layer == _buildingLayer || layer == _doorsLayer || layer == _buildingOccLayer) return true;
            if (_cachedSightMask != 0 && (_cachedSightMask & (1 << layer)) != 0)
            {
                // Ignore dynamic characters and deployed props unless explicitly marked as opaque walls
                if (col.GetComponentInParent<BasicCharacterController>() != null) return false;
                return true;
            }
            return false;
        }

        internal static bool HasLineOfSight(Vector2 from, Vector2 to)
        {
            Vector2 d = to - from;
            float dist = d.magnitude;
            if (dist < 0.25f) return true;
            try
            {
                Vector2 rayStart = from + new Vector2(0f, 0.25f);
                Vector2 rayDelta = to - rayStart;
                float rayDist = rayDelta.magnitude;
                if (rayDist < 0.15f) return true;
                var hits = Physics2D.RaycastAll(rayStart, rayDelta / rayDist, Mathf.Max(0.05f, rayDist - 0.08f));
                if (hits != null)
                {
                    for (int i = 0; i < hits.Length; i++)
                    {
                        if (IsOpaqueWallOrDoorCollider(hits[i].collider))
                        {
                            return false;
                        }
                    }
                }
            }
            catch { }
            return true;
        }

        internal static bool TraceSightWallHit(Vector2 from, Vector2 to, out Vector2 hitPoint)
        {
            hitPoint = to;
            Vector2 rayStart = from + new Vector2(0f, 0.25f);
            Vector2 d = to - rayStart;
            float dist = d.magnitude;
            if (dist < 0.15f) return false;
            try
            {
                var hits = Physics2D.RaycastAll(rayStart, d / dist, Mathf.Max(0.05f, dist - 0.05f));
                if (hits != null && hits.Length > 0)
                {
                    float bestDist = float.MaxValue;
                    bool found = false;
                    for (int i = 0; i < hits.Length; i++)
                    {
                        var col = hits[i].collider;
                        if (!IsOpaqueWallOrDoorCollider(col)) continue;
                        if (hits[i].distance < bestDist)
                        {
                            bestDist = hits[i].distance;
                            hitPoint = hits[i].point;
                            found = true;
                        }
                    }
                    return found;
                }
            }
            catch { }
            return false;
        }

        private static bool IsPlayerCheatGodMode()
        {
            try { return GameConfigs.playerGodMode || GameConfigs.playerInvincible; }
            catch { return false; }
        }

        internal static float ApplySoftBurstWindowCap(
            ref float winStart,
            ref float winOut,
            float incomingDmg,
            float softCap,
            float hardCap,
            float windowSec = 1.0f)
        {
            if (incomingDmg <= 0.05f) return incomingDmg;
            windowSec = Mathf.Max(0.15f, windowSec);
            softCap = Mathf.Max(1f, softCap);
            hardCap = Mathf.Max(softCap * 1.15f, hardCap);

            float now = Time.time;
            if (now - winStart >= windowSec || winStart < 0f)
            {
                winStart = now;
                winOut = 0f;
            }

            float rem = incomingDmg;
            float outDmg = 0f;

            // Tier 1: full unattenuated damage up to 1s softCap
            if (winOut < softCap)
            {
                float fullRoom = Mathf.Max(0f, softCap - winOut);
                float take1 = Mathf.Min(rem, fullRoom);
                outDmg += take1;
                rem -= take1;
            }

            // Tier 2: progressive 0.25x damping between softCap and hardCap
            if (rem > 0f)
            {
                float curOut = winOut + outDmg;
                if (curOut < hardCap)
                {
                    float midRoom = Mathf.Max(0f, hardCap - curOut);
                    float rawNeed = midRoom / 0.25f;
                    float take2 = Mathf.Min(rem, rawNeed);
                    outDmg += take2 * 0.25f;
                    rem -= take2;
                }
            }

            // Tier 3: strict monotonic 0.06x overload tail above hardCap (high DPS stays faster, never melts in 1s)
            if (rem > 0f)
            {
                outDmg += rem * 0.06f;
            }

            winOut += outDmg;
            return outDmg;
        }

        internal static bool IsVanillaHostileHuman(BasicCharacterController ch)
        {
            if (ch == null || ch.deadFlag) return false;
            var hum = ch.TryCast<HumanCharacterController>();
            if (hum == null || hum.isPlayer) return false;
            var player = GameController.instance?.playerCharacter;
            if (player != null && hum.Pointer == player.Pointer) return false;
            if (NemesisHumanUnit.TryGet(hum, out _) || NemesisUnitController.TryGet(hum, out _)) return false;
            try { if (BasicCharacterController.IsPlayerSideCharacter(hum)) return false; } catch { }

            try
            {
                if (hum.characterData != null && CharacterData.IsHostileCamp(hum.characterData.camp)) return true;
            }
            catch { }
            try
            {
                var agent = hum.GetComponent<GOAPAgent>();
                if (agent != null)
                {
                    if (agent.isBanditAgent) return true;
                    if (agent.npcData != null && agent.npcData.isBandit) return true;
                }
            }
            catch { }
            return false;
        }

        internal static float FilterVanillaHostileHumanIncomingDamage(
            HumanCharacterController hum,
            float incomingDmg,
            int armorPenetration,
            float partDmgFloat = 1.0f)
        {
            if (hum == null || hum.deadFlag || incomingDmg <= 0.05f) return incomingDmg;
            float multCfg = ZedNemesisPlugin.CfgVanillaHumanHpMultiplier != null
                ? Mathf.Clamp(ZedNemesisPlugin.CfgVanillaHumanHpMultiplier.Value, 1.0f, 6.0f)
                : 2.2f;
            float apFactor = armorPenetration <= 1
                ? 0.80f
                : (armorPenetration == 2 ? 0.96f : (armorPenetration == 3 ? 1.08f : 1.15f));
            float filtered = (incomingDmg / multCfg) * apFactor;

            float pMul = partDmgFloat > 0.05f ? partDmgFloat : 1.0f;
            bool isHead = pMul > 1.15f;
            float maxHp = hum.maxHP > 1f ? hum.maxHP : 300f;
            if (armorPenetration < 4)
            {
                float capRatio = armorPenetration <= 1
                    ? (isHead ? 0.65f : 0.45f)
                    : (armorPenetration == 2
                        ? (isHead ? 0.90f : 0.55f)
                        : (isHead ? 1.10f : 0.72f));
                float actualCap = maxHp * capRatio;
                if (filtered * pMul > actualCap)
                {
                    filtered = actualCap / pMul;
                }
            }
            return Mathf.Max(Mathf.Min(incomingDmg, 4.0f), filtered);
        }

        internal static float ComputePlayerBurstDampener()
        {
            float now = Time.unscaledTime;
            if (now - _playerWindowStart > 0.35f)
            {
                _playerWindowStart = now;
                _playerWindowHitCount = 1;
                return 1.00f;
            }
            _playerWindowHitCount++;
            if (_playerWindowHitCount == 2) return 0.55f;
            return 0.30f;
        }

        internal static float ComputeVanillaHostileBulletScale()
        {
            float baseMul = ZedNemesisPlugin.CfgVanillaHumanDamageMultiplier != null
                ? Mathf.Clamp(ZedNemesisPlugin.CfgVanillaHumanDamageMultiplier.Value, 0.15f, 1.25f)
                : 0.45f;
            return Mathf.Clamp(baseMul * ComputePlayerBurstDampener(), 0.08f, 1.25f);
        }

        internal static void ApplyDirectPlayerHpDelta(
            HumanCharacterController player,
            float footDamage,
            float hpBefore,
            CharacterBodyPart part,
            Vector2 hitPos,
            Vector2 knockForce,
            int armorPenetration)
        {
            if (player == null || player.deadFlag || footDamage <= 0.05f) return;
            if (IsPlayerCheatGodMode()) return;

            float rawDef = 0f;
            try
            {
                rawDef = player.characterData != null
                    ? Mathf.Max(0f, player.characterData.totalDefenseGain)
                    : Mathf.Max(0f, player.m_totalDefenseGain);
            }
            catch { }

            float pierce = Mathf.Clamp01(armorPenetration * 0.16f);
            float effDef = rawDef * (1f - pierce);
            float reduction = Mathf.Clamp(effDef / (effDef + 95f), 0f, 0.68f);
            float expectedDrop = Mathf.Max(Mathf.Min(footDamage, 1.2f), footDamage * (1f - reduction));

            float actualDrop = Mathf.Max(0f, hpBefore - player.hp);
            if (actualDrop >= expectedDrop) return;

            float deficit = expectedDrop - actualDrop;
            float nextHp = player.hp - deficit;
            if (nextHp <= 0.05f)
            {
                player.hp = 0f;
                try
                {
                    if (player.characterData != null && player.characterData.characterStatusData != null)
                    {
                        player.characterData.characterStatusData.hp = 0f;
                    }
                    player.CharacterDead(hitPos, knockForce, false);
                }
                catch { }
                return;
            }

            player.hp = nextHp;
            try
            {
                if (player.characterData != null && player.characterData.characterStatusData != null)
                {
                    player.characterData.characterStatusData.hp = nextHp;
                }
            }
            catch { }

            // Gently sync limb feedback UI & audio without spamming every shotgun pellet
            try
            {
                if (part != null && player.characterData != null && player.characterData.bodypartsData != null)
                {
                    var bpd = player.characterData.bodypartsData.GetBodyPartDataByID(part.bodypartDataID);
                    if (bpd != null)
                    {
                        float floor = Mathf.Max(12f, bpd.maxHP * 0.22f);
                        if (bpd.hp > floor)
                        {
                            bpd.hp = Mathf.Max(floor, bpd.hp - deficit * 0.45f);
                        }
                    }
                    // Iron Law 2: _instance ONLY, never UI .instance!
                    var panel = CharacterBodyPartsPanel_OnHit._instance;
                    if (panel != null)
                    {
                        panel.BodyPartOnHit(part.bodypartDataID);
                    }
                }
            }
            catch { }

            if (Time.unscaledTime - _lastPlayerFeedbackTime >= 0.14f)
            {
                _lastPlayerFeedbackTime = Time.unscaledTime;
                try { player.PlayOnHitAudioClip(false); } catch { }
                try { CameraControl.instance?.SetCameraShake(Mathf.Clamp(deficit / 45f, 0.08f, 0.28f)); } catch { }
            }
        }

        internal static void OnNemesisBulletHitPlayer(
            BasicBullet bullet,
            NemesisHumanUnit unit,
            BasicCharacterController shooter,
            HumanCharacterController player,
            float hpBeforeVanillaHit,
            float origRawBulletDmg,
            Vector2 hitPos,
            bool vanillaAcceptedHit)
        {
            if (player == null || player.deadFlag || player.isDriving) return;
            if (shooter != null && !NemesisFactionDiplomacy.ShouldAllowAttackOnTarget(shooter, player)) return;
            if (unit != null && unit.Def != null && unit.Def.Faction == NemesisFaction.ObsidianMercs)
            {
                NemesisFactionDiplomacy.NotifyIronOrderToDefendPlayerFromMercs(unit.Squad, shooter, hitPos);
            }
            if (IsPlayerCheatGodMode()) return;

            if (shooter != null)
            {
                float now = Time.time;
                if (_lastBulletDirectTick.TryGetValue(shooter.Pointer, out float lastT) && (now - lastT) < 0.16f)
                {
                    return; // Prevent single-frame multi-pellet shotgun spikes
                }
                _lastBulletDirectTick[shooter.Pointer] = now;
            }

            float raw = origRawBulletDmg > 0.5f ? origRawBulletDmg : 0f;
            if (raw <= 0.5f && bullet != null)
            {
                try { if (bullet.realDamage > 0.5f) raw = bullet.realDamage; } catch { }
            }
            if (raw <= 0.5f) raw = 180f;

            float tierBase;
            if (raw <= 260f) tierBase = 6.2f;
            else if (raw <= 420f) tierBase = 8.2f;
            else if (raw <= 650f) tierBase = 10.8f;
            else tierBase = 15.5f;

            float scale = unit != null ? unit.DamageScale : 1f;
            int ap = (unit != null && unit.Def != null &&
                (unit.Def.Kind == NemesisKind.IronSniper || unit.Def.Kind == NemesisKind.MercMarksman))
                ? 4 : 2;
            float exoBleedThrough = vanillaAcceptedHit ? 1.0f : (ap >= 4 ? 0.78f : 0.45f);
            float footDamage = Mathf.Clamp(tierBase * scale * exoBleedThrough * ComputePlayerBurstDampener(), 1.5f, 22f);

            var part = PickAnyBodyPart(player);
            Vector2 dir = shooter != null ? (hitPos - (Vector2)shooter.transform.position).normalized : Vector2.right;
            ApplyDirectPlayerHpDelta(player, footDamage, hpBeforeVanillaHit, part, hitPos, dir * 95f, ap);
        }

        internal static void OnNemesisBulletHitVehicle(
            BasicBullet bullet,
            NemesisHumanUnit unit,
            BasicCharacterController shooter,
            BasicVehicle veh,
            Vector2 hitPos)
        {
            if (veh == null) return;
            var player = GameController.instance?.playerCharacter;
            if (player != null && player.isDriving && player.drivingVehicle == veh)
            {
                if (shooter != null && !NemesisFactionDiplomacy.ShouldAllowAttackOnTarget(shooter, player))
                {
                    return;
                }
                if (unit != null && unit.Def != null && unit.Def.Faction == NemesisFaction.ObsidianMercs)
                {
                    NemesisFactionDiplomacy.NotifyIronOrderToDefendPlayerFromMercs(unit.Squad, shooter, hitPos);
                }
                if (IsPlayerCheatGodMode()) return;
            }

            if (shooter != null)
            {
                float now = Time.time;
                if (_lastBulletVehTick.TryGetValue(shooter.Pointer, out float lastVehT) && (now - lastVehT) < 0.10f)
                {
                    return;
                }
                _lastBulletVehTick[shooter.Pointer] = now;
            }

            float raw = 20f;
            try { if (bullet != null && bullet.realDamage > 0.5f) raw = bullet.realDamage; } catch { }
            float scale = unit != null ? unit.DamageScale : 1f;

            float maxVehHp = (veh.bodyworkData != null && veh.bodyworkData.maxhp > 1f)
                ? veh.bodyworkData.maxhp
                : Mathf.Max(500f, veh.vehicleBodyWorkHP);

            // Add balanced AP hull pressure on heavy hulls and armored cars without shredding tanks instantaneously.
            float mult = maxVehHp >= 10000f ? 0.85f : (maxVehHp >= 3500f ? 0.45f : 0.22f);
            float extraHull = Mathf.Clamp(raw * mult * scale, 8f, maxVehHp >= 10000f ? 58f : 28f);

            float nextHp = Mathf.Max(0f, veh.vehicleBodyWorkHP - extraHull);
            veh.vehicleBodyWorkHP = nextHp;
            if (veh.bodyworkData != null) veh.bodyworkData.hp = nextHp;

            if (Time.unscaledTime - _lastPlayerFeedbackTime >= 0.14f)
            {
                _lastPlayerFeedbackTime = Time.unscaledTime;
                try { veh.ApplyRunOverJolt(hitPos, Mathf.Clamp(extraHull / 220f, 0.4f, 1.8f), true); } catch { }
                try { CameraControl.instance?.SetCameraShake(Mathf.Clamp(extraHull / 900f, 0.05f, 0.18f)); } catch { }
            }
        }

        internal static void FireBallisticFallbackShot(
            HumanCharacterController shooter,
            BasicRangedWeapon rw,
            Vector2 origin,
            Vector2 aimPos,
            BasicCharacterController primaryTarget,
            NemesisEnemyDef def,
            float dmgScale,
            int layer,
            int sortLayerId)
        {
            if (shooter == null || shooter.deadFlag) return;
            Vector2 diff = aimPos - origin;
            float maxDist = Mathf.Max(14f, (def != null ? def.SightRange : 22f));
            Vector2 dir = diff.sqrMagnitude > 1e-4f ? diff.normalized : Vector2.right;
            Vector2 endPt = origin + dir * Mathf.Min(maxDist, diff.magnitude + 1.5f);

            float baseFootDmg = 6.5f;
            float baseVehDmg = 28f;
            int ap = 2;
            AudioClip clip = NemesisAudioSynth.ClipP90Burst;

            if (def != null)
            {
                switch (def.TacticalSlot)
                {
                    case SquadTacticalSlot.OverwatchSniper:
                        baseFootDmg = 12.5f;
                        baseVehDmg = 72f;
                        ap = 4;
                        clip = NemesisAudioSynth.ClipBarrettBoom;
                        break;
                    case SquadTacticalSlot.HeavySuppressor:
                        baseFootDmg = 7.5f;
                        baseVehDmg = 34f;
                        ap = 3;
                        break;
                    case SquadTacticalSlot.VanguardRusher:
                        baseFootDmg = 8.5f;
                        baseVehDmg = 42f;
                        ap = 3;
                        break;
                }
            }

            try
            {
                AudioClip gunClip = rw != null ? rw.fireClip : null;
                if (gunClip != null) NemesisAudioSynth.PlayAt(gunClip, origin, 0.55f);
                else NemesisAudioSynth.PlayAt(clip, origin, 0.55f);
            }
            catch { }

            // Check wall obstruction
            if (!HasLineOfSight(origin, endPt))
            {
                SpawnTracer(origin, Vector2.Lerp(origin, endPt, 0.45f),
                    new Color(1f, 0.88f, 0.42f, 0.85f), new Color(1f, 0.50f, 0.15f, 0.25f),
                    0.05f, 0.10f, layer, sortLayerId);
                return;
            }

            // Check distant sandbag / tactical prop interception (close shooters <= 2.45m shoot cleanly over!)
            if (NemesisTacticalProps.TryInterceptEnemyFallbackRay(origin, ref endPt, shooter, baseFootDmg * dmgScale, ap >= 4))
            {
                SpawnTracer(origin, endPt,
                    new Color(1f, 0.90f, 0.45f, 0.92f), new Color(1f, 0.48f, 0.12f, 0.28f),
                    0.055f, 0.10f, layer, sortLayerId);
                return;
            }

            SpawnTracer(origin, endPt,
                new Color(1f, 0.90f, 0.45f, 0.92f), new Color(1f, 0.48f, 0.12f, 0.28f),
                0.055f, 0.11f, layer, sortLayerId);

            if (primaryTarget != null && !primaryTarget.deadFlag)
            {
                ApplyDamageToAnyCharacter(
                    primaryTarget,
                    baseVehDmg * dmgScale,
                    baseFootDmg * dmgScale,
                    endPt,
                    dir * 130f,
                    shooter,
                    ap);
            }
        }

        internal static void ApplyDamageToAnyCharacter(
            BasicCharacterController target,
            float vehicleDamage,
            float footDamage,
            Vector2 hitPos,
            Vector2 knockForce,
            BasicCharacterController attacker,
            int armorPenetration = 2,
            bool showBloodAndLog = true)
        {
            if (target == null || target.deadFlag) return;
            if (attacker != null && target.Pointer == attacker.Pointer) return;
            if (attacker != null && !NemesisFactionDiplomacy.ShouldAllowAttackOnTarget(attacker, target))
            {
                return;
            }

            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (player != null && target.Pointer == player.Pointer)
            {
                ApplyDamageToPlayerOrVehicle(vehicleDamage, footDamage, hitPos, knockForce, attacker, armorPenetration);
                return;
            }

            var humTarget = target.TryCast<HumanCharacterController>();
            if (humTarget != null && humTarget.isDriving && humTarget.drivingVehicle != null)
            {
                if (vehicleDamage > 0.1f)
                {
                    try { humTarget.drivingVehicle.OnHit(vehicleDamage * 0.24f, attacker); } catch { }
                }
                return;
            }

            if (footDamage <= 0.1f) return;

            if (attacker != null && player != null && attacker.Pointer == player.Pointer &&
                NemesisHumanUnit.TryGet(target, out var hitUnit))
            {
                NemesisFactionDiplomacy.ReportPlayerHitOnNemesisHuman(hitUnit, attacker, Mathf.Max(footDamage, vehicleDamage));
            }

            float hpBefore = target.hp;
            CharacterBodyPart part = PickAnyBodyPart(target);
            bool emitFeedback = showBloodAndLog && player != null &&
                ((attacker != null && attacker.Pointer == player.Pointer) || Vector2.Distance(hitPos, (Vector2)player.transform.position) <= 28f);
            try
            {
                target.OnDirectedHit(footDamage, hitPos, knockForce, part, 1f, true, emitFeedback, true, true, armorPenetration);
            }
            catch { }

            if (emitFeedback && (hpBefore - target.hp) > 0.05f)
            {
                try { HitMarkerFX.OnCharacterHit(attacker ?? player, target, hitPos, false, target.deadFlag, footDamage); } catch { }
            }

            if (attacker != null && !target.deadFlag && (hpBefore - target.hp) < 0.05f)
            {
                try { target.OnHitByCharacter(attacker, footDamage, knockForce); } catch { }
            }
        }

        internal static void ApplyDamageToPlayerOrVehicle(
            float vehicleDamage,
            float footDamage,
            Vector2 hitPos,
            Vector2 knockForce,
            BasicCharacterController attacker,
            int armorPenetration = 2)
        {
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (player == null || player.deadFlag) return;
            if (attacker != null && !NemesisFactionDiplomacy.ShouldAllowAttackOnTarget(attacker, player)) return;
            if (IsPlayerCheatGodMode()) return;

            if (player.isDriving && player.drivingVehicle != null)
            {
                var veh = player.drivingVehicle;
                if (vehicleDamage > 0.1f)
                {
                    float maxVehHp = (veh.bodyworkData != null && veh.bodyworkData.maxhp > 1f)
                        ? veh.bodyworkData.maxhp
                        : Mathf.Max(500f, veh.vehicleBodyWorkHP);
                    float effVehDmg = maxVehHp >= 10000f
                        ? (vehicleDamage * 2.6f)
                        : (maxVehHp >= 3500f ? vehicleDamage : (vehicleDamage * 0.35f));
                    float hpBefore = veh.vehicleBodyWorkHP;

                    try { veh.OnHit(effVehDmg, attacker); } catch { }
                    float actualDrop = hpBefore - veh.vehicleBodyWorkHP;
                    if (actualDrop < effVehDmg * 0.85f)
                    {
                        float newHp = Mathf.Max(0f, hpBefore - effVehDmg);
                        veh.vehicleBodyWorkHP = newHp;
                        if (veh.bodyworkData != null) veh.bodyworkData.hp = newHp;
                        try { veh.ApplyRunOverJolt(hitPos, Mathf.Clamp(effVehDmg / 420f, 0.9f, 4.5f), true); } catch { }
                    }
                    if (Time.unscaledTime - _lastPlayerFeedbackTime >= 0.14f)
                    {
                        _lastPlayerFeedbackTime = Time.unscaledTime;
                        try { CameraControl.instance?.SetCameraShake(Mathf.Clamp(effVehDmg / 1500f, 0.10f, 0.45f)); } catch { }
                    }
                }
            }
            else if (footDamage > 0.1f)
            {
                float hpBefore = player.hp;
                if (attacker != null)
                {
                    try { player.OnHitByCharacter(attacker, footDamage, knockForce); } catch { }
                }
                CharacterBodyPart part = PickAnyBodyPart(player);
                try { player.OnDirectedHit(footDamage, hitPos, knockForce, part, 1f, true, true, true, true, armorPenetration); } catch { }

                // HumanCharacterController has onHitDirectCostHP=false + Exoskeleton TryBlock absorbs light hits.
                // Ensure mitigated direct HP loss actually registers visibly on the player's HP bar!
                ApplyDirectPlayerHpDelta(player, footDamage, hpBefore, part, hitPos, knockForce, armorPenetration);
            }
        }
    }

    internal static class NemesisMechVfx
    {
        private sealed class SwarmMissile
        {
            public Vector2 Pos;
            public Vector2 Vel;
            public Vector2 FallbackTarget;
            public float Speed;
            public float Remaining;
            public int StandVz;
            public SByte ZLevel;
            public float DmgScale;
            public GameObject TrailGo;
            public LineRenderer TrailLr;
            public GameObject HeadGo;
            public List<Vector2> TrailPts;
            public int RenderLayer;
            public int SortLayerId;
            public int SortOrder;
        }

        private sealed class GroundDecalFx
        {
            public GameObject Go;
            public SpriteRenderer Sr;
            public Color BaseCol;
            public float Elapsed;
            public float Duration;
            public float FadeSec;
        }

        private const int MaxDecals = 24;

        private static readonly List<UnityEngine.Object> _pinned = new List<UnityEngine.Object>(24);
        private static readonly List<SwarmMissile> _missiles = new List<SwarmMissile>(16);
        private static readonly List<GroundDecalFx> _decals = new List<GroundDecalFx>(MaxDecals + 4);

        private static bool _poolReady;
        private static GameObject _vfxRootGo;
        private static GameObject _muzzleRigGo;
        private static Light2D _muzzleLight;
        private static float _muzzleLightTimer;
        private static float _baseGunLightIntensity = 0.80f;
        private static float _gunLightFadeDuration = 0.085f;

        private static readonly List<ParticleSystem> _vulcanFlames = new List<ParticleSystem>(4);
        private static readonly List<ParticleSystemRenderer> _vulcanFlameRenderers = new List<ParticleSystemRenderer>(4);
        private static ParticleSystem _vulcanSmokePs;
        private static ParticleSystemRenderer _vulcanSmokePsRenderer;
        private static bool _searchedWeaponTemplate;

        private static Texture2D _softGlowTex;
        private static Texture2D _sparkPixelTex;
        private static Sprite _scorchDecalSprite;
        private static ParticleSystem _psSmoke;
        private static ParticleSystemRenderer _psrSmoke;
        private static ParticleSystem _psFire;
        private static ParticleSystemRenderer _psrFire;
        private static ParticleSystem _psSpark;
        private static ParticleSystemRenderer _psrSpark;

        private static void EnsurePoolReady()
        {
            if (_poolReady && _vfxRootGo != null && _psSmoke != null && _psFire != null && _psSpark != null) return;
            _poolReady = true;

            if (_softGlowTex == null) _softGlowTex = BuildRadialTex(24, 1.55f);
            if (_sparkPixelTex == null) _sparkPixelTex = BuildSolidTex(4);
            if (_scorchDecalSprite == null) _scorchDecalSprite = BuildScorchSprite();

            if (_vfxRootGo != null)
            {
                try { UnityEngine.Object.Destroy(_vfxRootGo); } catch { }
            }
            _vfxRootGo = new GameObject("NemesisMechVfxPool");
            _vfxRootGo.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(_vfxRootGo);

            _muzzleRigGo = new GameObject("NemesisMechMuzzleRig");
            _muzzleRigGo.hideFlags = HideFlags.HideAndDontSave;
            _muzzleRigGo.transform.SetParent(_vfxRootGo.transform, false);

            (_psSmoke, _psrSmoke) = CreateEmitter("NemesisMechSmokePs", _softGlowTex, true, 0.72f, 1.65f, 384);
            (_psFire, _psrFire) = CreateEmitter("NemesisMechFirePs", _softGlowTex, false, 0.90f, 1.48f, 384);
            (_psSpark, _psrSpark) = CreateEmitter("NemesisMechSparkPs", _sparkPixelTex, false, 1.00f, 0.25f, 512);

            if (!_searchedWeaponTemplate)
            {
                _searchedWeaponTemplate = true;
                InitVanillaGunTemplates();
            }
        }

        private static Texture2D BuildRadialTex(int sz, float power)
        {
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color[sz * sz];
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    cols[y * sz + x] = new Color(1f, 1f, 1f, Mathf.Pow(a, power));
                }
            }
            tex.SetPixels((Il2CppStructArray<Color>)cols);
            tex.Apply(false, false);
            _pinned.Add(tex);
            return tex;
        }

        private static Texture2D BuildSolidTex(int sz)
        {
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color[sz * sz];
            for (int i = 0; i < cols.Length; i++) cols[i] = Color.white;
            tex.SetPixels((Il2CppStructArray<Color>)cols);
            tex.Apply(false, false);
            _pinned.Add(tex);
            return tex;
        }

        private static Sprite BuildScorchSprite()
        {
            const int sz = 48;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color[sz * sz];
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float core = Mathf.Clamp01(1f - r);
                    float edgeNoise = 0.85f + 0.15f * Mathf.Sin(Mathf.Atan2(dy, dx) * 7f + r * 9f);
                    float a = Mathf.Pow(core, 1.35f) * edgeNoise * 0.76f;
                    float shade = Mathf.Lerp(0.06f, 0.22f, r);
                    cols[y * sz + x] = new Color(shade, shade * 0.95f, shade * 0.90f, Mathf.Clamp01(a));
                }
            }
            tex.SetPixels((Il2CppStructArray<Color>)cols);
            tex.Apply(false, false);
            var sp = Sprite.Create(tex, new Rect(0f, 0f, sz, sz), new Vector2(0.5f, 0.5f), 24f);
            sp.hideFlags = HideFlags.HideAndDontSave;
            _pinned.Add(tex);
            _pinned.Add(sp);
            return sp;
        }

        private static (ParticleSystem, ParticleSystemRenderer) CreateEmitter(
            string name, Texture2D tex, bool expandFade, float startSizeRatio, float endSizeScale, int maxP)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.SetParent(_vfxRootGo.transform, false);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = maxP;

            var em = ps.emission;
            em.enabled = false;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                (Il2CppStructArray<GradientColorKey>)new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                (Il2CppStructArray<GradientAlphaKey>)(expandFade
                    ? new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0.60f, 0.45f), new GradientAlphaKey(0f, 1f) }
                    : new[] { new GradientAlphaKey(1.0f, 0f), new GradientAlphaKey(0.75f, 0.45f), new GradientAlphaKey(0f, 1f) }));
            col.color = new ParticleSystem.MinMaxGradient(grad);

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, startSizeRatio, 1f, endSizeScale));

            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.enabled = true;
                var sh = Shader.Find("Sprites/Default");
                if (sh != null)
                {
                    var mat = new Material(sh);
                    mat.hideFlags = HideFlags.HideAndDontSave;
                    mat.mainTexture = tex;
                    psr.sharedMaterial = mat;
                    _pinned.Add(mat);
                }
            }
            return (ps, psr);
        }

        private static BasicRangedWeapon TryFindVanillaRifleTemplate()
        {
            BasicRangedWeapon fallback = null;
            try
            {
                var dic = GameController.instance?.characterAttachmentPrefabDic;
                if (dic != null)
                {
                    var parts = (CharacterAttachmentBodyPart[])Enum.GetValues(typeof(CharacterAttachmentBodyPart));
                    for (int i = 0; i < parts.Length; i++)
                    {
                        if (!dic.TryGetValue(parts[i], out var list) || list == null) continue;
                        for (int j = 0; j < list.Count; j++)
                        {
                            var go = list[j];
                            if (go == null) continue;
                            var w = go.GetComponentInChildren<BasicRangedWeapon>(true);
                            if (w == null || w.gunPoint == null || w.fireFlameParticle == null ||
                                w.smokeParticle == null || w.gunLight_ground == null || w.isContinuousBeamWeapon)
                                continue;
                            if (w.gunPoint.localPosition.x >= 0.30f) return w;
                            fallback ??= w;
                        }
                    }
                }
            }
            catch { }

            if (fallback != null) return fallback;
            try
            {
                var all = Resources.FindObjectsOfTypeAll<BasicRangedWeapon>();
                if (all != null)
                {
                    for (int i = 0; i < all.Length; i++)
                    {
                        var w = all[i];
                        if (w == null || w.gunPoint == null || w.fireFlameParticle == null ||
                            w.smokeParticle == null || w.gunLight_ground == null || w.isContinuousBeamWeapon)
                            continue;
                        if (w.gunPoint.localPosition.x >= 0.30f) return w;
                        fallback ??= w;
                    }
                }
            }
            catch { }
            return fallback;
        }

        private static void StripNonVisualScripts(GameObject root, bool keepLight2D)
        {
            if (root == null) return;
            var comps = root.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < comps.Length; i++)
            {
                var c = comps[i];
                if (c == null) continue;
                if (c.TryCast<Transform>() != null) continue;
                if (c.TryCast<ParticleSystem>() != null) continue;
                if (c.TryCast<ParticleSystemRenderer>() != null) continue;
                if (c.TryCast<SpriteRenderer>() != null) continue;
                if (keepLight2D && c.TryCast<Light2D>() != null) continue;
                UnityEngine.Object.Destroy(c);
            }
        }

        private static void ConfigureVanillaParticleNode(GameObject nodeGo, List<ParticleSystem> sysList, List<ParticleSystemRenderer> renList)
        {
            if (nodeGo == null) return;
            var systems = nodeGo.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < systems.Length; i++)
            {
                var ps = systems[i];
                if (ps == null) continue;
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                bool isSpark = ps.gameObject.name.IndexOf("Spark", StringComparison.OrdinalIgnoreCase) >= 0;
                main.simulationSpace = (isSpark || main.simulationSpace != ParticleSystemSimulationSpace.Local)
                    ? ParticleSystemSimulationSpace.World
                    : ParticleSystemSimulationSpace.Local;
                main.loop = false;
                main.playOnAwake = false;
                main.maxParticles = Math.Max(main.maxParticles, 256);
                var psr = ps.GetComponent<ParticleSystemRenderer>();
                if (psr != null) psr.enabled = true;
                sysList.Add(ps);
                renList.Add(psr);
            }
        }

        private static void InitVanillaGunTemplates()
        {
            _vulcanFlames.Clear();
            _vulcanFlameRenderers.Clear();
            _vulcanSmokePs = null;
            _vulcanSmokePsRenderer = null;

            var w = TryFindVanillaRifleTemplate();
            if (w != null)
            {
                try
                {
                    if (w.fireFlameParticle != null)
                    {
                        var flameGo = UnityEngine.Object.Instantiate(w.fireFlameParticle.gameObject);
                        flameGo.name = "NemesisMechVulcanFlame";
                        flameGo.hideFlags = HideFlags.HideAndDontSave;
                        flameGo.transform.SetParent(_muzzleRigGo.transform, false);
                        flameGo.transform.localPosition = Vector3.zero;
                        flameGo.transform.localRotation = w.fireFlameParticle.transform.localRotation;
                        flameGo.transform.localScale = w.fireFlameParticle.transform.localScale * 1.35f;
                        StripNonVisualScripts(flameGo, false);
                        flameGo.SetActive(true);
                        ConfigureVanillaParticleNode(flameGo, _vulcanFlames, _vulcanFlameRenderers);
                    }
                    if (w.fireSparkParticle != null &&
                        (w.fireFlameParticle == null || !w.fireSparkParticle.transform.IsChildOf(w.fireFlameParticle.transform)))
                    {
                        var sparkGo = UnityEngine.Object.Instantiate(w.fireSparkParticle.gameObject);
                        sparkGo.name = "NemesisMechVulcanSpark";
                        sparkGo.hideFlags = HideFlags.HideAndDontSave;
                        sparkGo.transform.SetParent(_muzzleRigGo.transform, false);
                        sparkGo.transform.localPosition = Vector3.zero;
                        sparkGo.transform.localRotation = w.fireSparkParticle.transform.localRotation;
                        sparkGo.transform.localScale = w.fireSparkParticle.transform.localScale;
                        StripNonVisualScripts(sparkGo, false);
                        sparkGo.SetActive(true);
                        ConfigureVanillaParticleNode(sparkGo, _vulcanFlames, _vulcanFlameRenderers);
                    }
                }
                catch { }

                try
                {
                    if (w.smokeParticle != null)
                    {
                        var smokeGo = UnityEngine.Object.Instantiate(w.smokeParticle.gameObject);
                        smokeGo.name = "NemesisMechVulcanSmoke";
                        smokeGo.hideFlags = HideFlags.HideAndDontSave;
                        smokeGo.transform.SetParent(_muzzleRigGo.transform, false);
                        smokeGo.transform.localPosition = Vector3.zero;
                        smokeGo.transform.localRotation = w.smokeParticle.transform.localRotation;
                        smokeGo.transform.localScale = w.smokeParticle.transform.localScale;
                        StripNonVisualScripts(smokeGo, false);
                        smokeGo.SetActive(true);
                        _vulcanSmokePs = smokeGo.GetComponent<ParticleSystem>();
                        if (_vulcanSmokePs != null)
                        {
                            _vulcanSmokePs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                            var main = _vulcanSmokePs.main;
                            main.simulationSpace = ParticleSystemSimulationSpace.World;
                            main.loop = false;
                            main.playOnAwake = false;
                            main.maxParticles = Math.Max(main.maxParticles, 256);
                        }
                        _vulcanSmokePsRenderer = smokeGo.GetComponent<ParticleSystemRenderer>();
                        if (_vulcanSmokePsRenderer != null) _vulcanSmokePsRenderer.enabled = true;
                    }
                }
                catch { }
            }

            try
            {
                var (lGo, l2d) = NemesisCitadelRuntime.CreateSafeClonedPointLight2D(_muzzleRigGo.transform, "NemesisMechMuzzleLight");
                if (lGo != null && l2d != null)
                {
                    l2d.lightType = Light2D.LightType.Point;
                    l2d.pointLightInnerRadius = 0.9f;
                    l2d.pointLightOuterRadius = 12.5f;
                    l2d.pointLightInnerAngle = 360f;
                    l2d.pointLightOuterAngle = 360f;
                    l2d.falloffIntensity = 0.78f;
                    l2d.color = new Color(0.84f, 0.58f, 0.24f, 1f);
                    _baseGunLightIntensity = 0.82f;
                    _gunLightFadeDuration = 0.085f;
                    l2d.intensity = 0f;
                    l2d.enabled = false;
                    NemesisCitadelRuntime.RebuildLight2DGeometry(l2d);
                    lGo.SetActive(true);
                    _muzzleLight = l2d;
                }
            }
            catch { }
        }

        private static void ApplySort(Renderer r, int layer, int sortId, int order)
        {
            if (r == null) return;
            r.gameObject.layer = layer;
            r.sortingLayerID = sortId;
            r.sortingOrder = order;
        }

        private static void EmitSpark(Vector2 pos, Vector2 vel, Color32 col, float size, float life, int layer, int sortId, int order)
        {
            EnsurePoolReady();
            if (_psSpark == null) return;
            ApplySort(_psrSpark, layer, sortId, order);
            var ep = new ParticleSystem.EmitParams();
            ep.applyShapeToPosition = false;
            ep.position = new Vector3(pos.x, pos.y, 0f);
            ep.velocity = new Vector3(vel.x, vel.y, 0f);
            ep.startSize = size;
            ep.startLifetime = life;
            ep.startColor = col;
            _psSpark.Emit(ep, 1);
        }

        private static void EmitSmoke(Vector2 pos, Vector2 vel, Color32 col, float size, float life, int layer, int sortId, int order)
        {
            EnsurePoolReady();
            if (_psSmoke == null) return;
            ApplySort(_psrSmoke, layer, sortId, order);
            var ep = new ParticleSystem.EmitParams();
            ep.applyShapeToPosition = false;
            ep.position = new Vector3(pos.x, pos.y, 0f);
            ep.velocity = new Vector3(vel.x, vel.y, 0f);
            ep.startSize = size;
            ep.startLifetime = life;
            ep.startColor = col;
            _psSmoke.Emit(ep, 1);
        }

        private static void EmitFireCloud(Vector2 pos, Vector2 vel, Color32 col, float size, float life, int layer, int sortId, int order)
        {
            EnsurePoolReady();
            if (_psFire == null) return;
            ApplySort(_psrFire, layer, sortId, order);
            var ep = new ParticleSystem.EmitParams();
            ep.applyShapeToPosition = false;
            ep.position = new Vector3(pos.x, pos.y, 0f);
            ep.velocity = new Vector3(vel.x, vel.y, 0f);
            ep.startSize = size;
            ep.startLifetime = life;
            ep.startColor = col;
            _psFire.Emit(ep, 1);
        }

        private static Vector2 Rotate2D(Vector2 v, float deg)
        {
            float rad = deg * Mathf.Deg2Rad;
            float cs = Mathf.Cos(rad);
            float sn = Mathf.Sin(rad);
            return new Vector2(v.x * cs - v.y * sn, v.x * sn + v.y * cs);
        }

        internal static void EmitVulcanMuzzleAndImpact(
            Vector2 muzzle,
            Vector2 dir,
            Vector2 endPt,
            int layer,
            int sortId,
            int aboveOrder)
        {
            EnsurePoolReady();
            float angDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            if (_muzzleRigGo != null)
            {
                _muzzleRigGo.transform.position = new Vector3(muzzle.x, muzzle.y, 0f);
                _muzzleRigGo.transform.rotation = Quaternion.Euler(0f, 0f, angDeg);
            }

            // 1. Muzzle Light2D pulse
            if (_muzzleLight != null)
            {
                float dayScale = 0.65f;
                try { dayScale = Mathf.Clamp(1.08f - NemesisCitadelRuntime.GetAmbientGlobalIntensity() * 0.55f, 0.35f, 1.0f); } catch { }
                _muzzleLight.intensity = _baseGunLightIntensity * dayScale * UnityEngine.Random.Range(0.84f, 1.08f);
                if (!_muzzleLight.enabled) _muzzleLight.enabled = true;
                _muzzleLightTimer = _gunLightFadeDuration;
            }

            // 2. Vanilla rifle GunFireFlame & SparkParticle (with clean fallback)
            if (_vulcanFlames.Count > 0)
            {
                for (int i = 0; i < _vulcanFlames.Count; i++)
                {
                    var ps = _vulcanFlames[i];
                    if (ps == null) continue;
                    ApplySort(_vulcanFlameRenderers[i], layer, sortId, aboveOrder + 2);
                    bool isSpark = ps.gameObject.name.IndexOf("Spark", StringComparison.OrdinalIgnoreCase) >= 0;
                    ps.Emit(isSpark ? 4 : 2);
                }
            }
            else
            {
                EmitFireCloud(muzzle + dir * 0.25f, dir * 1.8f, new Color32(255, 190, 92, 225), 0.52f, 0.09f, layer, sortId, aboveOrder + 2);
                for (int i = 0; i < 3; i++)
                {
                    EmitSpark(muzzle, Rotate2D(dir, UnityEngine.Random.Range(-22f, 22f)) * UnityEngine.Random.Range(5f, 10f),
                        new Color32(255, 210, 105, 255), 0.08f, 0.14f, layer, sortId, aboveOrder + 3);
                }
            }

            // 3. Muzzle smoke puff
            if (_vulcanSmokePs != null)
            {
                ApplySort(_vulcanSmokePsRenderer, layer, sortId, aboveOrder + 1);
                _vulcanSmokePs.Emit(2);
            }
            else
            {
                EmitSmoke(muzzle + dir * 0.2f, dir * 1.2f + new Vector2(0f, 0.45f), new Color32(195, 195, 192, 95), 0.42f, 0.32f, layer, sortId, aboveOrder + 1);
            }

            // 4. Heavy twin-layer Vulcan tracer (outer amber blaze + hot core)
            NemesisCombatEffects.SpawnTracer(
                muzzle, endPt,
                new Color(1.0f, 0.58f, 0.18f, 0.85f),
                new Color(1.0f, 0.22f, 0.10f, 0.14f),
                0.145f, 0.13f, layer, sortId);
            NemesisCombatEffects.SpawnTracer(
                muzzle, endPt,
                new Color(1.0f, 0.96f, 0.78f, 0.98f),
                new Color(1.0f, 0.72f, 0.28f, 0.45f),
                0.052f, 0.09f, layer, sortId);

            // 5. Impact ricochet sparks + dust puff
            Vector2 backDir = -dir;
            for (int i = 0; i < 5; i++)
            {
                Vector2 v = Rotate2D(backDir, UnityEngine.Random.Range(-52f, 52f)) * UnityEngine.Random.Range(4.4f, 9.2f);
                EmitSpark(endPt, v, new Color32(255, 206, 98, 255), UnityEngine.Random.Range(0.07f, 0.12f), 0.18f, layer, sortId, aboveOrder + 2);
            }
            EmitSmoke(endPt, backDir * 1.0f + new Vector2(0f, 0.35f), new Color32(168, 165, 160, 74), 0.38f, 0.34f, layer, sortId, aboveOrder);
        }

        internal static void SpawnLandingDustRing(Vector2 center, int layer, int sortId, int baseOrder)
        {
            EnsurePoolReady();
            SpawnScorchDecal(center, 4.2f, new Color(0.84f, 0.80f, 0.74f, 0.82f), 11.0f, 3.0f, layer, sortId, baseOrder - 3);
            for (int i = 0; i < 18; i++)
            {
                float a = (i / 18f) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.15f, 0.15f);
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.68f);
                EmitSmoke(center + dir * UnityEngine.Random.Range(0.5f, 1.3f), dir * UnityEngine.Random.Range(2.4f, 6.2f),
                    new Color32(182, 174, 158, 125), UnityEngine.Random.Range(0.72f, 1.25f), UnityEngine.Random.Range(0.75f, 1.15f),
                    layer, sortId, baseOrder + 2);
            }
            for (int i = 0; i < 14; i++)
            {
                Vector2 v = UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(4.2f, 9.4f);
                EmitSpark(center + Vector2.up * 0.2f, v, new Color32(255, 196, 92, 255),
                    UnityEngine.Random.Range(0.08f, 0.13f), UnityEngine.Random.Range(0.22f, 0.38f), layer, sortId, baseOrder + 6);
            }
        }

        internal static void SpawnSwarmMissile(
            Vector2 startPos,
            Vector2 initialDir,
            Vector2 targetPos,
            int standVz,
            SByte zLevel,
            float dmgScale,
            int layer,
            int sortId,
            int aboveOrder)
        {
            EnsurePoolReady();
            var trailGo = new GameObject("NemesisSwarmMissileTrail");
            trailGo.hideFlags = HideFlags.HideAndDontSave;
            trailGo.layer = layer;
            var lr = trailGo.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 10;
            lr.startWidth = 0.03f;
            lr.endWidth = 0.135f;
            lr.startColor = new Color(0.35f, 0.88f, 1.0f, 0.18f);
            lr.endColor = new Color(1.0f, 0.78f, 0.25f, 1.0f);
            var mat = NemesisAssets.GetOrCreateLineMaterial();
            if (mat != null) lr.sharedMaterial = mat;
            lr.sortingLayerID = sortId;
            lr.sortingOrder = aboveOrder + 2;
            for (int i = 0; i < 10; i++)
            {
                lr.SetPosition(i, new Vector3(startPos.x, startPos.y, 0f));
            }

            var headGo = new GameObject("NemesisSwarmMissileHead");
            headGo.hideFlags = HideFlags.HideAndDontSave;
            headGo.layer = layer;
            headGo.transform.position = new Vector3(startPos.x, startPos.y, 0f);
            headGo.transform.localScale = new Vector3(0.36f, 0.36f, 1f);
            var hsr = headGo.AddComponent<SpriteRenderer>();
            hsr.sprite = NemesisAssets.WhiteGlowDiscSprite;
            hsr.color = new Color(1.0f, 0.88f, 0.45f, 1f);
            hsr.sortingLayerID = sortId;
            hsr.sortingOrder = aboveOrder + 4;

            var pts = new List<Vector2>(10);
            pts.Add(startPos);

            _missiles.Add(new SwarmMissile
            {
                Pos = startPos,
                Vel = initialDir.normalized * 13.5f,
                FallbackTarget = targetPos,
                Speed = 14.5f,
                Remaining = 1.95f,
                StandVz = standVz,
                ZLevel = zLevel,
                DmgScale = dmgScale,
                TrailGo = trailGo,
                TrailLr = lr,
                HeadGo = headGo,
                TrailPts = pts,
                RenderLayer = layer,
                SortLayerId = sortId,
                SortOrder = aboveOrder + 2,
            });
        }

        private static void EmitMissileExhaust(Vector2 pos, Vector2 vel, int layer, int sortId, int order)
        {
            Vector2 backDir = vel.sqrMagnitude > 0.01f ? -vel.normalized : Vector2.left;
            EmitSmoke(pos, backDir * UnityEngine.Random.Range(0.6f, 1.4f),
                new Color32(198, 198, 195, 112), UnityEngine.Random.Range(0.28f, 0.44f), 0.34f, layer, sortId, order - 1);
            EmitSpark(pos, backDir * UnityEngine.Random.Range(2.4f, 4.4f) + UnityEngine.Random.insideUnitCircle * 0.6f,
                new Color32(255, 178, 72, 255), 0.075f, 0.15f, layer, sortId, order);
        }

        private static void SpawnScorchDecal(Vector2 pos, float diameter, Color tint, float duration, float fadeSec, int layer, int sortId, int belowOrder)
        {
            if (_scorchDecalSprite == null) return;
            if (_decals.Count >= MaxDecals)
            {
                if (_decals[0].Go != null) UnityEngine.Object.Destroy(_decals[0].Go);
                _decals.RemoveAt(0);
            }
            var go = new GameObject("NemesisMechScorch");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            go.transform.position = new Vector3(pos.x, pos.y, 0f);
            go.transform.rotation = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f));
            float scale = Mathf.Max(0.25f, diameter / 2.0f);
            go.transform.localScale = new Vector3(scale, scale * 0.84f, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = _scorchDecalSprite;
            sr.color = tint;
            sr.sortingLayerID = sortId;
            sr.sortingOrder = belowOrder;

            _decals.Add(new GroundDecalFx
            {
                Go = go,
                Sr = sr,
                BaseCol = tint,
                Elapsed = 0f,
                Duration = duration,
                FadeSec = fadeSec,
            });
        }

        private static void DetonateSwarmMissile(SwarmMissile m, HumanCharacterController player)
        {
            if (m == null) return;
            EnsurePoolReady();
            try
            {
                var exp = NemesisAssets.GetCachedExplosionPrefab();
                if (exp != null)
                {
                    FactoryMechEffects.Explosion(exp, m.Pos, null, 0.56f, m.ZLevel, true, false, 0f, 0.12f, false);
                }
            }
            catch { }

            for (int i = 0; i < 3; i++)
            {
                EmitFireCloud(m.Pos + UnityEngine.Random.insideUnitCircle * 0.35f, new Vector2(0f, 0.7f),
                    new Color32(255, 152, 48, 225), 0.70f, 0.32f, m.RenderLayer, m.SortLayerId, m.SortOrder + 1);
                EmitSmoke(m.Pos + UnityEngine.Random.insideUnitCircle * 0.4f, new Vector2(0f, 1.0f),
                    new Color32(82, 78, 74, 155), 0.95f, 0.55f, m.RenderLayer, m.SortLayerId, m.SortOrder);
            }
            for (int i = 0; i < 10; i++)
            {
                EmitSpark(m.Pos, UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(3.4f, 7.6f),
                    new Color32(255, 192, 82, 255), 0.095f, 0.24f, m.RenderLayer, m.SortLayerId, m.SortOrder + 2);
            }
            SpawnScorchDecal(m.Pos, 1.85f, new Color(0.85f, 0.85f, 0.85f, 0.72f), 7.5f, 1.8f, m.RenderLayer, m.SortLayerId, m.SortOrder - 12);

            NemesisBossAudio.PlayAtGlobal(NemesisBossAudio.ClipSwarmImpact ?? NemesisAudioSynth.ClipSacDetonate, m.Pos, 0.64f);

            if (player != null && !player.deadFlag && Mathf.Abs(player.standVz - m.StandVz) <= 1)
            {
                Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                    ? (Vector2)player.drivingVehicle.transform.position
                    : (Vector2)player.transform.position;
                float d = Vector2.Distance(m.Pos, pPos);
                if (d <= 2.35f && NemesisCombatEffects.HasLineOfSight(m.Pos, pPos))
                {
                    float falloff = Mathf.Clamp(1f - d / 2.8f, 0.40f, 1f);
                    Vector2 push = (pPos - m.Pos).sqrMagnitude > 1e-4f ? (pPos - m.Pos).normalized : Vector2.right;
                    NemesisCombatEffects.ApplyDamageToPlayerOrVehicle(
                        125f * m.DmgScale * falloff, 13.5f * m.DmgScale * falloff, m.Pos, push * 130f, null, 3);
                }
            }
        }

        internal static void Tick(float dt)
        {
            if (_muzzleLight != null && _muzzleLightTimer > 0f)
            {
                _muzzleLightTimer = Mathf.Max(0f, _muzzleLightTimer - dt);
                if (_muzzleLightTimer <= 0.001f)
                {
                    _muzzleLight.intensity = 0f;
                    _muzzleLight.enabled = false;
                }
                else
                {
                    _muzzleLight.intensity = _baseGunLightIntensity * Mathf.Clamp01(_muzzleLightTimer / Mathf.Max(0.01f, _gunLightFadeDuration));
                }
            }

            var player = GameController.instance?.playerCharacter;
            for (int i = _missiles.Count - 1; i >= 0; i--)
            {
                var m = _missiles[i];
                m.Remaining -= dt;
                Vector2 aimPt = m.FallbackTarget;
                if (player != null && !player.deadFlag)
                {
                    aimPt = (player.isDriving && player.drivingVehicle != null)
                        ? (Vector2)player.drivingVehicle.transform.position
                        : (Vector2)player.transform.position;
                }

                Vector2 toAim = aimPt - m.Pos;
                float dist = toAim.magnitude;
                if (dist > 0.05f)
                {
                    Vector2 des = (toAim / dist) * m.Speed;
                    m.Vel = Vector2.Lerp(m.Vel, des, Mathf.Clamp01(dt * 4.2f));
                }
                Vector2 nextPos = m.Pos + m.Vel * dt;
                bool hitWall = NemesisCombatEffects.TraceSightWallHit(m.Pos, nextPos, out Vector2 hitW);
                if (hitWall) nextPos = hitW;
                m.Pos = nextPos;

                if (m.TrailPts != null)
                {
                    m.TrailPts.Add(m.Pos);
                    while (m.TrailPts.Count > 10) m.TrailPts.RemoveAt(0);
                    if (m.TrailLr != null && m.TrailPts.Count > 0)
                    {
                        int n = m.TrailLr.positionCount;
                        for (int k = 0; k < n; k++)
                        {
                            int srcIdx = Mathf.Clamp(Mathf.RoundToInt((float)k / Mathf.Max(1, n - 1) * (m.TrailPts.Count - 1)), 0, m.TrailPts.Count - 1);
                            Vector2 pt = m.TrailPts[srcIdx];
                            m.TrailLr.SetPosition(k, new Vector3(pt.x, pt.y, 0f));
                        }
                    }
                }
                if (m.HeadGo != null)
                {
                    m.HeadGo.transform.position = new Vector3(m.Pos.x, m.Pos.y, 0f);
                }

                if ((Time.frameCount + i) % 2 == 0)
                {
                    EmitMissileExhaust(m.Pos, m.Vel, m.RenderLayer, m.SortLayerId, m.SortOrder);
                }

                if (hitWall || dist <= 0.95f || m.Remaining <= 0f)
                {
                    DetonateSwarmMissile(m, player);
                    if (m.TrailGo != null) UnityEngine.Object.Destroy(m.TrailGo);
                    if (m.HeadGo != null) UnityEngine.Object.Destroy(m.HeadGo);
                    _missiles.RemoveAt(i);
                }
            }

            for (int i = _decals.Count - 1; i >= 0; i--)
            {
                var d = _decals[i];
                d.Elapsed += dt;
                if (d.Elapsed >= d.Duration || d.Go == null || d.Sr == null)
                {
                    if (d.Go != null) UnityEngine.Object.Destroy(d.Go);
                    _decals.RemoveAt(i);
                    continue;
                }
                float rem = d.Duration - d.Elapsed;
                if (rem < d.FadeSec)
                {
                    var c = d.BaseCol;
                    c.a *= Mathf.Clamp01(rem / Mathf.Max(0.05f, d.FadeSec));
                    d.Sr.color = c;
                }
            }
        }

        internal static void ClearAll()
        {
            if (_muzzleLight != null)
            {
                _muzzleLight.intensity = 0f;
                _muzzleLight.enabled = false;
            }
            _muzzleLightTimer = 0f;

            for (int i = 0; i < _missiles.Count; i++)
            {
                if (_missiles[i].TrailGo != null) UnityEngine.Object.Destroy(_missiles[i].TrailGo);
                if (_missiles[i].HeadGo != null) UnityEngine.Object.Destroy(_missiles[i].HeadGo);
            }
            _missiles.Clear();

            for (int i = 0; i < _decals.Count; i++)
            {
                if (_decals[i].Go != null) UnityEngine.Object.Destroy(_decals[i].Go);
            }
            _decals.Clear();
        }
    }

    public sealed class NemesisAcidPool : MonoBehaviour
    {
        internal static readonly List<NemesisAcidPool> ActivePools = new List<NemesisAcidPool>(16);

        private float _lifeLeft = 6.5f;
        private float _tickTimer;
        private float _dmgScale = 1.0f;
        private int _standVz;
        private int _attackerCamp = NemesisCatalog.CampBiotech;
        private BasicCharacterController _attacker;
        private SpriteRenderer _sr;

        public NemesisAcidPool(IntPtr ptr) : base(ptr) { }

        [HideFromIl2Cpp]
        internal static void Spawn(
            Vector2 pos,
            int standVz,
            float dmgScale,
            int attackerCamp = NemesisCatalog.CampBiotech,
            BasicCharacterController attacker = null)
        {
            var go = new GameObject("NemesisAcidPool");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.position = new Vector3(pos.x, pos.y, 0f);
            var pool = go.AddComponent<NemesisAcidPool>();
            pool.InitPool(standVz, dmgScale, attackerCamp, attacker);
        }

        [HideFromIl2Cpp]
        private void InitPool(int standVz, float dmgScale, int attackerCamp, BasicCharacterController attacker)
        {
            _standVz = standVz;
            _dmgScale = dmgScale;
            _attackerCamp = attackerCamp;
            _attacker = attacker;
            _lifeLeft = 6.5f;
            _tickTimer = 0.05f;

            NemesisRenderHelper.ResolveFxLayerAndSorting(out int fxLayer, out int fxSortId, out int fxBaseOrder);
            gameObject.layer = fxLayer;

            _sr = gameObject.AddComponent<SpriteRenderer>();
            _sr.sprite = NemesisAssets.AcidPoolSprite;
            _sr.sortingLayerID = fxSortId;
            _sr.sortingOrder = fxBaseOrder - 5;
            transform.localScale = new Vector3(1.55f, 1.05f, 1f);
            ActivePools.Add(this);
        }

        public void Update()
        {
            if (Time.timeScale <= 0.001f) return;
            float dt = Time.deltaTime;
            _lifeLeft -= dt;
            if (_lifeLeft <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            if (_sr != null && _lifeLeft < 1.2f)
            {
                _sr.color = new Color(1f, 1f, 1f, Mathf.Clamp01(_lifeLeft / 1.2f));
            }

            _tickTimer -= dt;
            if (_tickTimer <= 0f)
            {
                _tickTimer = 0.45f;
                ApplyCorrosionPulse();
            }
        }

        public void OnDestroy()
        {
            ActivePools.Remove(this);
        }

        [HideFromIl2Cpp]
        private void ApplyCorrosionPulse()
        {
            var gc = GameController.instance;
            if (gc == null) return;
            var player = gc.playerCharacter;
            Vector2 center = transform.position;

            NemesisHumanUnit attUnit = null;
            if (_attacker != null) NemesisHumanUnit.TryGet(_attacker, out attUnit);

            if (player != null && !player.deadFlag && Mathf.Abs(player.standVz - _standVz) <= 1)
            {
                if (NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(_attackerCamp, player, attUnit))
                {
                    if (player.isDriving && player.drivingVehicle != null)
                    {
                        var veh = player.drivingVehicle;
                        Vector2 closest = veh.transform.position;
                        try { closest = veh.GetClosestBodyPoint(center); } catch { }
                        if (Vector2.Distance(center, closest) <= 3.0f)
                        {
                            NemesisManager.ApplyAcidSlow(veh, 0.85f);
                            NemesisCombatEffects.ApplyDamageToPlayerOrVehicle(96f * _dmgScale, 0f, closest, Vector2.zero, _attacker, 3);
                        }
                    }
                    else if (Vector2.Distance(center, (Vector2)player.transform.position) <= 2.9f)
                    {
                        NemesisCombatEffects.ApplyDamageToPlayerOrVehicle(0f, 6.0f * _dmgScale, center, Vector2.zero, _attacker, 2);
                    }
                }
            }

            // Corrode rival AI factions standing in the acid pool
            var chars = gc.characterList;
            if (chars != null)
            {
                for (int i = 0; i < chars.Count; i++)
                {
                    var ch = chars[i];
                    if (ch == null || ch.deadFlag || ch == player || ch == _attacker) continue;
                    if (Mathf.Abs(ch.standVz - _standVz) > 1) continue;
                    if (!NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(_attackerCamp, ch, attUnit)) continue;
                    if (Vector2.Distance(center, (Vector2)ch.transform.position) <= 2.9f)
                    {
                        NemesisCombatEffects.ApplyDamageToAnyCharacter(ch, 0f, 5.5f * _dmgScale, center, Vector2.zero, _attacker, 2, showBloodAndLog: false);
                    }
                }
            }
        }
    }

    public sealed class NemesisKamikazeDrone : MonoBehaviour
    {
        internal static readonly List<NemesisKamikazeDrone> ActiveDrones = new List<NemesisKamikazeDrone>(12);

        private float _lifeLeft = 10.5f;
        private float _dmgScale = 1.0f;
        private float _hp = 85f;
        private float _maxHp = 85f;
        private float _hitFlashTimer;
        private float _wallBlockedTime;
        private int _standVz;
        private int _attackerCamp = NemesisCatalog.CampIronOrder;
        private SpriteRenderer _sr;
        private SpriteRenderer _hpBgSr;
        private SpriteRenderer _hpFillSr;
        private LineRenderer _aimLr;
        private NemesisKamikazeRig3D _rig3D;
        private float _rotorSpinDeg;
        private Vector2 _heading2D = new Vector2(0.55f, -0.83f);
        private BasicCharacterController _ownerHost;
        private bool _hadOwnerHost;
        private BasicCharacterController _lockedTarget;
        private bool _destroyed;
        private readonly HashSet<IntPtr> _hitBulletPtrs = new HashSet<IntPtr>();

        internal BasicCharacterController OwnerHost { [HideFromIl2Cpp] get => _ownerHost; }
        internal int AttackerCamp { [HideFromIl2Cpp] get => _attackerCamp; }
        internal bool IsAlive { [HideFromIl2Cpp] get => !_destroyed && this != null && gameObject != null; }
        internal bool WasDestroyedByAttack { [HideFromIl2Cpp] get; [HideFromIl2Cpp] private set; }

        public NemesisKamikazeDrone(IntPtr ptr) : base(ptr) { }

        [HideFromIl2Cpp]
        internal static NemesisKamikazeDrone Spawn(
            Vector2 pos,
            int standVz,
            float dmgScale,
            NemesisUnitController owner)
        {
            return Spawn(pos, standVz, dmgScale, NemesisCatalog.CampIronOrder, owner != null ? owner.GetHost() : null, null);
        }

        [HideFromIl2Cpp]
        internal static NemesisKamikazeDrone Spawn(
            Vector2 pos,
            int standVz,
            float dmgScale,
            int attackerCamp,
            BasicCharacterController ownerHost,
            BasicCharacterController initialTarget)
        {
            var go = new GameObject("NemesisKamikazeDrone");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.position = new Vector3(pos.x, pos.y, 0f);
            var drone = go.AddComponent<NemesisKamikazeDrone>();
            drone.InitDrone(standVz, dmgScale, attackerCamp, ownerHost, initialTarget);
            return drone;
        }

        [HideFromIl2Cpp]
        private void InitDrone(
            int standVz,
            float dmgScale,
            int attackerCamp,
            BasicCharacterController ownerHost,
            BasicCharacterController initialTarget)
        {
            _standVz = standVz;
            _dmgScale = dmgScale;
            _attackerCamp = attackerCamp;
            _ownerHost = ownerHost;
            _hadOwnerHost = ownerHost != null;
            _lockedTarget = initialTarget;
            _lifeLeft = 10.5f;
            _maxHp = Mathf.Round(85f * Mathf.Clamp(dmgScale, 0.75f, 1.55f));
            _hp = _maxHp;
            _destroyed = false;
            WasDestroyedByAttack = false;

            NemesisRenderHelper.ResolveFxLayerAndSorting(out int fxLayer, out int fxSortId, out int fxBaseOrder);
            gameObject.layer = fxLayer;

            _sr = gameObject.AddComponent<SpriteRenderer>();
            if (NemesisAssets.Bundles.TryGetValue("iron_emp_eng", out var b) && b.Parts.TryGetValue("drone_2d", out var dp) && dp.Sprite != null)
            {
                _sr.sprite = dp.Sprite;
            }
            else if (NemesisAssets.WhiteGlowDiscSprite != null)
            {
                _sr.sprite = NemesisAssets.WhiteGlowDiscSprite;
                _sr.color = new Color(0.28f, 0.90f, 1.0f, 0.95f);
            }
            _sr.sortingLayerID = fxSortId;
            _sr.sortingOrder = fxBaseOrder + 18;
            transform.localScale = new Vector3(1.35f, 1.35f, 1f);

            _rig3D = NemesisKamikazeRig3D.TryCreate(transform);
            if (_rig3D != null)
            {
                transform.localScale = Vector3.one;
                _sr.enabled = false;
                _rig3D.SyncSorting(fxLayer, fxSortId, fxBaseOrder + 18);
                _rig3D.UpdatePoseAndRender(_heading2D, 0f, Time.time, true);
            }

            CreateMiniHpBar(fxLayer, fxSortId, fxBaseOrder + 24);

            _aimLr = gameObject.AddComponent<LineRenderer>();
            _aimLr.useWorldSpace = true;
            _aimLr.positionCount = 2;
            _aimLr.startWidth = 0.03f;
            _aimLr.endWidth = 0.03f;
            _aimLr.startColor = new Color(1f, 0.25f, 0.25f, 0.75f);
            _aimLr.endColor = new Color(1f, 0.25f, 0.25f, 0.15f);
            var mat = NemesisAssets.GetOrCreateLineMaterial();
            if (mat != null) _aimLr.sharedMaterial = mat;
            _aimLr.sortingLayerID = fxSortId;
            _aimLr.sortingOrder = _sr.sortingOrder - 1;

            ActiveDrones.Add(this);
        }

        [HideFromIl2Cpp]
        private void CreateMiniHpBar(int fxLayer, int fxSortId, int sortOrder)
        {
            if (NemesisAssets.WhiteSolidSprite == null || NemesisAssets.WhiteLeftBarSprite == null) return;
            var bgGo = new GameObject("DroneHpBg");
            bgGo.hideFlags = HideFlags.HideAndDontSave;
            bgGo.layer = fxLayer;
            bgGo.transform.SetParent(transform, false);
            bgGo.transform.localPosition = new Vector3(0f, 0.72f, 0f);
            bgGo.transform.localScale = new Vector3(0.88f, 0.11f, 1f);
            _hpBgSr = bgGo.AddComponent<SpriteRenderer>();
            _hpBgSr.sprite = NemesisAssets.WhiteSolidSprite;
            _hpBgSr.color = new Color(0.08f, 0.08f, 0.10f, 0.85f);
            _hpBgSr.sortingLayerID = fxSortId;
            _hpBgSr.sortingOrder = sortOrder;
            _hpBgSr.enabled = false;

            var fillGo = new GameObject("DroneHpFill");
            fillGo.hideFlags = HideFlags.HideAndDontSave;
            fillGo.layer = fxLayer;
            fillGo.transform.SetParent(transform, false);
            fillGo.transform.localPosition = new Vector3(-0.42f, 0.72f, 0f);
            fillGo.transform.localScale = new Vector3(0.84f, 0.07f, 1f);
            _hpFillSr = fillGo.AddComponent<SpriteRenderer>();
            _hpFillSr.sprite = NemesisAssets.WhiteLeftBarSprite;
            _hpFillSr.color = new Color(0.98f, 0.34f, 0.22f, 0.96f);
            _hpFillSr.sortingLayerID = fxSortId;
            _hpFillSr.sortingOrder = sortOrder + 1;
            _hpFillSr.enabled = false;
        }

        [HideFromIl2Cpp]
        private void UpdateMiniHpBar(int fxLayer, int fxSortId, int baseOrder)
        {
            if (_hpBgSr == null || _hpFillSr == null) return;
            bool show = !_destroyed && _hp < _maxHp - 0.01f && _hp > 0f;
            if (_hpBgSr.enabled != show) _hpBgSr.enabled = show;
            if (_hpFillSr.enabled != show) _hpFillSr.enabled = show;
            if (!show) return;

            float ratio = Mathf.Clamp01(_hp / Mathf.Max(1f, _maxHp));
            _hpBgSr.gameObject.layer = fxLayer;
            _hpBgSr.sortingLayerID = fxSortId;
            _hpBgSr.sortingOrder = baseOrder;

            _hpFillSr.gameObject.layer = fxLayer;
            _hpFillSr.sortingLayerID = fxSortId;
            _hpFillSr.sortingOrder = baseOrder + 1;
            _hpFillSr.transform.localScale = new Vector3(0.84f * ratio, 0.07f, 1f);
            _hpFillSr.color = ratio > 0.45f
                ? new Color(1.0f, 0.62f, 0.18f, 0.96f)
                : new Color(0.98f, 0.22f, 0.18f, 0.98f);
        }

        [HideFromIl2Cpp]
        internal void ShortCircuitDestroy()
        {
            PilotDiedSelfDestruct(destroyedByAttack: true);
        }

        [HideFromIl2Cpp]
        internal void PilotDiedSelfDestruct(bool destroyedByAttack = false)
        {
            if (_destroyed || this == null || gameObject == null) return;
            _destroyed = true;
            WasDestroyedByAttack = destroyedByAttack;

            Vector2 pos = transform.position;
            try
            {
                NemesisRenderHelper.ResolveFxLayerAndSorting(out int fxLayer, out int fxSortId, out _);
                for (int i = 0; i < 3; i++)
                {
                    float ang = UnityEngine.Random.Range(0f, 6.283f);
                    Vector2 edge = pos + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * UnityEngine.Random.Range(0.45f, 1.05f);
                    NemesisCombatEffects.SpawnVoltArc(pos, edge, 0.24f, fxLayer, fxSortId);
                }
                for (int i = 0; i < 4; i++)
                {
                    float ang = UnityEngine.Random.Range(0f, 6.283f);
                    Vector2 sparkEnd = pos + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * UnityEngine.Random.Range(0.55f, 1.25f);
                    NemesisCombatEffects.SpawnTracer(
                        pos, sparkEnd,
                        new Color(1.0f, 0.85f, 0.30f, 0.95f),
                        new Color(1.0f, 0.32f, 0.10f, 0.15f),
                        0.065f, 0.18f, fxLayer, fxSortId);
                }
                var exp = NemesisAssets.GetCachedExplosionPrefab();
                if (exp != null)
                {
                    FactoryMechEffects.Explosion(exp, pos, null, 0.38f, ZedZone.Net.NetZLayers.LocalZLevel(), true, false, 0f, 0.08f, false);
                }
            }
            catch { }

            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipEmpBlast, pos, 0.62f);
            Destroy(gameObject);
        }

        [HideFromIl2Cpp]
        internal static int DestroyAllOwnedBy(BasicCharacterController owner, bool destroyedByAttack = false)
        {
            if (owner == null || ActiveDrones.Count == 0) return 0;
            IntPtr ownerPtr = owner.Pointer;
            int killed = 0;
            for (int i = ActiveDrones.Count - 1; i >= 0; i--)
            {
                var d = ActiveDrones[i];
                if (d != null && d.IsAlive && d._ownerHost != null && d._ownerHost.Pointer == ownerPtr)
                {
                    d.PilotDiedSelfDestruct(destroyedByAttack);
                    killed++;
                }
            }
            return killed;
        }

        [HideFromIl2Cpp]
        private bool CanAttackerDamageDrone(BasicCharacterController attacker)
        {
            if (attacker == null) return true;
            var player = GameController.instance?.playerCharacter;
            if (player != null && attacker.Pointer == player.Pointer) return true;
            if (_ownerHost != null && attacker.Pointer == _ownerHost.Pointer) return false;
            int attCamp = attacker.characterData != null ? attacker.characterData.camp : 1;
            if (attCamp == _attackerCamp && NemesisCatalog.IsNemesisCustomCamp(_attackerCamp)) return false;
            return true;
        }

        [HideFromIl2Cpp]
        internal bool TakeDamage(float dmg, Vector2 hitPos, BasicCharacterController attacker, bool isExplosion = false)
        {
            if (_destroyed || this == null || gameObject == null || dmg <= 0.1f) return false;
            if (!CanAttackerDamageDrone(attacker)) return false;

            _hp -= dmg;
            _hitFlashTimer = 0.11f;
            NemesisRenderHelper.ResolveFxLayerAndSorting(out int fxLayer, out int fxSortId, out int fxBaseOrder);
            UpdateMiniHpBar(fxLayer, fxSortId, fxBaseOrder + 24);

            bool killed = _hp <= 0.01f;
            try
            {
                if (!isExplosion)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        float ang = UnityEngine.Random.Range(0f, 6.283f);
                        Vector2 end = hitPos + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * UnityEngine.Random.Range(0.35f, 0.90f);
                        NemesisCombatEffects.SpawnTracer(
                            hitPos, end,
                            new Color(1.0f, 0.88f, 0.35f, 0.96f),
                            new Color(1.0f, 0.36f, 0.12f, 0.12f),
                            0.055f, 0.14f, fxLayer, fxSortId);
                    }
                    NemesisCombatEffects.SpawnVoltArc(
                        hitPos, hitPos + UnityEngine.Random.insideUnitCircle * 0.55f,
                        0.15f, fxLayer, fxSortId);
                    NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, hitPos, 0.45f);
                }

                var player = GameController.instance?.playerCharacter;
                if (player != null && (attacker == null || attacker.Pointer == player.Pointer))
                {
                    if (attacker != null && attacker.Pointer == player.Pointer)
                    {
                        HitMarkerFX.Spawn(hitPos, killed ? HitMarkerKind.Kill : HitMarkerKind.Crit);
                    }
                }
            }
            catch { }

            if (killed)
            {
                _destroyed = true;
                WasDestroyedByAttack = true;
                Vector2 pos = transform.position;
                try
                {
                    for (int i = 0; i < 4; i++)
                    {
                        float ang = i * 1.57f + UnityEngine.Random.Range(-0.4f, 0.4f);
                        Vector2 end = pos + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 1.15f;
                        NemesisCombatEffects.SpawnVoltArc(pos, end, 0.25f, fxLayer, fxSortId);
                    }
                    var exp = NemesisAssets.GetCachedExplosionPrefab();
                    if (exp != null)
                    {
                        FactoryMechEffects.Explosion(exp, pos, null, 0.44f, ZedZone.Net.NetZLayers.LocalZLevel(), true, false, 0f, 0.10f, false);
                    }
                }
                catch { }
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipEmpBlast, pos, 0.65f);
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipSacDetonate, pos, 0.48f);
                Destroy(gameObject);
            }
            return true;
        }

        private static float SqrDistPointToSegment2D(Vector2 p, Vector2 a, Vector2 b, out Vector2 closest)
        {
            Vector2 ab = b - a;
            float len2 = ab.sqrMagnitude;
            if (len2 < 1e-6f)
            {
                closest = a;
                return (p - a).sqrMagnitude;
            }
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
            closest = a + ab * t;
            return (p - closest).sqrMagnitude;
        }

        [HideFromIl2Cpp]
        internal static bool TryInterceptBulletHit(BasicBullet bullet, ref RaycastHit2D vanillaResult)
        {
            if (ActiveDrones.Count == 0 || bullet == null || bullet.netVisualOnly) return false;

            Vector2 dir = ((Vector2)bullet.transform.right).normalized;
            if (dir.sqrMagnitude < 1e-4f) return false;

            Vector2 curPos = bullet.transform.position;
            Vector2 segA = curPos - dir * 0.25f;
            float stepLen = Mathf.Max(1.15f, bullet.bulletSpeed * Time.fixedDeltaTime + 0.50f);
            if (vanillaResult.collider != null && !vanillaResult.collider.isTrigger)
            {
                stepLen = Mathf.Min(stepLen, vanillaResult.distance + 0.15f);
            }
            Vector2 segB = curPos + dir * stepLen;

            const float hitRadiusSqr = 0.78f * 0.78f;
            IntPtr bulletPtr = bullet.Pointer;
            BasicCharacterController shooter = bullet.fireCharacter;

            NemesisKamikazeDrone bestDrone = null;
            float bestT = float.MaxValue;
            Vector2 bestHitPt = curPos;

            for (int i = ActiveDrones.Count - 1; i >= 0; i--)
            {
                var d = ActiveDrones[i];
                if (d == null || !d.IsAlive) continue;
                if (d._hitBulletPtrs.Contains(bulletPtr)) continue;
                if (!d.CanAttackerDamageDrone(shooter)) continue;
                if (shooter != null && Mathf.Abs(shooter.standVz - d._standVz) > 1) continue;

                Vector2 dPos = d.transform.position;
                float sqrD = SqrDistPointToSegment2D(dPos, segA, segB, out Vector2 closest);
                if (sqrD <= hitRadiusSqr)
                {
                    float projT = Vector2.Dot(closest - segA, dir);
                    if (projT < bestT)
                    {
                        bestT = projT;
                        bestDrone = d;
                        bestHitPt = closest;
                    }
                }
            }

            if (bestDrone == null) return false;

            bestDrone._hitBulletPtrs.Add(bulletPtr);
            float dmg = Mathf.Max(bullet.realDamage, bullet.bulletDamage);
            if (dmg <= 0.1f && bullet.fireWeapon != null)
            {
                try { dmg = Mathf.Max(22f, bullet.fireWeapon.damageFloat); } catch { dmg = 24f; }
            }
            dmg = Mathf.Max(dmg, 22f);

            bestDrone.TakeDamage(dmg, bestHitPt, shooter, isExplosion: false);

            bool canPenetrate = false;
            try
            {
                if (bullet.m_penetrateCounter < bullet.penetrateTime)
                {
                    bullet.m_penetrateCounter++;
                    canPenetrate = true;
                }
            }
            catch { }

            if (!canPenetrate)
            {
                NemesisTacticalProps.FinalizeBulletImpactVisuals(bullet, bestHitPt, false, default(RaycastHit2D));
                vanillaResult = default(RaycastHit2D);
            }
            else
            {
                try
                {
                    Vector2 prev2 = (Vector2)bullet.positionTemp;
                    if (prev2.sqrMagnitude < 1e-6f) prev2 = (Vector2)bullet.startPos;
                    float segSq = (bestHitPt - prev2).sqrMagnitude;
                    if (segSq > 0.0009f && segSq < 900f)
                        bullet.BulletTrailEffect(prev2, bestHitPt);
                }
                catch { }
            }
            return true;
        }

        [HideFromIl2Cpp]
        internal static void TryHitByMelee(HumanCharacterController attacker)
        {
            if (ActiveDrones.Count == 0 || attacker == null || attacker.deadFlag) return;
            Vector2 origin = attacker.transform.position;
            Vector2 look = attacker.lookDirection.sqrMagnitude > 1e-4f ? attacker.lookDirection.normalized : Vector2.right;

            float meleeDmg = 60f;
            try
            {
                if (attacker.meleeWeapon != null && attacker.meleeWeapon.weaponAttr != null)
                {
                    meleeDmg = Mathf.Max(meleeDmg, attacker.meleeWeapon.weaponAttr.damage);
                }
            }
            catch { }

            for (int i = ActiveDrones.Count - 1; i >= 0; i--)
            {
                var d = ActiveDrones[i];
                if (d == null || !d.IsAlive) continue;
                if (!d.CanAttackerDamageDrone(attacker)) continue;
                if (Mathf.Abs(attacker.standVz - d._standVz) > 1) continue;

                Vector2 dPos = d.transform.position;
                Vector2 delta = dPos - origin;
                float dist = delta.magnitude;
                if (dist > 2.90f) continue;

                if (dist <= 1.45f || Vector2.Dot(look, delta / dist) >= 0.20f)
                {
                    d.TakeDamage(meleeDmg, dPos, attacker, isExplosion: false);
                }
            }
        }

        [HideFromIl2Cpp]
        internal static void ApplyExplosionDamage(
            Vector2 center,
            float radius,
            float explodeDamage,
            BasicCharacterController instigator)
        {
            if (ActiveDrones.Count == 0) return;
            float effR = Mathf.Max(2.0f, radius) + 1.25f;
            float dmg = Mathf.Max(explodeDamage * 2.2f, 120f);
            for (int i = ActiveDrones.Count - 1; i >= 0; i--)
            {
                var d = ActiveDrones[i];
                if (d == null || !d.IsAlive) continue;
                Vector2 dPos = d.transform.position;
                if (Vector2.Distance(center, dPos) <= effR)
                {
                    d.TakeDamage(dmg, dPos, instigator, isExplosion: true);
                }
            }
        }

        [HideFromIl2Cpp]
        private static bool TryCheckDroneWallBlock(Vector2 from, Vector2 dir, float dist, out RaycastHit2D wallHit)
        {
            wallHit = default;
            if (dist <= 1e-4f || dir.sqrMagnitude <= 1e-6f) return false;
            try
            {
                var hits = Physics2D.CircleCastAll(from, 0.24f, dir.normalized, dist + 0.12f);
                if (hits != null)
                {
                    float bestD = float.MaxValue;
                    bool blocked = false;
                    for (int i = 0; i < hits.Length; i++)
                    {
                        var col = hits[i].collider;
                        if (!NemesisCombatEffects.IsOpaqueWallOrDoorCollider(col)) continue;
                        if (hits[i].distance < bestD)
                        {
                            bestD = hits[i].distance;
                            wallHit = hits[i];
                            blocked = true;
                        }
                    }
                    return blocked;
                }
            }
            catch { }
            return false;
        }

        [HideFromIl2Cpp]
        private BasicCharacterController ResolveDroneTarget(Vector2 pos)
        {
            NemesisHumanUnit ownerUnit = null;
            if (_ownerHost != null) NemesisHumanUnit.TryGet(_ownerHost, out ownerUnit);

            if (_lockedTarget != null && !_lockedTarget.deadFlag &&
                NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(_attackerCamp, _lockedTarget, ownerUnit))
            {
                return _lockedTarget;
            }
            _lockedTarget = null;

            var gc = GameController.instance;
            if (gc == null) return null;

            BasicCharacterController best = null;
            float bestD2 = 34f * 34f;

            var player = gc.playerCharacter;
            if (player != null && !player.deadFlag &&
                NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(_attackerCamp, player, ownerUnit))
            {
                Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                    ? (Vector2)player.drivingVehicle.transform.position
                    : (Vector2)player.transform.position;
                float d2 = (pPos - pos).sqrMagnitude;
                if (d2 < bestD2 &&
                    !NemesisCitadelBuildings.AreSeparatedByClosedBuilding(pos, pPos) &&
                    NemesisCombatEffects.HasLineOfSight(pos, pPos))
                {
                    bestD2 = d2;
                    best = player;
                }
            }

            var chars = gc.characterList;
            if (chars != null)
            {
                for (int i = 0; i < chars.Count; i++)
                {
                    var ch = chars[i];
                    if (ch == null || ch.deadFlag || ch == player || ch == _ownerHost) continue;
                    if (!NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(_attackerCamp, ch, ownerUnit)) continue;
                    Vector2 cPos = ch.transform.position;
                    float d2 = (cPos - pos).sqrMagnitude;
                    if (d2 < bestD2 &&
                        !NemesisCitadelBuildings.AreSeparatedByClosedBuilding(pos, cPos) &&
                        NemesisCombatEffects.HasLineOfSight(pos, cPos))
                    {
                        bestD2 = d2;
                        best = ch;
                    }
                }
            }

            _lockedTarget = best;
            return best;
        }

        public void Update()
        {
            if (_destroyed || Time.timeScale <= 0.001f) return;
            if (_hadOwnerHost && (_ownerHost == null || _ownerHost.deadFlag || _ownerHost.hp <= 0.01f))
            {
                PilotDiedSelfDestruct(destroyedByAttack: false);
                return;
            }

            float dt = Time.deltaTime;
            if (_hitFlashTimer > 0f)
            {
                _hitFlashTimer = Mathf.Max(0f, _hitFlashTimer - dt);
                Color flashCol = _hitFlashTimer > 0f ? new Color(1.0f, 0.35f, 0.30f, 1.0f) : Color.white;
                if (_rig3D != null) _rig3D.SetTint(flashCol);
                else if (_sr != null) _sr.color = flashCol;
            }

            _lifeLeft -= dt;
            if (_lifeLeft <= 0f)
            {
                Detonate(false, null);
                return;
            }

            Vector2 pos = transform.position;
            var tgtChar = ResolveDroneTarget(pos);
            if (tgtChar == null || tgtChar.deadFlag)
            {
                _destroyed = true;
                Destroy(gameObject);
                return;
            }

            var hum = tgtChar.TryCast<HumanCharacterController>();
            bool inVeh = hum != null && hum.isDriving && hum.drivingVehicle != null;
            Vector2 tgt = inVeh
                ? (Vector2)hum.drivingVehicle.transform.position
                : (Vector2)tgtChar.transform.position;

            Vector2 toTgt = tgt - pos;
            float dist = toTgt.magnitude;
            float hitDist = dist;
            if (inVeh)
            {
                Vector2 closest = tgt;
                try { closest = hum.drivingVehicle.GetClosestBodyPoint(pos); } catch { }
                hitDist = Vector2.Distance(pos, closest);
            }

            Vector2 moveDir = dist > 0.05f ? (toTgt / dist) : _heading2D;
            if (dist > 0.05f)
            {
                float step = 5.15f * dt;
                float bob = Mathf.Sin(Time.time * 12f) * 0.15f;
                bool directBlocked = TryCheckDroneWallBlock(pos, moveDir, step, out _);
                if (!directBlocked)
                {
                    _wallBlockedTime = 0f;
                    pos += moveDir * step;
                }
                else
                {
                    _wallBlockedTime += dt;
                    Vector2 tanA = new Vector2(-moveDir.y, moveDir.x);
                    Vector2 tanB = -tanA;
                    bool clearA = !TryCheckDroneWallBlock(pos, tanA, step * 0.85f, out _);
                    bool clearB = !TryCheckDroneWallBlock(pos, tanB, step * 0.85f, out _);
                    if (clearA || clearB)
                    {
                        Vector2 chosenTan = clearA && clearB
                            ? ((Vector2.Distance(pos + tanA, tgt) <= Vector2.Distance(pos + tanB, tgt)) ? tanA : tanB)
                            : (clearA ? tanA : tanB);
                        pos += chosenTan * (step * 0.72f);
                        moveDir = chosenTan;
                    }
                    if (_wallBlockedTime >= 2.2f)
                    {
                        Detonate(true, null);
                        return;
                    }
                }

                transform.position = new Vector3(pos.x, pos.y + bob * dt, 0f);
                _heading2D = Vector2.Lerp(_heading2D, moveDir, Mathf.Clamp01(dt * 12f)).normalized;
                if (_rig3D != null)
                {
                    _rotorSpinDeg = (_rotorSpinDeg + dt * 1360f) % 3600f;
                    if (_sr != null)
                    {
                        _rig3D.SyncSorting(gameObject.layer, _sr.sortingLayerID, _sr.sortingOrder);
                        UpdateMiniHpBar(gameObject.layer, _sr.sortingLayerID, _sr.sortingOrder + 6);
                    }
                    _rig3D.UpdatePoseAndRender(_heading2D, _rotorSpinDeg, Time.time);
                }
                else if (_sr != null)
                {
                    _sr.flipX = moveDir.x < 0f;
                    UpdateMiniHpBar(gameObject.layer, _sr.sortingLayerID, _sr.sortingOrder + 6);
                }
            }

            if (_aimLr != null)
            {
                Vector3 beamStart = transform.position;
                if (NemesisCombatEffects.TraceSightWallHit(pos, tgt, out _))
                {
                    _aimLr.enabled = false;
                }
                else
                {
                    _aimLr.enabled = true;
                    _aimLr.SetPosition(0, beamStart);
                    _aimLr.SetPosition(1, new Vector3(tgt.x, tgt.y, 0f));
                }
            }

            if (hitDist <= 1.25f && NemesisCombatEffects.HasLineOfSight(pos, tgt))
            {
                Detonate(true, tgtChar);
            }
        }

        [HideFromIl2Cpp]
        private void Detonate(bool hitTarget, BasicCharacterController primaryTarget)
        {
            if (_destroyed) return;
            _destroyed = true;
            Vector2 pos = transform.position;
            try
            {
                var exp = NemesisAssets.GetCachedExplosionPrefab();
                if (exp != null)
                {
                    FactoryMechEffects.Explosion(exp, pos, null, 0.55f, ZedZone.Net.NetZLayers.LocalZLevel(), true, false, 0f, 0.1f, false);
                }
            }
            catch { }
            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipSacDetonate, pos, 0.55f);

            if (hitTarget)
            {
                NemesisHumanUnit ownerUnit = null;
                if (_ownerHost != null) NemesisHumanUnit.TryGet(_ownerHost, out ownerUnit);

                if (primaryTarget != null && !primaryTarget.deadFlag &&
                    NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(_attackerCamp, primaryTarget, ownerUnit))
                {
                    var hum = primaryTarget.TryCast<HumanCharacterController>();
                    Vector2 pPos = (hum != null && hum.isDriving && hum.drivingVehicle != null)
                        ? (Vector2)hum.drivingVehicle.transform.position
                        : (Vector2)primaryTarget.transform.position;
                    if (NemesisCombatEffects.HasLineOfSight(pos, pPos))
                    {
                        Vector2 push = (pPos - pos).sqrMagnitude > 1e-4f ? (pPos - pos).normalized : Vector2.right;
                        NemesisCombatEffects.ApplyDamageToAnyCharacter(primaryTarget, 240f * _dmgScale, 15f * _dmgScale, pos, push * 220f, _ownerHost, 3);
                    }
                }

                // AoE splash on other nearby hostile characters (strict LOS wall check)
                var gc = GameController.instance;
                var chars = gc != null ? gc.characterList : null;
                if (chars != null)
                {
                    for (int i = 0; i < chars.Count; i++)
                    {
                        var ch = chars[i];
                        if (ch == null || ch.deadFlag || ch == primaryTarget || ch == _ownerHost) continue;
                        if (!NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(_attackerCamp, ch, ownerUnit)) continue;
                        Vector2 cPos = ch.transform.position;
                        if (Vector2.Distance(pos, cPos) <= 2.3f && NemesisCombatEffects.HasLineOfSight(pos, cPos))
                        {
                            Vector2 push = (cPos - pos).sqrMagnitude > 1e-4f ? (cPos - pos).normalized : Vector2.right;
                            NemesisCombatEffects.ApplyDamageToAnyCharacter(ch, 160f * _dmgScale, 16f * _dmgScale, pos, push * 180f, _ownerHost, 2);
                        }
                    }
                }
            }
            Destroy(gameObject);
        }

        [HideFromIl2Cpp]
        internal static void OnBulletLifecycleReset(IntPtr bulletPtr)
        {
            for (int i = 0; i < ActiveDrones.Count; i++)
            {
                var d = ActiveDrones[i];
                if (d != null) d._hitBulletPtrs.Remove(bulletPtr);
            }
        }

        public void OnDestroy()
        {
            _destroyed = true;
            _hitBulletPtrs.Clear();
            _rig3D?.Dispose();
            _rig3D = null;
            ActiveDrones.Remove(this);
        }
    }
}
