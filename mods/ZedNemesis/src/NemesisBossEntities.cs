using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ZedNemesis
{
    internal sealed class NemesisUgvEntity
    {
        private readonly GameObject _rootGo;
        private readonly NemesisUgvRig3D _rig3D;
        private readonly SpriteRenderer _shadowSr;
        private readonly SpriteRenderer _pulseRingSr;
        private readonly SpriteRenderer _hpBgSr;
        private readonly SpriteRenderer _hpFillSr;
        private readonly GameObject _chuteGo;
        private readonly HashSet<IntPtr> _hitBulletPtrs = new HashSet<IntPtr>();

        internal Vector2 Pos;
        internal Vector2 BodyDir = Vector2.down;
        internal Vector2 TurretDir = Vector2.down;
        internal float Hp;
        internal float MaxHp;
        internal bool Alive = true;
        internal bool DestroyedByPlayer;

        private float _dropTimer;
        private float _dropDuration = 1.05f;
        private float _fireCooldown;
        private int _burstLeft;
        private float _burstStepTimer;
        private float _hitFlashUntil;
        private float _pulsePhase;
        private float _coverScanTimer;
        private Vector2 _desiredMovePos;
        private Vector2 _curVel;
        private float _stuckTimer;
        private Vector2 _lastPos;
        private float _flankSide = 1f;
        private float _flankSwitchTimer;
        private Vector2 _unstuckAnchorPos;
        private float _unstuckStallTimer;
        private float _unstuckCooldown;
        private bool _unstuckAnchorInit;
        private float _lastFireTime = -99f;
        private float _dmgWinStart = -99f;
        private float _dmgWinOut;
        private int _sortLayerId;
        private int _worldLayer;
        private int _baseOrder;

        internal NemesisUgvEntity(Vector2 dropTarget, float hpScale, float dmgScale)
        {
            Pos = dropTarget;
            _lastPos = dropTarget;
            _desiredMovePos = dropTarget;
            _flankSide = (NemesisBossEntities.ActiveUgvs.Count % 2 == 0) ? 1f : -1f;
            _flankSwitchTimer = UnityEngine.Random.Range(3.5f, 5.5f);
            _unstuckAnchorPos = dropTarget;
            _unstuckAnchorInit = true;
            MaxHp = Mathf.Round(9500f * Mathf.Clamp(hpScale, 0.20f, 4.0f));
            Hp = MaxHp;
            _dropTimer = _dropDuration;
            _fireCooldown = UnityEngine.Random.Range(2.4f, 3.4f);

            NemesisRenderHelper.ResolveFxLayerAndSorting(out _worldLayer, out _sortLayerId, out _baseOrder);

            _rootGo = new GameObject("NemesisBoss_UGV");
            _rootGo.hideFlags = HideFlags.HideAndDontSave;
            _rootGo.layer = _worldLayer;
            _rootGo.transform.position = new Vector3(Pos.x, Pos.y + 9.5f, 0f);

            _shadowSr = CreateSubSprite("Shadow", NemesisAssets.SoftShadowSprite, new Color(0f, 0f, 0f, 0.45f), new Vector3(1.55f, 0.95f, 1f), _baseOrder - 3);
            _pulseRingSr = CreateSubSprite("SpeakerPulse", NemesisAssets.WhiteGlowDiscSprite, new Color(1.0f, 0.25f, 0.20f, 0.30f), new Vector3(2.2f, 1.3f, 1f), _baseOrder - 2);
            _chuteGo = CreateParachuteGo(_worldLayer, _sortLayerId, _baseOrder + 35);

            _rig3D = NemesisUgvRig3D.TryCreate(_rootGo.transform);
            if (_rig3D != null)
            {
                _rig3D.SyncSorting(_worldLayer, _sortLayerId, _baseOrder + 8);
                _rig3D.Render(BodyDir, TurretDir, false, Time.time, true);
            }

            CreateHpBar(2.20f, 1.55f, out _hpBgSr, out _hpFillSr);
            UpdateHpBar();
        }

        private SpriteRenderer CreateSubSprite(string nm, Sprite sp, Color col, Vector3 scale, int sortOrder)
        {
            var go = new GameObject(nm);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = _worldLayer;
            go.transform.SetParent(_rootGo.transform, false);
            go.transform.localScale = scale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp ?? NemesisAssets.WhiteGlowDiscSprite;
            sr.color = col;
            sr.sortingLayerID = _sortLayerId;
            sr.sortingOrder = sortOrder;
            return sr;
        }

        private GameObject CreateParachuteGo(int layer, int sortLayer, int sortOrder)
        {
            var go = new GameObject("AirDropChute");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            go.transform.SetParent(_rootGo.transform, false);
            go.transform.localPosition = new Vector3(0f, 2.3f, 0f);
            go.transform.localScale = new Vector3(2.4f, 1.45f, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = NemesisAssets.WhiteGlowDiscSprite;
            sr.color = new Color(0.74f, 0.72f, 0.68f, 0.85f);
            sr.sortingLayerID = sortLayer;
            sr.sortingOrder = sortOrder;
            return go;
        }

        private void CreateHpBar(float yOff, float width, out SpriteRenderer bg, out SpriteRenderer fill)
        {
            NemesisBossEntities.CreateOverheadBarPair(
                _rootGo.transform, "Hp", yOff, width, 0.15f, 0.09f,
                new Color(0.95f, 0.34f, 0.22f, 0.96f),
                _worldLayer, _sortLayerId, _baseOrder + 35,
                out bg, out fill);
        }

        private void UpdateHpBar()
        {
            if (_hpBgSr == null || _hpFillSr == null) return;
            _hpBgSr.sortingLayerID = _sortLayerId;
            _hpBgSr.sortingOrder = _baseOrder + 35;
            _hpFillSr.sortingLayerID = _sortLayerId;
            _hpFillSr.sortingOrder = _baseOrder + 36;
            float r = Mathf.Clamp01(Hp / Mathf.Max(1f, MaxHp));
            _hpFillSr.transform.localScale = new Vector3(1.55f * 0.96f * r, 0.09f, 1f);
            _hpFillSr.color = r > 0.45f ? new Color(0.98f, 0.48f, 0.18f, 0.96f) : new Color(0.98f, 0.20f, 0.18f, 0.98f);
        }

        internal void Tick(float dt, IronCitadelSite hqSite, Vector2 playerPos, HumanCharacterController player, float dmgScale)
        {
            if (!Alive || _rootGo == null) return;
            NemesisRenderHelper.ResolveFxLayerAndSorting(out _worldLayer, out _sortLayerId, out _baseOrder);

            // Air drop descent phase
            if (_dropTimer > 0f)
            {
                _dropTimer -= dt;
                float u = 1f - Mathf.Clamp01(_dropTimer / _dropDuration);
                float h = (1f - u * u) * 9.5f;
                _rootGo.transform.position = new Vector3(Pos.x, Pos.y + h, 0f);
                if (_shadowSr != null)
                {
                    _shadowSr.transform.localPosition = new Vector3(0f, -h, 0f);
                    float sScale = Mathf.Lerp(0.7f, 1.55f, u);
                    _shadowSr.transform.localScale = new Vector3(sScale, sScale * 0.62f, 1f);
                }
                if (_dropTimer <= 0f)
                {
                    if (_chuteGo != null) UnityEngine.Object.Destroy(_chuteGo);
                    if (_shadowSr != null) _shadowSr.transform.localPosition = Vector3.zero;
                    _rootGo.transform.position = new Vector3(Pos.x, Pos.y, 0f);
                    NemesisBossAudio.PlayAtGlobal(NemesisBossAudio.ClipMechLand, Pos, 0.55f);
                }
                _rig3D?.SyncSorting(_worldLayer, _sortLayerId, _baseOrder + 8);
                _rig3D?.Render(BodyDir, TurretDir, false, Time.time, true);
                return;
            }

            // Speaker pulse wave ring animation (Boss Track 1 emitter)
            _pulsePhase += dt * 2.4f;
            if (_pulseRingSr != null)
            {
                float w = _pulsePhase - Mathf.Floor(_pulsePhase);
                float ringS = Mathf.Lerp(1.6f, 4.4f, w);
                _pulseRingSr.transform.localScale = new Vector3(ringS, ringS * 0.62f, 1f);
                _pulseRingSr.color = new Color(1.0f, 0.24f, 0.20f, (1f - w) * 0.26f);
            }

            _flankSwitchTimer -= dt;
            if (_flankSwitchTimer <= 0f)
            {
                _flankSwitchTimer = UnityEngine.Random.Range(4.2f, 5.8f);
                _flankSide = -_flankSide;
            }

            // Smart AI: shield nearby Iron Order infantry, or switch to wide-area guerrilla orbiting when solo
            _coverScanTimer -= dt;
            if (_coverScanTimer <= 0f)
            {
                _coverScanTimer = 0.28f;
                _desiredMovePos = ComputeShieldCoverPosition(playerPos);
            }

            Vector2 toDest = _desiredMovePos - Pos;
            float distToDest = toDest.magnitude;
            bool attemptedMove = distToDest > 0.45f;
            Vector2 posBeforeMove = Pos;
            if (attemptedMove)
            {
                Vector2 moveDir = toDest / distToDest;
                float speed = Mathf.Min(3.65f, distToDest * 2.2f);
                Vector2 nextPos = Pos + moveDir * (speed * dt);
                if (!IsBlockedByWall(Pos, nextPos))
                {
                    Pos = nextPos;
                    _curVel = moveDir * speed;
                }
                else
                {
                    // Slide along free axis if obstructed
                    Vector2 tryX = Pos + new Vector2(moveDir.x * speed * dt, 0f);
                    Vector2 tryY = Pos + new Vector2(0f, moveDir.y * speed * dt);
                    if (!IsBlockedByWall(Pos, tryX)) Pos = tryX;
                    else if (!IsBlockedByWall(Pos, tryY)) Pos = tryY;
                }
            }
            else
            {
                _curVel = Vector2.zero;
            }
            bool movedThisTick = Vector2.Distance(Pos, posBeforeMove) > 0.005f;

            if (Vector2.Distance(Pos, _lastPos) < 0.02f * dt && distToDest > 1.2f)
            {
                _stuckTimer += dt;
                if (_stuckTimer > 1.2f)
                {
                    _stuckTimer = 0f;
                    _flankSide = -_flankSide;
                    Vector2 away = (Pos - playerPos).sqrMagnitude > 1e-4f ? (Pos - playerPos).normalized : Vector2.right;
                    float rad = 65f * _flankSide * Mathf.Deg2Rad;
                    Vector2 rot = new Vector2(away.x * Mathf.Cos(rad) - away.y * Mathf.Sin(rad), away.x * Mathf.Sin(rad) + away.y * Mathf.Cos(rad));
                    _desiredMovePos = playerPos + rot * 15.5f;
                }
            }
            else
            {
                _stuckTimer = 0f;
                _lastPos = Pos;
            }

            // Verified path-blocked emergency thruster unstuck (only if genuinely unable to move & blocked)
            if (_unstuckCooldown > 0f) _unstuckCooldown = Mathf.Max(0f, _unstuckCooldown - dt);
            bool ugvHasLos = NemesisCombatEffects.HasLineOfSight(Pos, playerPos);
            float ugvPlayerDist = Vector2.Distance(Pos, playerPos);
            if (!_unstuckAnchorInit || Vector2.Distance(Pos, _unstuckAnchorPos) >= 0.65f)
            {
                _unstuckAnchorPos = Pos;
                _unstuckStallTimer = 0f;
                _unstuckAnchorInit = true;
            }
            else if (ugvHasLos && ugvPlayerDist <= 27.5f && (_burstLeft > 0 || (Time.time - _lastFireTime) < 2.2f) && distToDest <= 2.4f)
            {
                _unstuckStallTimer = 0f;
            }
            else if (_unstuckCooldown <= 0f && !movedThisTick && (distToDest > 1.8f || !ugvHasLos))
            {
                bool blockedLocally = !ugvHasLos || NemesisBossEntities.CountOpenWalkDirs(Pos, 1.25f, checkWreck: false) <= 3;
                if (blockedLocally)
                {
                    _unstuckStallTimer += dt;
                    if (_unstuckStallTimer >= 3.8f)
                    {
                        _unstuckStallTimer = 0f;
                        _unstuckCooldown = 7.5f;
                        if (NemesisIronCitadel.TryFindOpenBossRelocatePoint(hqSite, playerPos, Pos, 13.0f, 19.5f, 1.8f, true, out Vector2 escapePos))
                        {
                            NemesisCombatEffects.SpawnVoltArc(Pos, Pos + new Vector2(0f, 1.0f), 0.30f, _worldLayer, _sortLayerId);
                            NemesisCombatEffects.SpawnVoltArc(escapePos + new Vector2(0f, 1.0f), escapePos, 0.30f, _worldLayer, _sortLayerId);
                            Pos = escapePos;
                            _desiredMovePos = escapePos;
                            _unstuckAnchorPos = escapePos;
                            _lastPos = escapePos;
                        }
                    }
                }
                else
                {
                    _unstuckStallTimer = Mathf.Max(0f, _unstuckStallTimer - dt * 1.5f);
                }
            }

            // Always face heavy sloped frontal shield toward the player while turret tracks player independently!
            Vector2 toPlayer = (playerPos - Pos);
            if (toPlayer.sqrMagnitude > 1e-4f)
            {
                Vector2 aimDir = toPlayer.normalized;
                BodyDir = Vector2.Lerp(BodyDir, aimDir, Mathf.Clamp01(dt * 4.2f)).normalized;
                TurretDir = Vector2.Lerp(TurretDir, aimDir, Mathf.Clamp01(dt * 8.5f)).normalized;
            }

            _rootGo.transform.position = new Vector3(Pos.x, Pos.y, 0f);
            bool flash = Time.time < _hitFlashUntil;
            _rig3D?.SyncSorting(_worldLayer, _sortLayerId, _baseOrder + 8);
            _rig3D?.Render(BodyDir, TurretDir, flash, Time.time, false);
            UpdateHpBar();

            // 5.56 Twin Automatic Machine Gun Fire (guerrilla range 27.5m, paced for kiting)
            float pDist = toPlayer.magnitude;
            if (player != null && !player.deadFlag && pDist <= 27.5f && NemesisCombatEffects.HasLineOfSight(Pos, playerPos))
            {
                if (_burstLeft > 0)
                {
                    _burstStepTimer -= dt;
                    if (_burstStepTimer <= 0f)
                    {
                        _burstLeft--;
                        _burstStepTimer = 0.145f;
                        Fire556Shot(playerPos, player, dmgScale);
                    }
                }
                else
                {
                    _fireCooldown -= dt;
                    if (_fireCooldown <= 0f)
                    {
                        _burstLeft = 3;
                        _burstStepTimer = 0f;
                        _fireCooldown = UnityEngine.Random.Range(3.60f, 4.60f);
                    }
                }
            }
        }

        private Vector2 ComputeShieldCoverPosition(Vector2 playerPos)
        {
            NemesisHumanUnit bestAlly = null;
            float bestScore = float.MaxValue;

            for (int i = 0; i < NemesisHumanUnit.LiveHumans.Count; i++)
            {
                var hu = NemesisHumanUnit.LiveHumans[i];
                if (hu == null || !hu.IsAlive || hu.Host == null || hu.Def == null) continue;
                if (hu.Def.Faction != NemesisFaction.IronOrder) continue;
                Vector2 aPos = hu.Host.transform.position;
                float dToMe = Vector2.Distance(Pos, aPos);
                if (dToMe > 28f) continue;

                float priority = dToMe;
                if (hu.Host.hp < hu.Host.maxHP * 0.7f) priority -= 5f;
                if (hu.Def.Kind == NemesisKind.IronJuggernaut || hu.Def.Kind == NemesisKind.IronSniper) priority -= 4f;
                if (priority < bestScore)
                {
                    bestScore = priority;
                    bestAlly = hu;
                }
            }

            if (bestAlly != null && bestAlly.Host != null)
            {
                Vector2 allyPos = bestAlly.Host.transform.position;
                Vector2 allyToPlayer = playerPos - allyPos;
                float d = allyToPlayer.magnitude;
                if (d > 1.5f)
                {
                    Vector2 dir = allyToPlayer / d;
                    // Position 2.5m in front of the Iron Order ally directly blocking player sightlines
                    Vector2 shieldSpot = allyPos + dir * Mathf.Min(2.85f, d * 0.45f);
                    // Spread out cleanly if another UGV is already sitting nearby
                    for (int k = 0; k < NemesisBossEntities.ActiveUgvs.Count; k++)
                    {
                        var other = NemesisBossEntities.ActiveUgvs[k];
                        if (other == this || !other.Alive) continue;
                        if (Vector2.Distance(other.Pos, shieldSpot) < 3.0f)
                        {
                            Vector2 perp = new Vector2(-dir.y, dir.x);
                            shieldSpot += perp * ((k % 2 == 0 ? 1f : -1f) * 2.8f);
                            break;
                        }
                    }
                    return shieldSpot;
                }
            }

            // No infantry left: wide-area guerrilla flank orbiting between 13.5m and 19.5m!
            Vector2 fromP = Pos - playerPos;
            float curDist = fromP.magnitude;
            Vector2 dirOut = curDist > 0.1f ? (fromP / curDist) : Vector2.right;
            float flankDeg = curDist < 9.5f ? (40f * _flankSide) : (65f * _flankSide);
            float rad = flankDeg * Mathf.Deg2Rad;
            Vector2 rot = new Vector2(dirOut.x * Mathf.Cos(rad) - dirOut.y * Mathf.Sin(rad), dirOut.x * Mathf.Sin(rad) + dirOut.y * Mathf.Cos(rad));
            float targetR = curDist < 9.5f ? 16.5f : Mathf.Clamp(curDist, 13.5f, 19.5f);
            return playerPos + rot * targetR;
        }

        private static bool IsBlockedByWall(Vector2 from, Vector2 to)
        {
            if (NemesisCombatEffects.TraceSightWallHit(from, to, out _)) return true;
            if (NemesisVoxelFortressBuilder.IsPointUnderBuildingRoof(to, 0)) return true;
            return false;
        }

        private void Fire556Shot(Vector2 playerPos, HumanCharacterController player, float dmgScale)
        {
            _lastFireTime = Time.time;
            Vector2 aimDir = TurretDir.sqrMagnitude > 1e-4f ? TurretDir.normalized : Vector2.down;
            float spreadRad = UnityEngine.Random.Range(-7.5f, 7.5f) * Mathf.Deg2Rad;
            float cs = Mathf.Cos(spreadRad);
            float sn = Mathf.Sin(spreadRad);
            Vector2 dir = new Vector2(aimDir.x * cs - aimDir.y * sn, aimDir.x * sn + aimDir.y * cs);
            Vector2 muzzle = Pos + dir * 0.95f + new Vector2(0f, 0.52f);
            Vector2 endPt = muzzle + dir * 28f;

            if (NemesisCombatEffects.TraceSightWallHit(muzzle, endPt, out Vector2 hitW))
            {
                endPt = hitW;
            }
            else if (Vector2.Distance(muzzle, playerPos) <= 28f)
            {
                // Ray-to-circle player hit test
                Vector2 toP = playerPos - muzzle;
                float proj = Vector2.Dot(toP, dir);
                if (proj > 0f)
                {
                    Vector2 closest = muzzle + dir * proj;
                    float miss = Vector2.Distance(closest, playerPos);
                    float hitRad = (player.isDriving && player.drivingVehicle != null) ? 1.55f : 0.72f;
                    if (miss <= hitRad)
                    {
                        endPt = closest;
                        NemesisCombatEffects.ApplyDamageToPlayerOrVehicle(
                            13.5f * dmgScale, 11.0f * dmgScale, closest, dir * 85f, null, 2);
                    }
                }
            }

            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipP90Burst, muzzle, 0.56f);
            NemesisCombatEffects.SpawnTracer(
                muzzle, endPt,
                new Color(1.0f, 0.86f, 0.36f, 0.96f),
                new Color(1.0f, 0.42f, 0.12f, 0.22f),
                0.055f, 0.11f, _worldLayer, _sortLayerId);
        }

        internal void ResetBulletTrack(IntPtr ptr)
        {
            _hitBulletPtrs.Remove(ptr);
        }

        internal bool TryRayTestBullet(IntPtr ptr, Vector2 segA, Vector2 segB, Vector2 dir, out Vector2 hitPt, out float hitAlongT)
        {
            hitPt = Pos;
            hitAlongT = float.MaxValue;
            if (!Alive || _dropTimer > 0.15f) return false;
            if (_hitBulletPtrs.Contains(ptr)) return false;

            if (_rig3D != null && _rig3D.TryRayTestSilhouette(segA, segB, dir, out hitPt, out hitAlongT))
            {
                return true;
            }

            bool any = false;
            if (NemesisBossEntities.TestCircleHitAlongSeg(Pos, 1.32f, segA, segB, dir, ref hitAlongT, ref hitPt)) any = true;
            if (NemesisBossEntities.TestCircleHitAlongSeg(Pos + new Vector2(0f, 0.58f), 1.22f, segA, segB, dir, ref hitAlongT, ref hitPt)) any = true;
            return any;
        }

        internal void ApplyBulletHit(BasicCharacterController fireChar, float rawDmg, IntPtr ptr, Vector2 hitPt, Vector2 segA)
        {
            if (_hitBulletPtrs.Count > 512) _hitBulletPtrs.Clear();
            _hitBulletPtrs.Add(ptr);

            // Frontal sloped armor mitigates bullets; flanking sides/rear deals bonus crit damage!
            Vector2 hitFrom = (segA - Pos).sqrMagnitude > 1e-6f ? (segA - Pos).normalized : -BodyDir.normalized;
            float frontDot = Vector2.Dot(hitFrom, BodyDir.normalized);
            float armorMul = frontDot > 0.35f ? 0.36f : (frontDot < -0.25f ? 1.35f : 0.85f);

            TakeDamage(rawDmg * armorMul, hitPt, fireChar, isExplosion: false);
        }

        internal bool TakeDamage(float dmg, Vector2 hitPos, BasicCharacterController attacker, bool isExplosion)
        {
            if (!Alive || dmg <= 0.1f) return false;
            if (!isExplosion)
            {
                dmg = Mathf.Min(dmg, MaxHp * 0.10f);
            }
            else
            {
                dmg = Mathf.Min(dmg * 1.25f, MaxHp * 0.18f);
            }
            dmg = NemesisCombatEffects.ApplySoftBurstWindowCap(
                ref _dmgWinStart, ref _dmgWinOut, dmg,
                MaxHp * (isExplosion ? 0.32f : 0.22f),
                MaxHp * (isExplosion ? 0.48f : 0.34f),
                1.0f);
            Hp -= dmg;
            _hitFlashUntil = Time.time + 0.10f;
            UpdateHpBar();

            if (!isExplosion)
            {
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, hitPos, 0.55f);
                NemesisBossEntities.SpawnImpactSparks(
                    hitPos,
                    new Color(1f, 0.88f, 0.35f, 0.96f),
                    new Color(1f, 0.36f, 0.12f, 0.16f),
                    3, _worldLayer, _sortLayerId);
                var player = GameController.instance?.playerCharacter;
                if (player != null && (attacker == null || attacker.Pointer == player.Pointer))
                {
                    try { HitMarkerFX.Spawn(hitPos, Hp <= 0.01f ? HitMarkerKind.Kill : HitMarkerKind.Crit); } catch { }
                }
            }

            if (Hp <= 0.01f)
            {
                DestroyWithExplosion(byPlayer: true);
            }
            return true;
        }

        internal void DestroyWithExplosion(bool byPlayer)
        {
            if (!Alive) return;
            Alive = false;
            DestroyedByPlayer = byPlayer;
            try
            {
                var exp = NemesisAssets.GetCachedExplosionPrefab();
                if (exp != null)
                {
                    FactoryMechEffects.Explosion(exp, Pos, null, 0.65f, ZedZone.Net.NetZLayers.LocalZLevel(), true, false, 0f, 0.14f, false);
                }
                NemesisCombatEffects.SpawnVoltArc(Pos, Pos + UnityEngine.Random.insideUnitCircle * 1.4f, 0.35f, _worldLayer, _sortLayerId);
            }
            catch { }
            NemesisBossAudio.TriggerSpeakerStaticGlitch(Pos);
            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipEmpBlast, Pos, 0.72f);
            Dispose();
        }

        internal void Dispose()
        {
            Alive = false;
            _rig3D?.Dispose();
            if (_rootGo != null) UnityEngine.Object.Destroy(_rootGo);
        }
    }

    internal sealed class NemesisIronMechEntity
    {
        private readonly GameObject _rootGo;
        private readonly NemesisIronMechRig3D _rig3D;
        private readonly SpriteRenderer _shadowSr;
        private SpriteRenderer _hpBgSr;
        private SpriteRenderer _hpFillSr;
        private SpriteRenderer _shieldBgSr;
        private SpriteRenderer _shieldFillSr;
        private LineRenderer _shieldRingLr;
        private readonly HashSet<IntPtr> _hitBulletPtrs = new HashSet<IntPtr>();

        internal Vector2 Pos;
        internal Vector2 LegDir = Vector2.down;
        internal Vector2 TorsoDir = Vector2.down;
        internal float Hp;
        internal float MaxHp;
        internal float ShieldHp;
        internal float ShieldMaxHp;
        internal bool Alive = true;
        internal bool PowerCutWeakened;

        private float _walkPhase;
        private float _barrelSpinDeg;
        private float _recoilOffset;
        private float _hitFlashUntil;
        private float _vulcanBurstCooldown = 3.2f;
        private float _vulcanWindupTimer;
        private int _vulcanShotsLeft;
        private float _vulcanStepTimer;
        private float _missileCooldown = 9.5f;
        private float _burstWindowStart = -99f;
        private float _burstWindowDmg;
        private int _swarmSalvoLeft;
        private float _swarmStepTimer;
        private int _swarmLaunchedInSalvo;
        private Vector2 _flankSpot;
        private float _flankTimer;
        private float _strafeDir = 1f;
        private Vector2 _unstuckAnchorPos;
        private float _unstuckStallTimer;
        private float _unstuckCooldown;
        private bool _unstuckAnchorInit;
        private float _lastFireTime = -99f;
        private int _worldLayer;
        private int _sortLayerId;
        private int _baseOrder;

        internal NemesisIronMechEntity(Vector2 pos, bool powerCut, float hpScale)
        {
            Pos = pos;
            _flankSpot = pos;
            _strafeDir = (NemesisBossEntities.ActiveMechs.Count % 2 == 0) ? 1f : -1f;
            _flankTimer = 0.25f;
            _unstuckAnchorPos = pos;
            _unstuckAnchorInit = true;
            PowerCutWeakened = powerCut;
            MaxHp = Mathf.Round(24000f * Mathf.Clamp(hpScale, 0.20f, 4.0f));
            Hp = MaxHp;
            ShieldMaxHp = Mathf.Round(12000f * Mathf.Clamp(hpScale, 0.20f, 4.0f));
            ShieldHp = powerCut ? Mathf.Round(ShieldMaxHp * 0.60f) : ShieldMaxHp;

            NemesisRenderHelper.ResolveFxLayerAndSorting(out _worldLayer, out _sortLayerId, out _baseOrder);

            _rootGo = new GameObject("NemesisBoss_IronMech");
            _rootGo.hideFlags = HideFlags.HideAndDontSave;
            _rootGo.layer = _worldLayer;
            _rootGo.transform.position = new Vector3(Pos.x, Pos.y, 0f);

            var sGo = new GameObject("MechShadow");
            sGo.hideFlags = HideFlags.HideAndDontSave;
            sGo.layer = _worldLayer;
            sGo.transform.SetParent(_rootGo.transform, false);
            sGo.transform.localScale = new Vector3(2.85f, 1.75f, 1f);
            _shadowSr = sGo.AddComponent<SpriteRenderer>();
            _shadowSr.sprite = NemesisAssets.SoftShadowSprite ?? NemesisAssets.WhiteGlowDiscSprite;
            _shadowSr.color = new Color(0f, 0f, 0f, 0.52f);
            _shadowSr.sortingLayerID = _sortLayerId;
            _shadowSr.sortingOrder = _baseOrder - 2;

            _rig3D = NemesisIronMechRig3D.TryCreate(_rootGo.transform);
            if (_rig3D != null)
            {
                _rig3D.SyncSorting(_worldLayer, _sortLayerId, _baseOrder + 12);
                _rig3D.Render(LegDir, TorsoDir, 0f, 0f, 0f, false, Time.time, true);
            }

            if (ShieldHp > 0.1f)
            {
                _shieldRingLr = NemesisBossEntities.CreateCircleLine(
                    "MechShieldRing", Pos + new Vector2(0f, 1.45f), 1.95f,
                    new Color(0.28f, 0.88f, 1.0f, 0.52f), _sortLayerId, _worldLayer, _baseOrder + 16, 28, 0.11f);
            }

            CreateHpAndShieldBars();
            UpdateHpAndShieldBars();

            try
            {
                var exp = NemesisAssets.GetCachedExplosionPrefab();
                if (exp != null)
                {
                    FactoryMechEffects.Explosion(exp, Pos, null, 0.90f, ZedZone.Net.NetZLayers.LocalZLevel(), true, false, 0f, 0.22f, false);
                }
            }
            catch { }
            NemesisMechVfx.SpawnLandingDustRing(Pos, _worldLayer, _sortLayerId, _baseOrder + 6);
            NemesisBossAudio.PlayAtGlobal(NemesisBossAudio.ClipMechLand, Pos, 0.86f);
        }

        private void CreateHpAndShieldBars()
        {
            if (NemesisAssets.WhiteSolidSprite == null || NemesisAssets.WhiteLeftBarSprite == null) return;
            NemesisBossEntities.CreateOverheadBarPair(
                _rootGo.transform, "MechHp", 3.95f, 2.64f, 0.20f, 0.13f,
                new Color(0.96f, 0.45f, 0.18f, 0.98f),
                _worldLayer, _sortLayerId, _baseOrder + 42,
                out _hpBgSr, out _hpFillSr, 2.56f, -1.28f);
            NemesisBossEntities.CreateOverheadBarPair(
                _rootGo.transform, "MechShield", 4.20f, 2.64f, 0.14f, 0.09f,
                new Color(0.26f, 0.88f, 1.0f, 0.98f),
                _worldLayer, _sortLayerId, _baseOrder + 44,
                out _shieldBgSr, out _shieldFillSr, 2.56f, -1.28f);
        }

        private void UpdateHpAndShieldBars()
        {
            if (_hpBgSr != null && _hpFillSr != null)
            {
                _hpBgSr.sortingLayerID = _sortLayerId;
                _hpBgSr.sortingOrder = _baseOrder + 42;
                _hpFillSr.sortingLayerID = _sortLayerId;
                _hpFillSr.sortingOrder = _baseOrder + 43;
                float r = Mathf.Clamp01(Hp / Mathf.Max(1f, MaxHp));
                _hpFillSr.transform.localScale = new Vector3(2.56f * r, 0.13f, 1f);
                _hpFillSr.color = r > 0.45f
                    ? new Color(0.96f, 0.48f, 0.18f, 0.98f)
                    : new Color(0.96f, 0.22f, 0.18f, 0.98f);
            }
            if (_shieldBgSr != null && _shieldFillSr != null)
            {
                bool hasShield = ShieldHp > 0.01f && ShieldMaxHp > 0.1f;
                _shieldBgSr.enabled = hasShield;
                _shieldFillSr.enabled = hasShield;
                if (hasShield)
                {
                    _shieldBgSr.sortingLayerID = _sortLayerId;
                    _shieldBgSr.sortingOrder = _baseOrder + 44;
                    _shieldFillSr.sortingLayerID = _sortLayerId;
                    _shieldFillSr.sortingOrder = _baseOrder + 45;
                    float sr = Mathf.Clamp01(ShieldHp / Mathf.Max(1f, ShieldMaxHp));
                    _shieldFillSr.transform.localScale = new Vector3(2.56f * sr, 0.09f, 1f);
                }
            }
        }

        internal void Tick(float dt, IronCitadelSite hqSite, Vector2 playerPos, HumanCharacterController player, float dmgScale)
        {
            if (!Alive || _rootGo == null) return;
            NemesisRenderHelper.ResolveFxLayerAndSorting(out _worldLayer, out _sortLayerId, out _baseOrder);

            Vector2 toPlayer = playerPos - Pos;
            float dist = toPlayer.magnitude;
            Vector2 aimDir = dist > 0.01f ? (toPlayer / dist) : Vector2.down;
            TorsoDir = Vector2.Lerp(TorsoDir, aimDir, Mathf.Clamp01(dt * 5.0f)).normalized;

            bool moving = false;
            bool attemptedMove = false;
            Vector2 tangent = new Vector2(-aimDir.y, aimDir.x);
            float distToFlank = Vector2.Distance(Pos, _flankSpot);

            if (dist < 11.0f)
            {
                // Player rushed in close -> kite away diagonally while upper torso keeps firing Vulcan
                attemptedMove = true;
                Vector2 retreatDir = (-aimDir * 0.72f + tangent * (_strafeDir * 0.69f)).normalized;
                moving = TryStepMechMove(retreatDir, 3.35f * dt);
                if (moving) LegDir = Vector2.Lerp(LegDir, retreatDir, Mathf.Clamp01(dt * 5.2f)).normalized;
                _flankTimer = Mathf.Min(_flankTimer, 0.6f);
            }
            else
            {
                _flankTimer -= dt;
                if (_flankTimer <= 0f || distToFlank <= 2.3f || dist > 36f)
                {
                    _flankTimer = UnityEngine.Random.Range(5.5f, 8.0f);
                    if (UnityEngine.Random.value < 0.35f) _strafeDir = -_strafeDir;
                    _flankSpot = PickGuerrillaFlankSpot(hqSite, playerPos);
                    distToFlank = Vector2.Distance(Pos, _flankSpot);
                }

                if (distToFlank > 1.4f)
                {
                    attemptedMove = true;
                    Vector2 moveDir = (_flankSpot - Pos) / distToFlank;
                    float spd = dist > 34f ? 4.10f : 3.55f;
                    moving = TryStepMechMove(moveDir, spd * dt);
                    if (moving) LegDir = Vector2.Lerp(LegDir, moveDir, Mathf.Clamp01(dt * 4.5f)).normalized;
                }
            }

            // Anti-stuck booster hop ONLY if actively obstructed / without LOS for >= 3.8s
            if (_unstuckCooldown > 0f) _unstuckCooldown = Mathf.Max(0f, _unstuckCooldown - dt);
            if (!_unstuckAnchorInit || Vector2.Distance(Pos, _unstuckAnchorPos) >= 0.75f)
            {
                _unstuckAnchorPos = Pos;
                _unstuckStallTimer = 0f;
                _unstuckAnchorInit = true;
            }
            else if (_unstuckCooldown <= 0f)
            {
                bool noLos = !NemesisCombatEffects.HasLineOfSight(Pos, playerPos);
                bool firingInRange = !noLos && dist >= 10.5f && dist <= 32.0f &&
                    (_vulcanShotsLeft > 0 || (Time.time - _lastFireTime) < 2.5f);
                if (firingInRange || moving || (!attemptedMove && !noLos))
                {
                    _unstuckStallTimer = Mathf.Max(0f, _unstuckStallTimer - dt * 1.5f);
                }
                else
                {
                    bool trapped = noLos || NemesisBossEntities.CountOpenWalkDirs(Pos, 1.45f, checkWreck: true) <= 3;
                    if (trapped)
                    {
                        _unstuckStallTimer += dt;
                        if (_unstuckStallTimer >= 3.8f)
                        {
                            _unstuckStallTimer = 0f;
                            _unstuckCooldown = 8.0f;
                            if (NemesisIronCitadel.TryFindOpenBossRelocatePoint(
                                hqSite, playerPos, Pos, 15.0f, 24.0f, 2.6f, true, out Vector2 jumpPos))
                            {
                                NemesisCombatEffects.SpawnVoltArc(Pos, Pos + new Vector2(0f, 2.2f), 0.42f, _worldLayer, _sortLayerId);
                                NemesisCombatEffects.SpawnVoltArc(jumpPos + new Vector2(0f, 2.2f), jumpPos, 0.42f, _worldLayer, _sortLayerId);
                                Pos = jumpPos;
                                _flankSpot = PickGuerrillaFlankSpot(hqSite, playerPos);
                                _unstuckAnchorPos = Pos;
                                NemesisMechVfx.SpawnLandingDustRing(Pos, _worldLayer, _sortLayerId, _baseOrder + 6);
                                NemesisBossAudio.PlayAtGlobal(NemesisBossAudio.ClipMechLand, Pos, 0.72f);
                            }
                        }
                    }
                    else
                    {
                        _unstuckStallTimer = Mathf.Max(0f, _unstuckStallTimer - dt * 1.5f);
                    }
                }
            }

            if (moving) _walkPhase = (_walkPhase + dt * 1.15f) % 1f;
            else _walkPhase = 0f;

            _rootGo.transform.position = new Vector3(Pos.x, Pos.y, 0f);
            _recoilOffset = Mathf.MoveTowards(_recoilOffset, 0f, dt * 0.9f);

            // Weapon A: Right-Arm Vulcan Gatling Burst (long guerrilla range 33m, telegraphed windup)
            bool canSee = player != null && !player.deadFlag && dist <= 33f && NemesisCombatEffects.HasLineOfSight(Pos, playerPos);
            if (_vulcanShotsLeft > 0)
            {
                _barrelSpinDeg = (_barrelSpinDeg + dt * 1120f) % 360f;
                if (_vulcanWindupTimer > 0f)
                {
                    _vulcanWindupTimer -= dt;
                }
                else
                {
                    _vulcanStepTimer -= dt;
                    if (_vulcanStepTimer <= 0f)
                    {
                        _vulcanShotsLeft--;
                        _vulcanStepTimer = 0.115f;
                        _recoilOffset = 0.14f;
                        FireVulcanShot(playerPos, player, dmgScale);
                    }
                }
            }
            else if (canSee)
            {
                _vulcanBurstCooldown -= dt;
                if (_vulcanBurstCooldown <= 0f)
                {
                    _vulcanShotsLeft = 7;
                    _vulcanWindupTimer = 0.65f;
                    _vulcanStepTimer = 0f;
                    _vulcanBurstCooldown = UnityEngine.Random.Range(4.80f, 5.80f);
                    _lastFireTime = Time.time;
                    NemesisBossAudio.PlayAtGlobal(NemesisAudioSynth.ClipLaserLock, Pos, 0.55f);
                }
            }

            // Weapon B: Left-Shoulder 3-Pod Seeking Swarm Missiles (ZedTitanMech style, 7.5~34m, staggered flight)
            if (_swarmSalvoLeft > 0)
            {
                _swarmStepTimer -= dt;
                if (_swarmStepTimer <= 0f)
                {
                    _swarmSalvoLeft--;
                    _swarmStepTimer = 0.22f;
                    _lastFireTime = Time.time;
                    Vector2 swAimDir = TorsoDir.sqrMagnitude > 1e-4f ? TorsoDir.normalized : Vector2.down;
                    Vector2 right2D = new Vector2(swAimDir.y, -swAimDir.x);
                    Vector2 shoulderPos = Pos + new Vector2(0f, 2.35f) - right2D * 0.85f;
                    float[] fanDeg = { -38f, 0f, 38f };
                    float deg = fanDeg[_swarmLaunchedInSalvo % fanDeg.Length];
                    _swarmLaunchedInSalvo++;
                    float r = deg * Mathf.Deg2Rad;
                    Vector2 initDir = new Vector2(swAimDir.x * Mathf.Cos(r) - swAimDir.y * Mathf.Sin(r), swAimDir.x * Mathf.Sin(r) + swAimDir.y * Mathf.Cos(r));
                    int svz = player != null ? player.standVz : 0;
                    NemesisMechVfx.SpawnSwarmMissile(
                        shoulderPos, initDir, playerPos, svz, ZedZone.Net.NetZLayers.LocalZLevel(),
                        dmgScale * 0.85f, _worldLayer, _sortLayerId, _baseOrder + 14);
                    NemesisBossAudio.PlayAtGlobal(NemesisBossAudio.ClipSwarmLaunch ?? NemesisAudioSynth.ClipEmpBlast, shoulderPos, 0.58f);
                }
            }
            else
            {
                _missileCooldown -= dt;
                if (_missileCooldown <= 0f && player != null && !player.deadFlag && dist >= 7.5f && dist <= 34f)
                {
                    _missileCooldown = 13.0f;
                    _swarmSalvoLeft = 3;
                    _swarmStepTimer = 0f;
                    _swarmLaunchedInSalvo = 0;
                }
            }

            if (_shieldRingLr != null)
            {
                if (ShieldHp > 0.1f)
                {
                    float pulse = 0.42f + 0.30f * Mathf.Sin(Time.time * 6.5f);
                    NemesisBossEntities.UpdateCircleLine(
                        _shieldRingLr, Pos + new Vector2(0f, 1.45f), 1.95f,
                        new Color(0.32f, 0.90f, 1.0f, pulse));
                }
                else
                {
                    if (_shieldRingLr.gameObject != null) UnityEngine.Object.Destroy(_shieldRingLr.gameObject);
                    _shieldRingLr = null;
                }
            }

            bool flash = Time.time < _hitFlashUntil;
            _rig3D?.SyncSorting(_worldLayer, _sortLayerId, _baseOrder + 12);
            _rig3D?.Render(LegDir, TorsoDir, _walkPhase, _barrelSpinDeg, _recoilOffset, flash, Time.time, false);
            UpdateHpAndShieldBars();
        }

        private bool TryStepMechMove(Vector2 moveDir, float step)
        {
            Vector2 nextPos = Pos + moveDir * step;
            if (!NemesisCombatEffects.TraceSightWallHit(Pos, nextPos, out _) &&
                !NemesisVoxelFortressBuilder.IsPointUnderBuildingRoof(nextPos, 0))
            {
                Pos = nextPos;
                return true;
            }
            Vector2 tryX = Pos + new Vector2(moveDir.x * step, 0f);
            Vector2 tryY = Pos + new Vector2(0f, moveDir.y * step);
            if (!NemesisCombatEffects.TraceSightWallHit(Pos, tryX, out _) && !NemesisVoxelFortressBuilder.IsPointUnderBuildingRoof(tryX, 0))
            {
                Pos = tryX;
                return true;
            }
            if (!NemesisCombatEffects.TraceSightWallHit(Pos, tryY, out _) && !NemesisVoxelFortressBuilder.IsPointUnderBuildingRoof(tryY, 0))
            {
                Pos = tryY;
                return true;
            }
            Vector2 tan = new Vector2(-moveDir.y, moveDir.x) * (_strafeDir * step * 0.85f);
            Vector2 tryT = Pos + tan;
            if (!NemesisCombatEffects.TraceSightWallHit(Pos, tryT, out _) && !NemesisVoxelFortressBuilder.IsPointUnderBuildingRoof(tryT, 0))
            {
                Pos = tryT;
                return true;
            }
            return false;
        }

        private Vector2 PickGuerrillaFlankSpot(IronCitadelSite hqSite, Vector2 playerPos)
        {
            Vector2 outFromP = Pos - playerPos;
            Vector2 baseDir = outFromP.sqrMagnitude > 1e-4f ? outFromP.normalized : Vector2.right;
            float baseDeg = Mathf.Atan2(baseDir.y, baseDir.x) * Mathf.Rad2Deg;

            float[] radii = { 19.5f, 16.5f, 23.0f };
            for (int r = 0; r < radii.Length; r++)
            {
                for (int t = 0; t < 8; t++)
                {
                    float offsetDeg = _strafeDir * UnityEngine.Random.Range(55f, 115f) + (t - 3) * 18f;
                    float rad = (baseDeg + offsetDeg) * Mathf.Deg2Rad;
                    Vector2 cand = playerPos + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * radii[r];
                    if (hqSite != null && !NemesisIronCitadel.IsWideOpenBossArea(hqSite, cand, 2.5f, 6)) continue;
                    if (!NemesisCombatEffects.HasLineOfSight(cand, playerPos)) continue;

                    bool crowd = false;
                    for (int m = 0; m < NemesisBossEntities.ActiveMechs.Count; m++)
                    {
                        var om = NemesisBossEntities.ActiveMechs[m];
                        if (om == this || !om.Alive) continue;
                        if (Vector2.Distance(om.Pos, cand) < 9.5f) { crowd = true; break; }
                    }
                    if (!crowd) return cand;
                }
            }

            if (NemesisIronCitadel.TryFindOpenBossRelocatePoint(hqSite, playerPos, Pos, 15.0f, 23.5f, 2.6f, true, out Vector2 fallback))
            {
                return fallback;
            }
            return playerPos + baseDir * 18.5f;
        }

        private void FireVulcanShot(Vector2 playerPos, HumanCharacterController player, float dmgScale)
        {
            _lastFireTime = Time.time;
            Vector2 dir = TorsoDir.sqrMagnitude > 1e-4f ? TorsoDir.normalized : Vector2.down;
            float spreadRad = UnityEngine.Random.Range(-9.0f, 9.0f) * Mathf.Deg2Rad;
            float cs = Mathf.Cos(spreadRad);
            float sn = Mathf.Sin(spreadRad);
            Vector2 sd = new Vector2(dir.x * cs - dir.y * sn, dir.x * sn + dir.y * cs);
            Vector2 right2D = new Vector2(dir.y, -dir.x);
            Vector2 muzzle = Pos + new Vector2(0f, 1.85f) + sd * 1.75f + right2D * 0.92f;
            Vector2 endPt = muzzle + sd * 34f;

            if (NemesisCombatEffects.TraceSightWallHit(muzzle, endPt, out Vector2 hitW))
            {
                endPt = hitW;
            }
            else if (player != null && !player.deadFlag && Vector2.Distance(muzzle, playerPos) <= 34f)
            {
                Vector2 toP = playerPos - muzzle;
                float proj = Vector2.Dot(toP, sd);
                if (proj > 0f)
                {
                    Vector2 closest = muzzle + sd * proj;
                    float hitRad = (player.isDriving && player.drivingVehicle != null) ? 1.60f : 0.78f;
                    if (Vector2.Distance(closest, playerPos) <= hitRad)
                    {
                        endPt = closest;
                        NemesisCombatEffects.ApplyDamageToPlayerOrVehicle(
                            17.0f * dmgScale, 3.4f * dmgScale, closest, sd * 95f, null, 3);
                    }
                }
            }

            NemesisBossAudio.PlayVulcanFire(muzzle, 0.62f);
            NemesisMechVfx.EmitVulcanMuzzleAndImpact(muzzle, sd, endPt, _worldLayer, _sortLayerId, _baseOrder + 16);
        }

        internal void ResetBulletTrack(IntPtr ptr)
        {
            _hitBulletPtrs.Remove(ptr);
        }

        internal bool TryRayTestBullet(IntPtr ptr, Vector2 segA, Vector2 segB, Vector2 dir, out Vector2 hitPt, out float hitAlongT)
        {
            hitPt = Pos;
            hitAlongT = float.MaxValue;
            if (!Alive || _hitBulletPtrs.Contains(ptr)) return false;

            if (_rig3D != null && _rig3D.TryRayTestSilhouette(segA, segB, dir, out hitPt, out hitAlongT))
            {
                return true;
            }

            bool any = false;
            if (NemesisBossEntities.TestCircleHitAlongSeg(Pos, 1.65f, segA, segB, dir, ref hitAlongT, ref hitPt)) any = true;
            if (NemesisBossEntities.TestCircleHitAlongSeg(Pos + new Vector2(0f, 1.35f), 2.05f, segA, segB, dir, ref hitAlongT, ref hitPt)) any = true;
            if (NemesisBossEntities.TestCircleHitAlongSeg(Pos + new Vector2(0f, 2.45f), 1.85f, segA, segB, dir, ref hitAlongT, ref hitPt)) any = true;
            if (NemesisBossEntities.TestCircleHitAlongSeg(Pos + new Vector2(0f, 3.25f), 1.45f, segA, segB, dir, ref hitAlongT, ref hitPt)) any = true;
            return any;
        }

        internal void ApplyBulletHit(BasicCharacterController fireChar, float rawDmg, IntPtr ptr, Vector2 hitPt)
        {
            if (_hitBulletPtrs.Count > 512) _hitBulletPtrs.Clear();
            _hitBulletPtrs.Add(ptr);
            TakeDamage(rawDmg, hitPt, fireChar, isExplosion: false);
        }

        internal bool TakeDamage(float dmg, Vector2 hitPos, BasicCharacterController attacker, bool isExplosion)
        {
            if (!Alive || dmg <= 0.1f) return false;
            _hitFlashUntil = Time.time + 0.10f;
            bool hadShieldBefore = ShieldHp > 0.01f;

            if (!isExplosion)
            {
                dmg = Mathf.Min(dmg * 0.52f, MaxHp * 0.065f);
            }
            else
            {
                dmg = Mathf.Min(dmg * 1.00f, MaxHp * 0.14f);
            }

            float effPool = MaxHp + ShieldMaxHp;
            dmg = NemesisCombatEffects.ApplySoftBurstWindowCap(
                ref _burstWindowStart, ref _burstWindowDmg, dmg,
                effPool * (isExplosion ? 0.17f : 0.115f),
                effPool * (isExplosion ? 0.27f : 0.185f),
                1.0f);

            if (ShieldHp > 0f)
            {
                float ab = Mathf.Min(ShieldHp, dmg);
                ShieldHp -= ab;
                dmg -= ab * 0.72f;
                if (ShieldHp <= 0.01f)
                {
                    ShieldHp = 0f;
                    if (_shieldRingLr != null && _shieldRingLr.gameObject != null)
                    {
                        UnityEngine.Object.Destroy(_shieldRingLr.gameObject);
                    }
                    _shieldRingLr = null;
                    for (int k = 0; k < 6; k++)
                    {
                        float a = (k / 6f) * Mathf.PI * 2f;
                        Vector2 tip = Pos + new Vector2(0f, 1.45f) + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 2.5f;
                        NemesisCombatEffects.SpawnVoltArc(Pos + new Vector2(0f, 1.45f), tip, 0.35f, _worldLayer, _sortLayerId);
                    }
                    NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipEmpBlast, Pos, 0.85f);
                    NemesisManager.ShowAlertToast("【机甲破盾】钢铁重装机甲能量护盾已过载击碎！", true);
                }
            }
            if (dmg > 0.1f)
            {
                Hp -= dmg;
            }
            UpdateHpAndShieldBars();

            if (!isExplosion)
            {
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, hitPos, 0.52f);
                if (hadShieldBefore && ShieldHp > 0.01f)
                {
                    NemesisBossEntities.SpawnImpactSparks(
                        hitPos,
                        new Color(0.55f, 0.96f, 1.0f, 0.98f),
                        new Color(0.20f, 0.78f, 1.0f, 0.25f),
                        4, _worldLayer, _sortLayerId);
                }
                else
                {
                    NemesisBossEntities.SpawnImpactSparks(
                        hitPos,
                        new Color(1f, 0.88f, 0.35f, 0.96f),
                        new Color(1f, 0.36f, 0.12f, 0.18f),
                        4, _worldLayer, _sortLayerId);
                }
                var player = GameController.instance?.playerCharacter;
                if (player != null && (attacker == null || attacker.Pointer == player.Pointer))
                {
                    try { HitMarkerFX.Spawn(hitPos, Hp <= 0.01f ? HitMarkerKind.Kill : HitMarkerKind.Crit); } catch { }
                }
            }

            if (Hp <= 0.01f)
            {
                OverloadSelfDestructFromCrash(fromCrashShockwave: false);
            }
            return true;
        }

        internal void OverloadSelfDestructFromCrash(bool fromCrashShockwave)
        {
            if (!Alive) return;
            Alive = false;
            try
            {
                var exp = NemesisAssets.GetCachedExplosionPrefab();
                if (exp != null)
                {
                    FactoryMechEffects.Explosion(exp, Pos, null, 1.05f, ZedZone.Net.NetZLayers.LocalZLevel(), true, false, 0f, 0.25f, false);
                }
                for (int i = 0; i < 4; i++)
                {
                    NemesisCombatEffects.SpawnVoltArc(Pos, Pos + UnityEngine.Random.insideUnitCircle * 2.4f, 0.45f, _worldLayer, _sortLayerId);
                }
            }
            catch { }
            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipEmpBlast, Pos, 0.90f);
            if (fromCrashShockwave)
            {
                NemesisManager.ShowAlertToast("【坠机震爆】炮艇坠毁冲击波过载瘫痪并炸毁了残余钢铁机甲！", true);
            }
            Dispose();
        }

        internal void Dispose()
        {
            Alive = false;
            if (_shieldRingLr != null && _shieldRingLr.gameObject != null)
            {
                UnityEngine.Object.Destroy(_shieldRingLr.gameObject);
            }
            _shieldRingLr = null;
            _rig3D?.Dispose();
            if (_rootGo != null) UnityEngine.Object.Destroy(_rootGo);
        }
    }

    internal sealed class NemesisBossGunshipEntity
    {
        internal enum GunshipFlightMode
        {
            Phase1IntroFlyby = 0,
            Phase2CombatOrbit = 1,
            CrashingToGround = 2,
            Finished = 3,
        }

        private enum GunshipTacticState
        {
            KiteOrbit = 0,
            AfterburnerEvade = 1,
            FlankReposition = 2,
        }

        private sealed class PendingStrafeNode
        {
            public Vector2 Pos;
            public float Timer;
            public LineRenderer Ring;
            public bool Detonated;
        }

        private sealed class PendingAirRocket
        {
            public Vector2 StartAir;
            public Vector2 GroundTarget;
            public float Elapsed;
            public float Duration;
            public LineRenderer WarnRing;
            public LineRenderer MissileLr;
        }

        private sealed class PendingEmpPod
        {
            public Vector2 StartAir;
            public Vector2 DropPos;
            public float Elapsed;
            public float Duration;
            public LineRenderer WarnRing;
            public LineRenderer PodLr;
        }

        private readonly GameObject _rootGo;
        private readonly GameObject _airGo;
        private readonly GameObject _shadowGo;
        private readonly SpriteRenderer _shadowSr;
        private readonly LineRenderer _shadowTargetRing;
        private SpriteRenderer _hpBgSr;
        private SpriteRenderer _hpFillSr;
        private readonly NemesisGunshipRig3D _rig3D;
        private readonly HashSet<IntPtr> _hitBulletPtrs = new HashSet<IntPtr>();
        private readonly List<PendingStrafeNode> _strafes = new List<PendingStrafeNode>(16);
        private readonly List<PendingAirRocket> _rockets = new List<PendingAirRocket>(8);
        private readonly List<PendingEmpPod> _empPods = new List<PendingEmpPod>(4);

        internal GunshipFlightMode Mode { get; private set; }
        internal Vector2 GroundPos;
        internal float AltitudeY = 7.4f;
        internal float Hp;
        internal float MaxHp;
        internal bool Alive = true;
        internal bool Phase1DropTriggered { get; private set; }

        private Vector2 _heading = Vector2.right;
        private Vector2 _orbitCenter;
        private Vector2 _p1Start;
        private Vector2 _p1End;
        private float _p1Progress;
        private float _orbitAngle;
        private float _orbitDir = 1f;
        private float _rotorSpinDeg;
        private float _hitFlashUntil;
        private float _passbySfxCooldown;
        private float _strafeCooldown = 7.5f;
        private float _rocketCooldown = 9.5f;
        private float _autocannonCooldown = 6.2f;
        private float _empPodCooldown = 13.0f;
        private float _globalAttackGap = 1.8f;
        private float _reinforceCooldown = 28.0f;
        private float _mechDropCooldown = 2.0f;
        private GunshipTacticState _tacticState = GunshipTacticState.KiteOrbit;
        private float _tacticTimer = 7.5f;
        private Vector2 _repositionTarget;
        private float _acLockTimer;
        private int _acBurstLeft;
        private float _acBurstStep;
        private Vector2 _acAimPos;
        private LineRenderer _laserLockLr;
        private float _dmgWindowStart = -99f;
        private float _dmgWindowAccum;
        private Vector2 _crashStartGround;
        private Vector2 _crashTargetGround;
        private float _crashStartAlt;
        private float _crashTimer;
        private const float CrashDuration = 2.15f;
        private LineRenderer _crashWarnRing;
        private int _worldLayer;
        private int _sortLayerId;
        private int _airSortLayerId;
        private int _baseOrder;

        private static int ResolveAirSortLayerId(int fallbackId)
        {
            try
            {
                int roofId = SortingLayer.NameToID("Roof");
                if (roofId != 0) return roofId;
                int fxFgId = SortingLayer.NameToID("FX_FG");
                if (fxFgId != 0) return fxFgId;
            }
            catch { }
            return fallbackId;
        }

        internal void AccelerateNextMechDrop(float maxDelay)
        {
            if (_mechDropCooldown > maxDelay)
            {
                _mechDropCooldown = maxDelay;
            }
        }

        internal NemesisBossGunshipEntity(GunshipFlightMode mode, Vector2 centerFocus, float hpScale)
        {
            Mode = mode;
            _orbitCenter = centerFocus;
            MaxHp = Mathf.Round(72000f * Mathf.Clamp(hpScale, 0.20f, 4.0f));
            Hp = MaxHp;

            NemesisRenderHelper.ResolveFxLayerAndSorting(out _worldLayer, out _sortLayerId, out _baseOrder);
            _airSortLayerId = ResolveAirSortLayerId(_sortLayerId);

            _rootGo = new GameObject("NemesisBoss_GunshipRoot");
            _rootGo.hideFlags = HideFlags.HideAndDontSave;
            _rootGo.layer = _worldLayer;

            _shadowGo = new GameObject("GunshipShadow");
            _shadowGo.hideFlags = HideFlags.HideAndDontSave;
            _shadowGo.layer = _worldLayer;
            _shadowGo.transform.SetParent(_rootGo.transform, false);
            _shadowGo.transform.localScale = new Vector3(14.5f, 8.8f, 1f);
            _shadowSr = _shadowGo.AddComponent<SpriteRenderer>();
            _shadowSr.sprite = NemesisAssets.SoftShadowSprite ?? NemesisAssets.WhiteGlowDiscSprite;
            _shadowSr.color = new Color(0f, 0f, 0f, 0.44f);
            _shadowSr.sortingLayerID = _sortLayerId;
            _shadowSr.sortingOrder = _baseOrder - 4;

            _airGo = new GameObject("GunshipAirVisual");
            _airGo.hideFlags = HideFlags.HideAndDontSave;
            _airGo.layer = _worldLayer;
            _airGo.transform.SetParent(_rootGo.transform, false);

            _rig3D = NemesisGunshipRig3D.TryCreate(_airGo.transform);
            if (_rig3D != null)
            {
                _rig3D.SyncSorting(_worldLayer, _airSortLayerId, 12000);
                _rig3D.Render(_heading, 0f, 0f, 0f, false, Time.time, true);
            }

            if (mode == GunshipFlightMode.Phase2CombatOrbit)
            {
                _shadowTargetRing = NemesisBossEntities.CreateCircleLine("GunshipShadowTarget", centerFocus, 4.6f, new Color(1.0f, 0.25f, 0.18f, 0.72f), _sortLayerId, _worldLayer, _baseOrder - 3, 36, 0.13f);
                CreateAirHpBar();
            }

            if (mode == GunshipFlightMode.Phase1IntroFlyby)
            {
                _p1Start = centerFocus + new Vector2(-44f, -12f);
                _p1End = centerFocus + new Vector2(44f, 12f);
                GroundPos = _p1Start;
                AltitudeY = 5.6f;
                _heading = (_p1End - _p1Start).normalized;
            }
            else
            {
                GroundPos = centerFocus + new Vector2(-27.5f, 4.0f);
                AltitudeY = 5.4f;
                _orbitAngle = Mathf.PI;
            }

            SyncTransforms(0f);
        }

        private void CreateAirHpBar()
        {
            if (NemesisAssets.WhiteSolidSprite == null || NemesisAssets.WhiteLeftBarSprite == null) return;
            var bgGo = new GameObject("GunshipHpBg");
            bgGo.hideFlags = HideFlags.HideAndDontSave;
            bgGo.layer = _worldLayer;
            bgGo.transform.SetParent(_airGo.transform, false);
            bgGo.transform.localPosition = new Vector3(0f, 5.2f, 0f);
            bgGo.transform.localScale = new Vector3(6.2f, 0.28f, 1f);
            _hpBgSr = bgGo.AddComponent<SpriteRenderer>();
            _hpBgSr.sprite = NemesisAssets.WhiteSolidSprite;
            _hpBgSr.color = new Color(0.08f, 0.08f, 0.10f, 0.88f);
            _hpBgSr.sortingLayerID = _airSortLayerId;
            _hpBgSr.sortingOrder = 12005;

            var fGo = new GameObject("GunshipHpFill");
            fGo.hideFlags = HideFlags.HideAndDontSave;
            fGo.layer = _worldLayer;
            fGo.transform.SetParent(_airGo.transform, false);
            fGo.transform.localPosition = new Vector3(-3.00f, 5.2f, 0f);
            fGo.transform.localScale = new Vector3(6.0f, 0.18f, 1f);
            _hpFillSr = fGo.AddComponent<SpriteRenderer>();
            _hpFillSr.sprite = NemesisAssets.WhiteLeftBarSprite;
            _hpFillSr.color = new Color(0.96f, 0.28f, 0.22f, 0.98f);
            _hpFillSr.sortingLayerID = _airSortLayerId;
            _hpFillSr.sortingOrder = 12006;
        }

        internal void ScheduleStrafeLine(Vector2 playerPos, Vector2 playerVel)
        {
            Vector2 dir = playerVel.sqrMagnitude > 0.25f ? playerVel.normalized : new Vector2(0.82f, 0.35f).normalized;
            Vector2 start = playerPos - dir * 5.2f;
            for (int i = 0; i < 6; i++)
            {
                Vector2 pt = start + dir * (i * 2.35f) + UnityEngine.Random.insideUnitCircle * 0.45f;
                float delay = 1.05f + i * 0.13f;
                var ring = NemesisBossEntities.CreateCircleLine(
                    "AirStrafeRing", pt, 2.05f, new Color(1.0f, 0.20f, 0.16f, 0.88f), _sortLayerId, _worldLayer, _baseOrder + 2, 24, 0.075f);
                _strafes.Add(new PendingStrafeNode { Pos = pt, Timer = delay, Ring = ring });
            }
            NemesisBossAudio.PlayAtGlobal(NemesisAudioSynth.ClipLaserLock, playerPos, 0.68f);
        }

        private void ScheduleRocketSalvo(Vector2 playerPos, Vector2 playerVel)
        {
            Vector2 airPt = GroundPos + new Vector2(0f, AltitudeY);
            Vector2 fwd = _heading.sqrMagnitude > 1e-4f ? _heading.normalized : Vector2.right;
            Vector2 wing = new Vector2(-fwd.y, fwd.x);
            Vector2 aimCenter = playerPos + playerVel * 0.45f;
            for (int i = 0; i < 4; i++)
            {
                float side = (i % 2 == 0) ? -3.8f : 3.8f;
                Vector2 startAir = airPt + wing * side;
                Vector2 dropTarget = aimCenter + UnityEngine.Random.insideUnitCircle * 3.2f;
                float dur = 1.35f + i * 0.16f;
                var ring = NemesisBossEntities.CreateCircleLine(
                    "AirRocketRing", dropTarget, 2.25f, new Color(1.0f, 0.56f, 0.12f, 0.88f),
                    _sortLayerId, _worldLayer, _baseOrder + 3, 24, 0.085f);
                var mlr = NemesisCombatEffects.CreateWorldLine(
                    "AirRocketTrail",
                    new Color(1.0f, 0.78f, 0.26f, 0.96f),
                    new Color(1.0f, 0.34f, 0.08f, 0.32f),
                    0.13f, _sortLayerId, _worldLayer, _baseOrder + 20);
                mlr.SetPosition(0, new Vector3(startAir.x, startAir.y, 0f));
                mlr.SetPosition(1, new Vector3(startAir.x, startAir.y, 0f));
                _rockets.Add(new PendingAirRocket
                {
                    StartAir = startAir,
                    GroundTarget = dropTarget,
                    Elapsed = 0f,
                    Duration = dur,
                    WarnRing = ring,
                    MissileLr = mlr,
                });
            }
            NemesisBossAudio.PlayAtGlobal(NemesisBossAudio.ClipSwarmLaunch ?? NemesisAudioSynth.ClipEmpBlast, airPt, 0.72f);
        }

        private void ScheduleEmpPods(Vector2 playerPos, Vector2 playerVel)
        {
            Vector2 airPt = GroundPos + new Vector2(0f, AltitudeY);
            Vector2 lead = playerPos + playerVel * 0.55f;
            Vector2 perp = playerVel.sqrMagnitude > 0.25f
                ? new Vector2(-playerVel.y, playerVel.x).normalized
                : new Vector2(0.85f, -0.52f);
            for (int i = 0; i < 2; i++)
            {
                float offset = (i == 0 ? -3.4f : 3.4f);
                Vector2 dropTarget = lead + perp * offset;
                var ring = NemesisBossEntities.CreateCircleLine(
                    "AirEmpRing", dropTarget, 3.80f, new Color(0.24f, 0.86f, 1.0f, 0.86f),
                    _sortLayerId, _worldLayer, _baseOrder + 3, 28, 0.085f);
                var plr = NemesisCombatEffects.CreateWorldLine(
                    "AirEmpDropTrail",
                    new Color(0.35f, 0.94f, 1.0f, 0.95f),
                    new Color(0.75f, 0.98f, 1.0f, 0.30f),
                    0.11f, _sortLayerId, _worldLayer, _baseOrder + 20);
                plr.SetPosition(0, new Vector3(airPt.x, airPt.y, 0f));
                plr.SetPosition(1, new Vector3(airPt.x, airPt.y, 0f));
                _empPods.Add(new PendingEmpPod
                {
                    StartAir = airPt,
                    DropPos = dropTarget,
                    Elapsed = 0f,
                    Duration = 1.65f,
                    WarnRing = ring,
                    PodLr = plr,
                });
            }
            NemesisBossAudio.PlayAtGlobal(NemesisAudioSynth.ClipLaserLock, airPt, 0.65f);
        }

        internal void TriggerCrashNearPlayer(IronCitadelSite hqSite, Vector2 playerPos)
        {
            if (Mode == GunshipFlightMode.CrashingToGround || Mode == GunshipFlightMode.Finished) return;
            Mode = GunshipFlightMode.CrashingToGround;
            _acLockTimer = 0f;
            _acBurstLeft = 0;
            if (_laserLockLr != null) _laserLockLr.enabled = false;
            _crashStartGround = GroundPos;
            _crashStartAlt = AltitudeY;
            _crashTimer = CrashDuration;

            // Find guaranteed wide-open outdoor plaza spot around the player so 14.2m wreckage never blocks corners or exits
            Vector2 chosen = playerPos + new Vector2(9.2f, 1.2f);
            bool found = false;
            float bestScore = float.MinValue;
            Vector2 hqCenter = hqSite != null ? hqSite.GetWorldCenter() : playerPos;
            float[] radii = { 9.2f, 11.2f, 8.0f, 13.5f, 16.0f };
            for (int r = 0; r < radii.Length; r++)
            {
                for (int a = 0; a < 24; a++)
                {
                    float ang = (a * 15f) * Mathf.Deg2Rad;
                    Vector2 cand = playerPos + new Vector2(Mathf.Cos(ang) * radii[r], Mathf.Sin(ang) * radii[r]);
                    if (!NemesisIronCitadel.IsWideOpenBossArea(hqSite, cand, 4.4f, 6)) continue;

                    float dc = Vector2.Distance(cand, hqCenter);
                    float sc = -dc * 0.5f + (radii[r] >= 8.5f && radii[r] <= 12.5f ? 30f : 0f);
                    if (sc > bestScore)
                    {
                        bestScore = sc;
                        chosen = cand;
                        found = true;
                    }
                }
            }
            if (!found)
            {
                for (int r = 0; r < radii.Length && !found; r++)
                {
                    for (int a = 0; a < 16; a++)
                    {
                        float ang = (a * 22.5f) * Mathf.Deg2Rad;
                        Vector2 cand = playerPos + new Vector2(Mathf.Cos(ang) * radii[r], Mathf.Sin(ang) * radii[r]);
                        if (NemesisIronCitadel.IsSafeBossSpawnPoint(hqSite, cand))
                        {
                            chosen = cand;
                            found = true;
                            break;
                        }
                    }
                }
            }
            if (!found && hqSite != null) chosen = hqSite.GetWorldCenter();
            _crashTargetGround = chosen;
            _crashWarnRing = NemesisBossEntities.CreateCircleLine(
                "CrashWarnRing", _crashTargetGround, 5.2f, new Color(1.0f, 0.32f, 0.14f, 0.92f), _sortLayerId, _worldLayer, _baseOrder + 5, 36, 0.13f);
            NemesisBossAudio.PlayAtGlobal(NemesisBossAudio.ClipGunshipPassby, playerPos, 0.85f);
        }

        internal void Tick(
            float dt,
            IronCitadelSite hqSite,
            Vector2 playerPos,
            HumanCharacterController player,
            float dmgScale,
            int aliveMechs,
            int maxAliveMechs,
            Action<Vector2> onPhase1FlyoverCenterDrop,
            Action<Vector2> onPhase2DropMech,
            Action<Vector2> onPhase2DropInfantry,
            Action<Vector2> onGunshipCrashed)
        {
            if (!Alive || _rootGo == null) return;
            NemesisRenderHelper.ResolveFxLayerAndSorting(out _worldLayer, out _sortLayerId, out _baseOrder);
            _airSortLayerId = ResolveAirSortLayerId(_sortLayerId);
            _rotorSpinDeg = (_rotorSpinDeg + dt * 1650f) % 360f;

            TickStrafes(dt, dmgScale);
            TickRockets(dt, dmgScale);
            TickEmpPods(dt, dmgScale);
            if (Mode == GunshipFlightMode.Phase2CombatOrbit)
            {
                TickAutocannon(dt, playerPos, player, dmgScale);
            }

            if (Mode == GunshipFlightMode.Phase1IntroFlyby)
            {
                _p1Progress += dt / 4.6f;
                GroundPos = Vector2.Lerp(_p1Start, _p1End, Mathf.Clamp01(_p1Progress));
                AltitudeY = 5.2f + Mathf.Sin(_p1Progress * Mathf.PI) * 0.6f;

                _passbySfxCooldown -= dt;
                if (_passbySfxCooldown <= 0f)
                {
                    _passbySfxCooldown = 1.25f;
                    NemesisBossAudio.PlayAtGlobal(NemesisBossAudio.ClipGunshipPassby, GroundPos, 0.72f);
                }

                if (!Phase1DropTriggered && _p1Progress >= 0.44f)
                {
                    Phase1DropTriggered = true;
                    onPhase1FlyoverCenterDrop?.Invoke(playerPos);
                }

                if (_p1Progress >= 1.15f)
                {
                    Mode = GunshipFlightMode.Finished;
                    Dispose();
                    return;
                }
                SyncTransforms(8f);
                return;
            }

            if (Mode == GunshipFlightMode.Phase2CombatOrbit)
            {
                Vector2 hqCenter = hqSite != null ? hqSite.GetWorldCenter() : playerPos;
                Vector2 desiredAnchor = hqSite != null ? Vector2.Lerp(playerPos, hqCenter, 0.25f) : playerPos;
                float anchorFollow = Vector2.Distance(_orbitCenter, playerPos) > 28f ? 0.55f : 0.25f;
                _orbitCenter = Vector2.Lerp(_orbitCenter, desiredAnchor, Mathf.Clamp01(dt * anchorFollow));

                Vector2 prev = GroundPos;
                float rollDeg = 0f;
                float desiredAlt = 5.65f + Mathf.Sin(Time.time * 1.35f) * 0.40f;
                float pDist = Vector2.Distance(GroundPos, playerPos);

                if (pDist > 48f)
                {
                    GroundPos = Vector2.MoveTowards(GroundPos, playerPos + (GroundPos - playerPos).normalized * 29.0f, dt * 14.5f);
                    pDist = Vector2.Distance(GroundPos, playerPos);
                }

                // Strict Long-Range Kiting AI: never dive close to player; ignite afterburner whenever player approaches < 21.5m
                if (pDist < 21.5f && _tacticState != GunshipTacticState.AfterburnerEvade)
                {
                    _tacticState = GunshipTacticState.AfterburnerEvade;
                    _tacticTimer = 2.6f;
                    Vector2 away = (GroundPos - playerPos);
                    if (away.sqrMagnitude < 1e-4f) away = _heading.sqrMagnitude > 1e-4f ? _heading : Vector2.right;
                    away.Normalize();
                    float sideRad = (_orbitDir * UnityEngine.Random.Range(18f, 42f)) * Mathf.Deg2Rad;
                    Vector2 evadeDir = new Vector2(away.x * Mathf.Cos(sideRad) - away.y * Mathf.Sin(sideRad), away.x * Mathf.Sin(sideRad) + away.y * Mathf.Cos(sideRad));
                    Vector2 cand = playerPos + evadeDir * 32.0f;
                    if (hqSite != null && Vector2.Distance(cand, hqCenter) > 52f)
                    {
                        cand = hqCenter + (cand - hqCenter).normalized * 48f;
                    }
                    _repositionTarget = cand;
                }

                if (_tacticState == GunshipTacticState.KiteOrbit)
                {
                    _orbitAngle += _orbitDir * dt * 0.34f;
                    float orbitR = 27.8f + Mathf.Sin(_orbitAngle * 1.4f) * 2.2f;
                    Vector2 targetPt = _orbitCenter + new Vector2(Mathf.Cos(_orbitAngle) * orbitR, Mathf.Sin(_orbitAngle) * (orbitR * 0.82f));
                    Vector2 toTargetPt = targetPt - GroundPos;
                    GroundPos = Vector2.MoveTowards(GroundPos, targetPt, dt * Mathf.Clamp(toTargetPt.magnitude * 1.4f, 5.5f, 11.5f));
                    rollDeg = _orbitDir * Mathf.Sin(_orbitAngle * 1.5f) * 14f;

                    _tacticTimer -= dt;
                    if (_tacticTimer <= 0f)
                    {
                        _tacticState = GunshipTacticState.FlankReposition;
                        _tacticTimer = UnityEngine.Random.Range(4.0f, 5.5f);
                        if (UnityEngine.Random.value < 0.40f) _orbitDir = -_orbitDir;
                        Vector2 relP = (GroundPos - playerPos);
                        if (relP.sqrMagnitude < 1e-4f) relP = Vector2.right;
                        float curDeg = Mathf.Atan2(relP.y, relP.x) * Mathf.Rad2Deg;
                        float shiftDeg = _orbitDir * UnityEngine.Random.Range(75f, 130f);
                        float rad = (curDeg + shiftDeg) * Mathf.Deg2Rad;
                        float newR = UnityEngine.Random.Range(27.5f, 32.5f);
                        Vector2 cand = playerPos + new Vector2(Mathf.Cos(rad) * newR, Mathf.Sin(rad) * newR);
                        if (hqSite != null && Vector2.Distance(cand, hqCenter) > 52f)
                        {
                            cand = hqCenter + (cand - hqCenter).normalized * 48f;
                        }
                        _repositionTarget = cand;
                    }
                }
                else if (_tacticState == GunshipTacticState.AfterburnerEvade)
                {
                    GroundPos = Vector2.MoveTowards(GroundPos, _repositionTarget, dt * 14.5f);
                    desiredAlt = 6.20f;
                    rollDeg = -24f * _orbitDir;
                    _tacticTimer -= dt;
                    float nowDist = Vector2.Distance(GroundPos, playerPos);
                    if (_tacticTimer <= 0f || (nowDist >= 30.5f && Vector2.Distance(GroundPos, _repositionTarget) <= 3.5f))
                    {
                        _tacticState = GunshipTacticState.KiteOrbit;
                        _tacticTimer = UnityEngine.Random.Range(7.0f, 10.0f);
                        Vector2 rel = GroundPos - _orbitCenter;
                        _orbitAngle = Mathf.Atan2(rel.y / 0.82f, rel.x);
                    }
                }
                else // FlankReposition
                {
                    GroundPos = Vector2.MoveTowards(GroundPos, _repositionTarget, dt * 11.2f);
                    desiredAlt = 5.85f;
                    rollDeg = 16f * _orbitDir;
                    _tacticTimer -= dt;
                    if (_tacticTimer <= 0f || Vector2.Distance(GroundPos, _repositionTarget) <= 3.2f)
                    {
                        _tacticState = GunshipTacticState.KiteOrbit;
                        _tacticTimer = UnityEngine.Random.Range(7.5f, 10.5f);
                        Vector2 rel = GroundPos - _orbitCenter;
                        _orbitAngle = Mathf.Atan2(rel.y / 0.82f, rel.x);
                    }
                }

                // Hard minimum kite separation cushion from player
                Vector2 sepVec = GroundPos - playerPos;
                float sepDist = sepVec.magnitude;
                if (sepDist < 20.5f && sepDist > 0.05f)
                {
                    GroundPos = Vector2.MoveTowards(GroundPos, playerPos + (sepVec / sepDist) * 23.0f, dt * 8.0f);
                }

                AltitudeY = Mathf.Lerp(AltitudeY, desiredAlt, Mathf.Clamp01(dt * 2.5f));
                Vector2 vel = (GroundPos - prev) / Mathf.Max(0.01f, dt);
                if (vel.sqrMagnitude > 0.05f) _heading = Vector2.Lerp(_heading, vel.normalized, Mathf.Clamp01(dt * 4.5f)).normalized;

                _passbySfxCooldown -= dt;
                if (_passbySfxCooldown <= 0f)
                {
                    _passbySfxCooldown = 1.85f;
                    NemesisBossAudio.PlayAtGlobal(NemesisBossAudio.ClipGunshipPassby, GroundPos, 0.54f);
                }

                if (aliveMechs < maxAliveMechs)
                {
                    _mechDropCooldown -= dt;
                    if (_mechDropCooldown <= 0f)
                    {
                        Vector2 mechDrop = FindOpenDropSpot(hqSite, playerPos, 17f, 28f);
                        onPhase2DropMech?.Invoke(mechDrop);
                        _mechDropCooldown = (aliveMechs + 1 < maxAliveMechs) ? 30.0f : 26.0f;
                    }
                }

                // 4 Rotating Long-Range Gunship Attacks (staggered by _globalAttackGap so attacks never pile onto the player at once)
                _globalAttackGap = Mathf.Max(0f, _globalAttackGap - dt);
                _strafeCooldown -= dt;
                _rocketCooldown -= dt;
                _autocannonCooldown -= dt;
                _empPodCooldown -= dt;

                float atkDist = Vector2.Distance(GroundPos, playerPos);
                if (_globalAttackGap <= 0f && _acLockTimer <= 0f && _acBurstLeft <= 0 &&
                    atkDist >= 17.5f && atkDist <= 42.0f && player != null && !player.deadFlag)
                {
                    Vector2 pVel = Vector2.zero;
                    try { if (player.m_rigidbody != null) pVel = player.m_rigidbody.velocity; } catch { }

                    if (_rocketCooldown <= 0f)
                    {
                        _rocketCooldown = 12.5f;
                        _globalAttackGap = 2.8f;
                        ScheduleRocketSalvo(playerPos, pVel);
                    }
                    else if (_autocannonCooldown <= 0f)
                    {
                        _autocannonCooldown = 10.5f;
                        _globalAttackGap = 3.2f;
                        _acLockTimer = 1.25f;
                        _acAimPos = playerPos + pVel * 0.25f;
                        NemesisBossAudio.PlayAtGlobal(NemesisAudioSynth.ClipLaserLock, _acAimPos, 0.70f);
                    }
                    else if (_strafeCooldown <= 0f)
                    {
                        _strafeCooldown = 11.5f;
                        _globalAttackGap = 2.8f;
                        ScheduleStrafeLine(playerPos, pVel);
                    }
                    else if (_empPodCooldown <= 0f)
                    {
                        _empPodCooldown = 16.0f;
                        _globalAttackGap = 2.8f;
                        ScheduleEmpPods(playerPos, pVel);
                    }
                }

                _reinforceCooldown -= dt;
                if (_reinforceCooldown <= 0f)
                {
                    _reinforceCooldown = 28.0f;
                    Vector2 infDrop = FindOpenDropSpot(hqSite, playerPos, 17f, 28f);
                    onPhase2DropInfantry?.Invoke(infDrop);
                }

                SyncTransforms(rollDeg);
                return;
            }

            if (Mode == GunshipFlightMode.CrashingToGround)
            {
                _crashTimer -= dt;
                float u = 1f - Mathf.Clamp01(_crashTimer / CrashDuration);
                GroundPos = Vector2.Lerp(_crashStartGround, _crashTargetGround, u);
                AltitudeY = Mathf.Lerp(_crashStartAlt, 0.1f, u * u);
                _heading = new Vector2(Mathf.Cos(u * 14f), Mathf.Sin(u * 14f)).normalized;

                if (_crashWarnRing != null)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 18f);
                    NemesisBossEntities.UpdateCircleLine(_crashWarnRing, _crashTargetGround, Mathf.Lerp(4.2f, 2.2f, u), new Color(1f, 0.25f, 0.12f, 0.55f + 0.4f * pulse));
                }

                if (_crashTimer <= 0f)
                {
                    if (_crashWarnRing != null && _crashWarnRing.gameObject != null) UnityEngine.Object.Destroy(_crashWarnRing.gameObject);
                    Mode = GunshipFlightMode.Finished;
                    try
                    {
                        var exp = NemesisAssets.GetCachedExplosionPrefab();
                        if (exp != null)
                        {
                            FactoryMechEffects.Explosion(exp, _crashTargetGround, null, 1.35f, ZedZone.Net.NetZLayers.LocalZLevel(), true, false, 0f, 0.30f, false);
                        }
                        CameraControl.instance?.SetCameraShake(0.55f);
                    }
                    catch { }
                    NemesisBossAudio.PlayAtGlobal(NemesisBossAudio.ClipCrashImpact, _crashTargetGround, 0.95f);
                    Dispose();
                    onGunshipCrashed?.Invoke(_crashTargetGround);
                    return;
                }
                SyncTransforms(u * 48f);
            }
        }

        private void TickStrafes(float dt, float dmgScale)
        {
            var player = GameController.instance?.playerCharacter;
            for (int i = _strafes.Count - 1; i >= 0; i--)
            {
                var st = _strafes[i];
                st.Timer -= dt;
                if (st.Ring != null)
                {
                    float p = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(Time.time * 16f));
                    Color rc = new Color(1.0f, 0.18f, 0.12f, 0.55f + 0.45f * p);
                    st.Ring.startColor = rc;
                    st.Ring.endColor = rc;
                }
                if (st.Timer <= 0f && !st.Detonated)
                {
                    st.Detonated = true;
                    if (st.Ring != null && st.Ring.gameObject != null) UnityEngine.Object.Destroy(st.Ring.gameObject);

                    Vector2 airPt = GroundPos + new Vector2(0f, AltitudeY);
                    Vector2 skyOrigin = (Alive && (Mode == GunshipFlightMode.Phase1IntroFlyby || Mode == GunshipFlightMode.Phase2CombatOrbit) && Vector2.Distance(airPt, st.Pos) <= 38f)
                        ? airPt
                        : st.Pos + new Vector2(-1.4f, 12.5f);
                    NemesisCombatEffects.SpawnTracer(
                        skyOrigin, st.Pos,
                        new Color(1.0f, 0.92f, 0.45f, 0.98f),
                        new Color(1.0f, 0.35f, 0.12f, 0.90f),
                        0.15f, 0.22f, _worldLayer, _sortLayerId);
                    try
                    {
                        var exp = NemesisAssets.GetCachedExplosionPrefab();
                        if (exp != null)
                        {
                            FactoryMechEffects.Explosion(exp, st.Pos, null, 0.45f, ZedZone.Net.NetZLayers.LocalZLevel(), true, false, 0f, 0.10f, false);
                        }
                    }
                    catch { }
                    NemesisBossAudio.PlayAtGlobal(NemesisBossAudio.ClipStrafeBurst, st.Pos, 0.68f);

                    if (player != null && !player.deadFlag)
                    {
                        Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                            ? (Vector2)player.drivingVehicle.transform.position
                            : (Vector2)player.transform.position;
                        if (Vector2.Distance(st.Pos, pPos) <= 2.25f)
                        {
                            NemesisCombatEffects.ApplyDamageToPlayerOrVehicle(
                                95f * dmgScale, 9.5f * dmgScale, st.Pos, Vector2.zero, null, 3);
                        }
                    }
                    _strafes.RemoveAt(i);
                }
            }
        }

        private void TickRockets(float dt, float dmgScale)
        {
            var player = GameController.instance?.playerCharacter;
            for (int i = _rockets.Count - 1; i >= 0; i--)
            {
                var rk = _rockets[i];
                rk.Elapsed += dt;
                float u = Mathf.Clamp01(rk.Elapsed / Mathf.Max(0.05f, rk.Duration));

                if (rk.WarnRing != null)
                {
                    float flash = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(Time.time * 16f));
                    Color rc = new Color(1.0f, 0.56f, 0.12f, (0.45f + 0.45f * u) * flash);
                    rk.WarnRing.startColor = rc;
                    rk.WarnRing.endColor = rc;
                }
                if (rk.MissileLr != null)
                {
                    Vector2 head = Vector2.Lerp(rk.StartAir, rk.GroundTarget, u) + new Vector2(0f, Mathf.Sin(u * Mathf.PI) * 1.8f);
                    float tailU = Mathf.Max(0f, u - 0.14f);
                    Vector2 tail = Vector2.Lerp(rk.StartAir, rk.GroundTarget, tailU) + new Vector2(0f, Mathf.Sin(tailU * Mathf.PI) * 1.8f);
                    rk.MissileLr.SetPosition(0, new Vector3(tail.x, tail.y, 0f));
                    rk.MissileLr.SetPosition(1, new Vector3(head.x, head.y, 0f));
                }

                if (rk.Elapsed >= rk.Duration)
                {
                    if (rk.WarnRing != null && rk.WarnRing.gameObject != null) UnityEngine.Object.Destroy(rk.WarnRing.gameObject);
                    if (rk.MissileLr != null && rk.MissileLr.gameObject != null) UnityEngine.Object.Destroy(rk.MissileLr.gameObject);

                    try
                    {
                        var exp = NemesisAssets.GetCachedExplosionPrefab();
                        if (exp != null)
                        {
                            FactoryMechEffects.Explosion(exp, rk.GroundTarget, null, 0.68f, ZedZone.Net.NetZLayers.LocalZLevel(), true, false, 0f, 0.14f, false);
                        }
                    }
                    catch { }
                    NemesisBossAudio.PlayAtGlobal(NemesisBossAudio.ClipSwarmImpact ?? NemesisAudioSynth.ClipEmpBlast, rk.GroundTarget, 0.65f);

                    if (player != null && !player.deadFlag)
                    {
                        Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                            ? (Vector2)player.drivingVehicle.transform.position
                            : (Vector2)player.transform.position;
                        if (Vector2.Distance(rk.GroundTarget, pPos) <= 2.35f)
                        {
                            NemesisCombatEffects.ApplyDamageToPlayerOrVehicle(
                                115f * dmgScale, 11.0f * dmgScale, rk.GroundTarget, Vector2.zero, null, 3);
                            if (player.isDriving && player.drivingVehicle != null)
                            {
                                NemesisManager.ApplyThermiteBurn(player.drivingVehicle, 2.5f, 22f * dmgScale);
                            }
                        }
                    }
                    _rockets.RemoveAt(i);
                }
            }
        }

        private void TickAutocannon(float dt, Vector2 playerPos, HumanCharacterController player, float dmgScale)
        {
            Vector2 airPt = GroundPos + new Vector2(0f, AltitudeY);
            if (_acLockTimer > 0f)
            {
                _acLockTimer -= dt;
                if (_acLockTimer > 0.30f && player != null && !player.deadFlag)
                {
                    Vector2 pVel = Vector2.zero;
                    try { if (player.m_rigidbody != null) pVel = player.m_rigidbody.velocity; } catch { }
                    _acAimPos = Vector2.Lerp(_acAimPos, playerPos + pVel * 0.25f, Mathf.Clamp01(dt * 4.5f));
                }

                if (_laserLockLr == null)
                {
                    _laserLockLr = NemesisCombatEffects.CreateWorldLine(
                        "Gunship30mmLockLaser",
                        new Color(1.0f, 0.18f, 0.14f, 0.35f),
                        new Color(1.0f, 0.24f, 0.14f, 0.90f),
                        0.06f, _sortLayerId, _worldLayer, _baseOrder + 18);
                }
                _laserLockLr.enabled = true;
                bool hardLock = _acLockTimer <= 0.30f;
                float flash = hardLock ? (0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.time * 28f))) : 0.72f;
                _laserLockLr.startWidth = hardLock ? 0.09f : 0.05f;
                _laserLockLr.endWidth = hardLock ? 0.045f : 0.075f;
                _laserLockLr.startColor = new Color(1.0f, 0.22f, 0.14f, 0.30f * flash);
                _laserLockLr.endColor = new Color(1.0f, 0.18f, 0.12f, 0.94f * flash);
                _laserLockLr.SetPosition(0, new Vector3(airPt.x, airPt.y, 0f));
                _laserLockLr.SetPosition(1, new Vector3(_acAimPos.x, _acAimPos.y, 0f));

                if (_acLockTimer <= 0f)
                {
                    _acBurstLeft = 5;
                    _acBurstStep = 0f;
                }
                return;
            }

            if (_acBurstLeft > 0)
            {
                _acBurstStep -= dt;
                if (_acBurstStep <= 0f)
                {
                    _acBurstLeft--;
                    _acBurstStep = 0.15f;

                    Vector2 shotTarget = _acAimPos + UnityEngine.Random.insideUnitCircle * 1.35f;
                    Vector2 endPt = shotTarget;
                    bool hitWall = NemesisCombatEffects.TraceSightWallHit(airPt, shotTarget, out Vector2 wPt);
                    if (hitWall) endPt = wPt;

                    NemesisCombatEffects.SpawnTracer(
                        airPt, endPt,
                        new Color(1.0f, 0.88f, 0.38f, 0.96f),
                        new Color(1.0f, 0.34f, 0.12f, 0.88f),
                        0.13f, 0.20f, _worldLayer, _sortLayerId);
                    NemesisBossAudio.PlayAtGlobal(NemesisBossAudio.ClipStrafeBurst, endPt, 0.64f);

                    if (!hitWall && player != null && !player.deadFlag && Vector2.Distance(shotTarget, playerPos) <= 1.65f)
                    {
                        NemesisCombatEffects.ApplyDamageToPlayerOrVehicle(
                            68f * dmgScale, 6.5f * dmgScale, shotTarget, Vector2.zero, null, 3);
                    }

                    if (_acBurstLeft <= 0 && _laserLockLr != null)
                    {
                        _laserLockLr.enabled = false;
                    }
                }
            }
            else if (_laserLockLr != null && _laserLockLr.enabled)
            {
                _laserLockLr.enabled = false;
            }
        }

        private void TickEmpPods(float dt, float dmgScale)
        {
            var player = GameController.instance?.playerCharacter;
            for (int i = _empPods.Count - 1; i >= 0; i--)
            {
                var ep = _empPods[i];
                ep.Elapsed += dt;
                float u = Mathf.Clamp01(ep.Elapsed / Mathf.Max(0.05f, ep.Duration));

                if (ep.WarnRing != null)
                {
                    float flash = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(Time.time * 14f));
                    Color rc = new Color(0.24f, 0.86f, 1.0f, (0.45f + 0.45f * u) * flash);
                    ep.WarnRing.startColor = rc;
                    ep.WarnRing.endColor = rc;
                }
                if (ep.PodLr != null)
                {
                    Vector2 head = Vector2.Lerp(ep.StartAir, ep.DropPos, u);
                    float tailU = Mathf.Max(0f, u - 0.16f);
                    Vector2 tail = Vector2.Lerp(ep.StartAir, ep.DropPos, tailU);
                    ep.PodLr.SetPosition(0, new Vector3(tail.x, tail.y, 0f));
                    ep.PodLr.SetPosition(1, new Vector3(head.x, head.y, 0f));
                }

                if (ep.Elapsed >= ep.Duration)
                {
                    if (ep.WarnRing != null && ep.WarnRing.gameObject != null) UnityEngine.Object.Destroy(ep.WarnRing.gameObject);
                    if (ep.PodLr != null && ep.PodLr.gameObject != null) UnityEngine.Object.Destroy(ep.PodLr.gameObject);

                    NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipEmpBlast, ep.DropPos, 0.78f);
                    for (int k = 0; k < 6; k++)
                    {
                        float ang = (k * 60f) * Mathf.Deg2Rad;
                        Vector2 tip = ep.DropPos + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 3.1f;
                        NemesisCombatEffects.SpawnVoltArc(ep.DropPos, tip, 0.34f, _worldLayer, _sortLayerId);
                    }

                    if (player != null && !player.deadFlag)
                    {
                        Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                            ? (Vector2)player.drivingVehicle.transform.position
                            : (Vector2)player.transform.position;
                        if (Vector2.Distance(ep.DropPos, pPos) <= 3.85f)
                        {
                            if (player.isDriving && player.drivingVehicle != null)
                            {
                                NemesisManager.ApplyEmpSlow(player.drivingVehicle, 2.2f);
                                NemesisCombatEffects.ApplyDamageToPlayerOrVehicle(
                                    110f * dmgScale, 8.5f * dmgScale, ep.DropPos, Vector2.zero, null, 3);
                                NemesisManager.ShowAlertToast("【空投 EMP 压制】武装炮艇空投电磁舱命中，载具动力过载减速 2.2 秒！", true);
                            }
                            else
                            {
                                NemesisCombatEffects.ApplyDamageToPlayerOrVehicle(
                                    0f, 7.5f * dmgScale, ep.DropPos, Vector2.zero, null, 3);
                            }
                        }
                    }
                    _empPods.RemoveAt(i);
                }
            }
        }

        private static Vector2 FindOpenDropSpot(IronCitadelSite hqSite, Vector2 playerPos, float minR, float maxR)
        {
            for (int i = 0; i < 16; i++)
            {
                float r = UnityEngine.Random.Range(minR, maxR);
                float a = UnityEngine.Random.Range(0f, 6.283f);
                Vector2 c = playerPos + new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
                if (NemesisIronCitadel.IsWideOpenBossArea(hqSite, c, 2.4f, 6)) return c;
            }
            for (int i = 0; i < 12; i++)
            {
                float r = UnityEngine.Random.Range(minR, maxR);
                float a = UnityEngine.Random.Range(0f, 6.283f);
                Vector2 c = playerPos + new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
                if (NemesisIronCitadel.IsSafeBossSpawnPoint(hqSite, c)) return c;
            }
            return hqSite != null ? hqSite.GetWorldCenter() : playerPos + new Vector2(12f, 0f);
        }

        private void SyncTransforms(float rollDeg)
        {
            if (_rootGo == null) return;
            _rootGo.transform.position = new Vector3(GroundPos.x, GroundPos.y, 0f);
            if (_airGo != null)
            {
                _airGo.transform.localPosition = new Vector3(0f, AltitudeY, 0f);
            }
            if (_shadowSr != null)
            {
                _shadowSr.transform.localPosition = Vector3.zero;
                float a = Mathf.Lerp(0.55f, 0.30f, Mathf.Clamp01(AltitudeY / 8f));
                _shadowSr.color = new Color(0f, 0f, 0f, a);
            }
            if (_shadowTargetRing != null)
            {
                float pulse = 0.55f + 0.45f * Mathf.Sin(Time.time * 6f);
                NemesisBossEntities.UpdateCircleLine(_shadowTargetRing, GroundPos, 4.6f, new Color(1.0f, 0.25f, 0.16f, 0.45f + 0.35f * pulse));
            }
            if (_hpBgSr != null && _hpFillSr != null)
            {
                float r = Mathf.Clamp01(Hp / Mathf.Max(1f, MaxHp));
                _hpBgSr.sortingLayerID = _airSortLayerId;
                _hpBgSr.sortingOrder = 12005;
                _hpFillSr.sortingLayerID = _airSortLayerId;
                _hpFillSr.sortingOrder = 12006;
                _hpFillSr.transform.localScale = new Vector3(6.0f * r, 0.18f, 1f);
            }
            _rig3D?.SyncSorting(_worldLayer, _airSortLayerId, 12000);
            _rig3D?.Render(_heading, rollDeg, 6f, _rotorSpinDeg, Time.time < _hitFlashUntil, Time.time, false);
        }

        internal void ResetBulletTrack(IntPtr ptr)
        {
            _hitBulletPtrs.Remove(ptr);
        }

        internal bool TryRayTestBullet(IntPtr ptr, Vector2 segA, Vector2 segB, Vector2 dir, out Vector2 hitPt, out float hitAlongT)
        {
            hitPt = GroundPos;
            hitAlongT = float.MaxValue;
            if (!Alive || Mode != GunshipFlightMode.Phase2CombatOrbit || _hitBulletPtrs.Contains(ptr)) return false;

            // Multi-point generous hitbox covering huge 3D fuselage, wing engines, nose/tail & ground target shadow ring
            Vector2 airCenter = GroundPos + new Vector2(0f, AltitudeY);
            Vector2 fwd = _heading.sqrMagnitude > 1e-4f ? _heading.normalized : Vector2.right;
            Vector2 wing = new Vector2(-fwd.y, fwd.x);

            bool any = false;
            if (NemesisBossEntities.TestCircleHitAlongSeg(airCenter, 3.85f, segA, segB, dir, ref hitAlongT, ref hitPt)) any = true;
            if (NemesisBossEntities.TestCircleHitAlongSeg(airCenter - wing * 4.2f, 2.75f, segA, segB, dir, ref hitAlongT, ref hitPt)) any = true;
            if (NemesisBossEntities.TestCircleHitAlongSeg(airCenter + wing * 4.2f, 2.75f, segA, segB, dir, ref hitAlongT, ref hitPt)) any = true;
            if (NemesisBossEntities.TestCircleHitAlongSeg(airCenter + fwd * 3.4f, 2.50f, segA, segB, dir, ref hitAlongT, ref hitPt)) any = true;
            if (NemesisBossEntities.TestCircleHitAlongSeg(airCenter - fwd * 3.2f, 2.50f, segA, segB, dir, ref hitAlongT, ref hitPt)) any = true;
            if (NemesisBossEntities.TestCircleHitAlongSeg(GroundPos, 4.60f, segA, segB, dir, ref hitAlongT, ref hitPt)) any = true;
            return any;
        }

        internal void ApplyBulletHit(BasicCharacterController fireChar, float rawDmg, IntPtr ptr, Vector2 hitPt)
        {
            if (_hitBulletPtrs.Count > 512) _hitBulletPtrs.Clear();
            _hitBulletPtrs.Add(ptr);
            TakeDamage(rawDmg, hitPt, fireChar, isExplosion: false);
        }

        internal bool TakeDamage(float dmg, Vector2 hitPos, BasicCharacterController attacker, bool isExplosion)
        {
            if (!Alive || Mode != GunshipFlightMode.Phase2CombatOrbit || dmg <= 0.1f) return false;
            if (!isExplosion)
            {
                dmg = Mathf.Min(dmg * 0.38f, MaxHp * 0.040f);
            }
            else
            {
                dmg = Mathf.Min(dmg * 0.65f, MaxHp * 0.080f);
            }

            dmg = NemesisCombatEffects.ApplySoftBurstWindowCap(
                ref _dmgWindowStart, ref _dmgWindowAccum, dmg,
                MaxHp * (isExplosion ? 0.048f : 0.034f),
                MaxHp * (isExplosion ? 0.078f : 0.056f),
                1.0f);

            if (dmg > 0.01f)
            {
                Hp = Mathf.Max(0f, Hp - dmg);
            }
            _hitFlashUntil = Time.time + 0.09f;

            if (!isExplosion)
            {
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, hitPos, 0.50f);
                NemesisBossEntities.SpawnImpactSparks(
                    hitPos,
                    new Color(1f, 0.88f, 0.35f, 0.96f),
                    new Color(1f, 0.36f, 0.12f, 0.16f),
                    3, _worldLayer, _airSortLayerId);
                var player = GameController.instance?.playerCharacter;
                if (player != null && (attacker == null || attacker.Pointer == player.Pointer))
                {
                    try { HitMarkerFX.Spawn(hitPos, Hp <= 0.01f ? HitMarkerKind.Kill : HitMarkerKind.Crit); } catch { }
                }
            }
            return true;
        }

        internal void Dispose()
        {
            Alive = false;
            for (int i = 0; i < _strafes.Count; i++)
            {
                if (_strafes[i].Ring != null && _strafes[i].Ring.gameObject != null)
                    UnityEngine.Object.Destroy(_strafes[i].Ring.gameObject);
            }
            _strafes.Clear();
            for (int i = 0; i < _rockets.Count; i++)
            {
                if (_rockets[i].WarnRing != null && _rockets[i].WarnRing.gameObject != null)
                    UnityEngine.Object.Destroy(_rockets[i].WarnRing.gameObject);
                if (_rockets[i].MissileLr != null && _rockets[i].MissileLr.gameObject != null)
                    UnityEngine.Object.Destroy(_rockets[i].MissileLr.gameObject);
            }
            _rockets.Clear();
            for (int i = 0; i < _empPods.Count; i++)
            {
                if (_empPods[i].WarnRing != null && _empPods[i].WarnRing.gameObject != null)
                    UnityEngine.Object.Destroy(_empPods[i].WarnRing.gameObject);
                if (_empPods[i].PodLr != null && _empPods[i].PodLr.gameObject != null)
                    UnityEngine.Object.Destroy(_empPods[i].PodLr.gameObject);
            }
            _empPods.Clear();
            if (_laserLockLr != null && _laserLockLr.gameObject != null)
                UnityEngine.Object.Destroy(_laserLockLr.gameObject);
            _laserLockLr = null;
            if (_shadowTargetRing != null && _shadowTargetRing.gameObject != null)
                UnityEngine.Object.Destroy(_shadowTargetRing.gameObject);
            if (_crashWarnRing != null && _crashWarnRing.gameObject != null)
                UnityEngine.Object.Destroy(_crashWarnRing.gameObject);
            _rig3D?.Dispose();
            if (_rootGo != null) UnityEngine.Object.Destroy(_rootGo);
        }
    }

    internal sealed class NemesisGunshipWreckEntity
    {
        private readonly GameObject _rootGo;
        private readonly NemesisGunshipWreckRig3D _rig3D;
        private readonly Light2D _fireLight;
        private float _smokeTimer;
        private float _emberFlickerPhase;
        private int _worldLayer;
        private int _sortLayerId;
        private int _baseOrder;

        internal Vector2 Pos { get; }

        internal NemesisGunshipWreckEntity(Vector2 pos)
        {
            Pos = pos;
            NemesisRenderHelper.ResolveFxLayerAndSorting(out _worldLayer, out _sortLayerId, out _baseOrder);

            _rootGo = new GameObject("NemesisBoss_GunshipWreck");
            _rootGo.hideFlags = HideFlags.HideAndDontSave;
            _rootGo.layer = _worldLayer;
            _rootGo.transform.position = new Vector3(Pos.x, Pos.y, 0f);

            var (_, l2d) = NemesisCitadelRuntime.CreateSafeClonedPointLight2D(_rootGo.transform, "WreckFireGlow");
            _fireLight = l2d;
            if (_fireLight != null)
            {
                _fireLight.lightType = Light2D.LightType.Point;
                _fireLight.color = new Color(1.0f, 0.36f, 0.14f, 1f);
                _fireLight.intensity = 1.15f;
                _fireLight.pointLightOuterRadius = 11.5f;
                _fireLight.pointLightInnerRadius = 2.4f;
                _fireLight.gameObject.SetActive(true);
                NemesisCitadelRuntime.RebuildLight2DGeometry(_fireLight);
            }

            _rig3D = NemesisGunshipWreckRig3D.TryCreate(_rootGo.transform);
            if (_rig3D != null)
            {
                _rig3D.SyncSorting(_worldLayer, _sortLayerId, _baseOrder + 6);
                _rig3D.RenderStatic(0f, Time.time, true);
            }
        }

        internal void Tick(float dt)
        {
            if (_rootGo == null) return;
            _emberFlickerPhase += dt * 7.5f;
            if (_fireLight != null)
            {
                _fireLight.intensity = 0.95f + 0.30f * Mathf.Sin(_emberFlickerPhase);
            }
            _smokeTimer -= dt;
            if (_smokeTimer <= 0f)
            {
                _smokeTimer = 0.35f;
                Vector2 sp = Pos + new Vector2(UnityEngine.Random.Range(-2.6f, 2.6f), 1.1f);
                NemesisCombatEffects.SpawnTracer(
                    sp, sp + new Vector2(UnityEngine.Random.Range(-0.35f, 0.35f), 2.1f),
                    new Color(1.0f, 0.45f, 0.14f, 0.72f),
                    new Color(0.22f, 0.22f, 0.24f, 0.05f),
                    0.32f, 0.85f, _worldLayer, _sortLayerId);
            }
            _rig3D?.RenderStatic(0f, Time.time, false);
        }

        internal void Dispose()
        {
            _rig3D?.Dispose();
            if (_rootGo != null) UnityEngine.Object.Destroy(_rootGo);
        }
    }

    internal static class NemesisBossEntities
    {
        internal static readonly List<NemesisUgvEntity> ActiveUgvs = new List<NemesisUgvEntity>(6);
        internal static readonly List<NemesisIronMechEntity> ActiveMechs = new List<NemesisIronMechEntity>(4);
        internal static NemesisBossGunshipEntity ActiveGunship;
        internal static NemesisGunshipWreckEntity ActiveWreck;

        private static readonly HashSet<IntPtr> _stoppedBulletPtrs = new HashSet<IntPtr>(128);

        internal static void MarkBulletStopped(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero) return;
            if (_stoppedBulletPtrs.Count > 512) _stoppedBulletPtrs.Clear();
            _stoppedBulletPtrs.Add(ptr);
        }

        internal static bool IsBulletStopped(IntPtr ptr)
        {
            return ptr != IntPtr.Zero && _stoppedBulletPtrs.Contains(ptr);
        }

        internal static void OnBulletLifecycleReset(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero) return;
            _stoppedBulletPtrs.Remove(ptr);
            // Individual per-entity _hitBulletPtrs live as private readonly fields inside each instance; reset via helper on each
            for (int i = 0; i < ActiveUgvs.Count; i++) ActiveUgvs[i]?.ResetBulletTrack(ptr);
            for (int i = 0; i < ActiveMechs.Count; i++) ActiveMechs[i]?.ResetBulletTrack(ptr);
            ActiveGunship?.ResetBulletTrack(ptr);
        }

        internal static void CreateOverheadBarPair(
            Transform parent,
            string prefix,
            float yOff,
            float bgWidth,
            float bgHeight,
            float fillHeight,
            Color fillCol,
            int worldLayer,
            int sortLayerId,
            int bgOrder,
            out SpriteRenderer bg,
            out SpriteRenderer fill,
            float fillWidth = -1f,
            float fillX = float.NaN)
        {
            bg = null;
            fill = null;
            if (NemesisAssets.WhiteSolidSprite == null || NemesisAssets.WhiteLeftBarSprite == null || parent == null) return;

            float fw = fillWidth > 0f ? fillWidth : bgWidth * 0.96f;
            float fx = float.IsNaN(fillX) ? (-bgWidth * 0.48f) : fillX;

            var bgGo = new GameObject(prefix + "Bg");
            bgGo.hideFlags = HideFlags.HideAndDontSave;
            bgGo.layer = worldLayer;
            bgGo.transform.SetParent(parent, false);
            bgGo.transform.localPosition = new Vector3(0f, yOff, 0f);
            bgGo.transform.localScale = new Vector3(bgWidth, bgHeight, 1f);
            bg = bgGo.AddComponent<SpriteRenderer>();
            bg.sprite = NemesisAssets.WhiteSolidSprite;
            bg.color = new Color(0.08f, 0.08f, 0.10f, 0.90f);
            bg.sortingLayerID = sortLayerId;
            bg.sortingOrder = bgOrder;

            var fGo = new GameObject(prefix + "Fill");
            fGo.hideFlags = HideFlags.HideAndDontSave;
            fGo.layer = worldLayer;
            fGo.transform.SetParent(parent, false);
            fGo.transform.localPosition = new Vector3(fx, yOff, 0f);
            fGo.transform.localScale = new Vector3(fw, fillHeight, 1f);
            fill = fGo.AddComponent<SpriteRenderer>();
            fill.sprite = NemesisAssets.WhiteLeftBarSprite;
            fill.color = fillCol;
            fill.sortingLayerID = sortLayerId;
            fill.sortingOrder = bgOrder + 1;
        }

        internal static void SpawnImpactSparks(
            Vector2 hitPos,
            Color coreColor,
            Color glowColor,
            int count,
            int worldLayer,
            int sortLayerId)
        {
            for (int i = 0; i < count; i++)
            {
                float a = UnityEngine.Random.Range(0f, 6.283f);
                Vector2 spk = hitPos + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * UnityEngine.Random.Range(0.35f, 0.95f);
                NemesisCombatEffects.SpawnTracer(hitPos, spk, coreColor, glowColor, 0.055f, 0.12f, worldLayer, sortLayerId);
            }
        }

        internal static float ResolveBulletDamage(BasicBullet bullet, float fallbackWeaponDmg, float minDmg)
        {
            float dmg = Mathf.Max(bullet.realDamage, bullet.bulletDamage);
            if (dmg <= 0.1f && bullet.fireWeapon != null)
            {
                try { dmg = Mathf.Max(fallbackWeaponDmg, bullet.fireWeapon.damageFloat); } catch { dmg = fallbackWeaponDmg; }
            }
            return Mathf.Max(minDmg, dmg);
        }

        internal static bool ComputeSegmentFromEndpoints(
            Vector2 cur,
            Vector2 prev,
            Vector2 startPos,
            Vector2 dir,
            float speed,
            float minPrevStepSq,
            out Vector2 segA,
            out Vector2 segB)
        {
            segA = Vector2.zero;
            segB = Vector2.zero;
            if (dir.sqrMagnitude < 1e-4f) return false;

            float prevSq = (cur - prev).sqrMagnitude;
            if (prevSq > minPrevStepSq && prevSq < 2500f)
            {
                segA = prev;
            }
            else
            {
                float startSq = (cur - startPos).sqrMagnitude;
                segA = (startSq > 0.0004f && startSq < 625f) ? startPos : (cur - dir * 0.75f);
            }
            float forwardLen = Mathf.Max(2.20f, speed * Time.fixedDeltaTime + 1.25f);
            segB = cur + dir * forwardLen;
            return true;
        }

        internal static bool ComputeBulletSegment(BasicBullet bullet, out Vector2 dir, out Vector2 segA, out Vector2 segB)
        {
            dir = ((Vector2)bullet.transform.right).normalized;
            return ComputeSegmentFromEndpoints(
                bullet.transform.position,
                (Vector2)bullet.positionTemp,
                (Vector2)bullet.startPos,
                dir,
                bullet.bulletSpeed,
                0.0004f,
                out segA,
                out segB);
        }

        private static float ResolveEffectiveVanillaHitDist(
            RaycastHit2D vanillaResult,
            Vector2 segA,
            Vector2 dir,
            BasicCharacterController shooter)
        {
            var col = vanillaResult.collider;
            if (col == null || col.isTrigger) return float.MaxValue;

            if (shooter != null)
            {
                try
                {
                    var ch = col.GetComponentInParent<BasicCharacterController>();
                    if (ch != null && ch.Pointer == shooter.Pointer) return float.MaxValue;

                    var hum = shooter.TryCast<HumanCharacterController>();
                    if (hum != null && hum.isDriving && hum.drivingVehicle != null)
                    {
                        var veh = col.GetComponentInParent<BasicVehicle>();
                        if (veh != null && veh.Pointer == hum.drivingVehicle.Pointer) return float.MaxValue;
                    }
                }
                catch { }
            }

            float dot = Vector2.Dot(vanillaResult.point - segA, dir);
            return dot >= -0.05f ? dot : float.MaxValue;
        }

        private static bool TryPickFirstBossTargetHit(
            IntPtr ptr,
            Vector2 segA,
            Vector2 segB,
            Vector2 dir,
            float vanillaHitDist,
            out int winnerKind,
            out int winnerIdx,
            out Vector2 bestHitPt)
        {
            winnerKind = -1; // 0=UGV, 1=Mech, 2=Gunship
            winnerIdx = -1;
            bestHitPt = Vector2.zero;
            float bestAlongT = float.MaxValue;

            for (int i = ActiveUgvs.Count - 1; i >= 0; i--)
            {
                var u = ActiveUgvs[i];
                if (u != null && u.TryRayTestBullet(ptr, segA, segB, dir, out Vector2 candPt, out float candT))
                {
                    if (candT < bestAlongT)
                    {
                        bestAlongT = candT;
                        bestHitPt = candPt;
                        winnerKind = 0;
                        winnerIdx = i;
                    }
                }
            }
            for (int i = ActiveMechs.Count - 1; i >= 0; i--)
            {
                var m = ActiveMechs[i];
                if (m != null && m.Alive && m.TryRayTestBullet(ptr, segA, segB, dir, out Vector2 candPt, out float candT))
                {
                    if (candT < bestAlongT)
                    {
                        bestAlongT = candT;
                        bestHitPt = candPt;
                        winnerKind = 1;
                        winnerIdx = i;
                    }
                }
            }
            if (ActiveGunship != null && ActiveGunship.Alive &&
                ActiveGunship.TryRayTestBullet(ptr, segA, segB, dir, out Vector2 gPt, out float gT))
            {
                if (gT < bestAlongT)
                {
                    bestAlongT = gT;
                    bestHitPt = gPt;
                    winnerKind = 2;
                    winnerIdx = 0;
                }
            }

            return winnerKind >= 0 && bestAlongT <= vanillaHitDist + 0.25f;
        }

        private static void ApplyResolvedDamageToBossWinner(
            int winnerKind,
            int winnerIdx,
            BasicCharacterController shooter,
            float ugvDmg,
            float mechDmg,
            float gunshipDmg,
            IntPtr ptr,
            Vector2 bestHitPt,
            Vector2 segA)
        {
            if (winnerKind == 0 && winnerIdx >= 0 && winnerIdx < ActiveUgvs.Count)
            {
                ActiveUgvs[winnerIdx].ApplyBulletHit(shooter, ugvDmg, ptr, bestHitPt, segA);
            }
            else if (winnerKind == 1 && winnerIdx >= 0 && winnerIdx < ActiveMechs.Count)
            {
                ActiveMechs[winnerIdx].ApplyBulletHit(shooter, mechDmg, ptr, bestHitPt);
            }
            else if (winnerKind == 2 && ActiveGunship != null)
            {
                ActiveGunship.ApplyBulletHit(shooter, gunshipDmg, ptr, bestHitPt);
            }
        }

        internal static bool TestCircleHitAlongSeg(
            Vector2 center,
            float radius,
            Vector2 segA,
            Vector2 segB,
            Vector2 dir,
            ref float bestAlongT,
            ref Vector2 bestHitPt)
        {
            float sqrD = SqrDistPointToSeg(center, segA, segB, out Vector2 closest);
            if (sqrD > radius * radius) return false;
            float maxT = Mathf.Max(0.01f, Vector2.Dot(segB - segA, dir));
            float proj = Vector2.Dot(closest - segA, dir);
            float back = Mathf.Sqrt(Mathf.Max(0f, radius * radius - sqrD));
            float t = Mathf.Clamp(proj - back, 0f, maxT);
            if (t < bestAlongT)
            {
                bestAlongT = t;
                bestHitPt = segA + dir * t;
                return true;
            }
            return false;
        }

        internal static bool IsIronOrderShooter(BasicCharacterController shooter)
        {
            if (shooter == null) return false;
            var p = GameController.instance?.playerCharacter;
            if (p != null && shooter.Pointer == p.Pointer) return false;
            try
            {
                if (shooter.characterData != null && shooter.characterData.camp == NemesisCatalog.CampIronOrder)
                    return true;
                if (NemesisHumanUnit.TryGet(shooter, out var hu) && hu != null && hu.Def != null &&
                    hu.Def.Faction == NemesisFaction.IronOrder)
                    return true;
            }
            catch { }
            return false;
        }

        internal static float SqrDistPointToSeg(Vector2 p, Vector2 a, Vector2 b, out Vector2 closest)
        {
            Vector2 ab = b - a;
            float l2 = ab.sqrMagnitude;
            if (l2 < 1e-6f)
            {
                closest = a;
                return (p - a).sqrMagnitude;
            }
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2);
            closest = a + ab * t;
            return (p - closest).sqrMagnitude;
        }

        internal static LineRenderer CreateCircleLine(
            string name, Vector2 center, float radius, Color col, int sortLayerId, int layer, int sortOrder, int segs = 28, float width = 0.08f)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.loop = true;
            lr.positionCount = segs;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.startColor = col;
            lr.endColor = col;
            var mat = NemesisAssets.GetOrCreateLineMaterial();
            if (mat != null) lr.sharedMaterial = mat;
            lr.sortingLayerID = sortLayerId;
            lr.sortingOrder = sortOrder;
            UpdateCircleLine(lr, center, radius, col);
            return lr;
        }

        internal static void UpdateCircleLine(LineRenderer lr, Vector2 center, float radius, Color col)
        {
            if (lr == null) return;
            int n = lr.positionCount;
            for (int i = 0; i < n; i++)
            {
                float ang = (i / (float)n) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(center.x + Mathf.Cos(ang) * radius, center.y + Mathf.Sin(ang) * radius, 0f));
            }
            lr.startColor = col;
            lr.endColor = col;
        }

        internal static bool TryInterceptBulletHit(BasicBullet bullet, ref RaycastHit2D vanillaResult)
        {
            if (bullet == null || bullet.netVisualOnly) return false;
            IntPtr ptr = bullet.Pointer;
            if (IsBulletStopped(ptr))
            {
                vanillaResult = default(RaycastHit2D);
                return true;
            }
            if (ActiveUgvs.Count == 0 && ActiveMechs.Count == 0 && ActiveGunship == null) return false;

            // Enemy Iron Order bullets pass straight through UGVs/Mechs/Gunship with ZERO friendly fire!
            if (IsIronOrderShooter(bullet.fireCharacter)) return false;

            if (!ComputeBulletSegment(bullet, out Vector2 dir, out Vector2 segA, out Vector2 segB)) return false;

            float vanillaHitDist = ResolveEffectiveVanillaHitDist(vanillaResult, segA, dir, bullet.fireCharacter);
            if (!TryPickFirstBossTargetHit(ptr, segA, segB, dir, vanillaHitDist, out int winnerKind, out int winnerIdx, out Vector2 bestHitPt))
            {
                return false;
            }

            float ugvDmg = ResolveBulletDamage(bullet, 24f, 22f);
            float mechDmg = ResolveBulletDamage(bullet, 26f, 22f);
            float gunshipDmg = ResolveBulletDamage(bullet, 28f, 24f);
            ApplyResolvedDamageToBossWinner(winnerKind, winnerIdx, bullet.fireCharacter, ugvDmg, mechDmg, gunshipDmg, ptr, bestHitPt, segA);

            NemesisTacticalProps.FinalizeBulletImpactVisuals(bullet, bestHitPt, false, default(RaycastHit2D));
            vanillaResult = default(RaycastHit2D);
            return true;
        }

        internal static bool TryInterceptArrowHit(BasicArrow arrow, ref RaycastHit2D vanillaResult)
        {
            if (arrow == null || arrow.netVisualOnly) return false;
            IntPtr ptr = arrow.Pointer;
            if (IsBulletStopped(ptr))
            {
                vanillaResult = default(RaycastHit2D);
                return true;
            }
            if (ActiveUgvs.Count == 0 && ActiveMechs.Count == 0 && ActiveGunship == null) return false;

            if (IsIronOrderShooter(arrow.fireCharacter)) return false;

            Vector2 dir = ((Vector2)arrow.transform.right).normalized;
            if (!ComputeSegmentFromEndpoints(
                arrow.transform.position,
                (Vector2)arrow.positionTemp,
                (Vector2)arrow.startPos,
                dir,
                arrow.arrowSpeed,
                0.0004f,
                out Vector2 segA,
                out Vector2 segB))
            {
                return false;
            }

            float vanillaHitDist = ResolveEffectiveVanillaHitDist(vanillaResult, segA, dir, arrow.fireCharacter);
            if (!TryPickFirstBossTargetHit(ptr, segA, segB, dir, vanillaHitDist, out int winnerKind, out int winnerIdx, out Vector2 bestHitPt))
            {
                return false;
            }

            float arrowDmg = Mathf.Max(22f, Mathf.Max(arrow.realDamage, arrow.damage));
            ApplyResolvedDamageToBossWinner(winnerKind, winnerIdx, arrow.fireCharacter, arrowDmg, arrowDmg, arrowDmg, ptr, bestHitPt, segA);

            try
            {
                Vector2 arrowStart = (Vector2)arrow.startPos;
                Vector2 tracerFrom = segA;
                if (arrowStart.sqrMagnitude > 1e-6f && (bestHitPt - arrowStart).sqrMagnitude < 2500f &&
                    (bestHitPt - segA).sqrMagnitude < 2.25f)
                {
                    Vector2 delta = bestHitPt - arrowStart;
                    float dlen = delta.magnitude;
                    tracerFrom = dlen > 10.0f ? (bestHitPt - (delta / dlen) * 10.0f) : arrowStart;
                }
                if ((bestHitPt - tracerFrom).sqrMagnitude < 0.25f)
                {
                    tracerFrom = bestHitPt - dir * 1.8f;
                }
                NemesisRenderHelper.ResolveFxLayerAndSorting(out int fxLayer, out int fxSortId, out _);
                NemesisCombatEffects.SpawnTracer(
                    tracerFrom,
                    bestHitPt,
                    new Color(0.92f, 0.96f, 1.0f, 0.88f),
                    new Color(0.68f, 0.82f, 0.95f, 0.12f),
                    0.048f,
                    0.12f,
                    fxLayer,
                    fxSortId);

                Vector3 stopPos = new Vector3(bestHitPt.x, bestHitPt.y, arrow.transform.position.z);
                arrow.transform.position = stopPos;
                arrow.positionTemp = stopPos;
                arrow.bulletTrailPositionTemp = stopPos;
                arrow.arrowSpeed = 0f;
                arrow.damage = 0f;
                arrow.penetrateTime = 0;
                arrow.m_consumedFlag = true;
                MarkBulletStopped(ptr);
                UnityEngine.Object.Destroy(arrow.gameObject);
            }
            catch { }

            vanillaResult = default(RaycastHit2D);
            return true;
        }

        internal static void ApplyExplosionDamage(Vector2 center, float radius, float dmg, BasicCharacterController attacker)
        {
            if (ActiveUgvs.Count == 0 && ActiveMechs.Count == 0 && ActiveGunship == null) return;
            if (IsIronOrderShooter(attacker)) return;
            float reach = Mathf.Max(2.2f, radius) + 0.9f;

            for (int i = ActiveUgvs.Count - 1; i >= 0; i--)
            {
                var u = ActiveUgvs[i];
                if (u == null || !u.Alive) continue;
                float d = Vector2.Distance(center, u.Pos);
                if (d <= reach)
                {
                    float f = 1f - 0.45f * (d / reach);
                    u.TakeDamage(Mathf.Max(30f, dmg * f * 1.35f), u.Pos, attacker, isExplosion: true);
                }
            }
            for (int i = ActiveMechs.Count - 1; i >= 0; i--)
            {
                var m = ActiveMechs[i];
                if (m == null || !m.Alive) continue;
                float d = Vector2.Distance(center, m.Pos);
                if (d <= reach + 0.8f)
                {
                    float f = 1f - 0.40f * (d / (reach + 0.8f));
                    m.TakeDamage(Mathf.Max(35f, dmg * f * 1.2f), m.Pos, attacker, isExplosion: true);
                }
            }
            if (ActiveGunship != null && ActiveGunship.Alive &&
                ActiveGunship.Mode == NemesisBossGunshipEntity.GunshipFlightMode.Phase2CombatOrbit)
            {
                float d = Mathf.Min(
                    Vector2.Distance(center, ActiveGunship.GroundPos),
                    Vector2.Distance(center, ActiveGunship.GroundPos + new Vector2(0f, ActiveGunship.AltitudeY)));
                if (d <= reach + 4.2f)
                {
                    float f = 1f - 0.35f * (d / (reach + 4.2f));
                    ActiveGunship.TakeDamage(Mathf.Max(40f, dmg * f * 1.25f), ActiveGunship.GroundPos, attacker, isExplosion: true);
                }
            }
        }

        internal static void TryHitByMelee(HumanCharacterController attacker)
        {
            if (attacker == null || attacker.deadFlag || (ActiveUgvs.Count == 0 && ActiveMechs.Count == 0)) return;
            if (IsIronOrderShooter(attacker)) return;

            Vector2 orig = attacker.transform.position;
            float meleeDmg = 55f;
            try
            {
                if (attacker.meleeWeapon != null && attacker.meleeWeapon.weaponAttr != null)
                    meleeDmg = Mathf.Max(55f, attacker.meleeWeapon.weaponAttr.damage);
            }
            catch { }

            for (int i = ActiveUgvs.Count - 1; i >= 0; i--)
            {
                var u = ActiveUgvs[i];
                if (u != null && u.Alive && Vector2.Distance(orig, u.Pos) <= 3.1f)
                    u.TakeDamage(meleeDmg, u.Pos, attacker, isExplosion: false);
            }
            for (int i = ActiveMechs.Count - 1; i >= 0; i--)
            {
                var m = ActiveMechs[i];
                if (m != null && m.Alive && Vector2.Distance(orig, m.Pos) <= 3.6f)
                    m.TakeDamage(meleeDmg, m.Pos, attacker, isExplosion: false);
            }
        }

        internal static int CountOpenWalkDirs(Vector2 center, float probeDist, bool checkWreck)
        {
            int open = 0;
            for (int r = 0; r < 8; r++)
            {
                float ang = r * (Mathf.PI * 0.25f);
                Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                Vector2 probe = center + dir * probeDist;
                if (NemesisVoxelFortressBuilder.IsPointUnderBuildingRoof(probe, 0)) continue;
                if (NemesisCitadelBuildings.IsPointInsideAnyClosedBuilding(probe)) continue;
                if (checkWreck && ActiveWreck != null && Vector2.Distance(probe, ActiveWreck.Pos) < 4.8f) continue;
                if (NemesisCombatEffects.TraceSightWallHit(center, probe, out _)) continue;
                open++;
            }
            return open;
        }

        internal static void ClearAll()
        {
            _stoppedBulletPtrs.Clear();
            for (int i = ActiveUgvs.Count - 1; i >= 0; i--)
            {
                ActiveUgvs[i]?.Dispose();
            }
            ActiveUgvs.Clear();
            for (int i = ActiveMechs.Count - 1; i >= 0; i--)
            {
                ActiveMechs[i]?.Dispose();
            }
            ActiveMechs.Clear();
            ActiveGunship?.Dispose();
            ActiveGunship = null;
            ActiveWreck?.Dispose();
            ActiveWreck = null;
        }
    }
}
