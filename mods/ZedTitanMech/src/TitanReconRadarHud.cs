using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ZedTitanMech
{
    /// <summary>
    /// 猎坦相控阵生命体扫描雷达 (Stage 2B-24)：
    /// 当玩家驾驶装备【猎坦相控阵火控侦察座舱 (torso_recon)】的泰坦机甲时，
    /// 直接替换原版右上角 MinimapPanel 内容层，实时扫描周围存活生命体：
    /// 敌人标红（Boss 菱形高亮）、中立标白、友好标绿，并随主炮塔旋转指示射界。
    /// 离舱或更换其他座舱时瞬间 100% 还原原版小地图。
    /// </summary>
    internal static class TitanReconRadarHud
    {
        private enum ContactFaction
        {
            Enemy = 0,
            Neutral = 1,
            Friendly = 2,
        }

        private struct RadarContact
        {
            public Vector2 ScreenRel;
            public float ClampedNormDist;
            public float CwAngleDeg;
            public ContactFaction Faction;
            public bool IsBoss;
            public float DistSqr;
        }

        private const int MaxBlipPool = 96;
        private static readonly float[] RangeSteps = { 40f, 60f, 90f };
        private static int _rangeIndex = 1; // default 60m

        private static bool _isShowing;
        private static IntPtr _boundWindowRootPtr;
        private static GameObject _radarRootGo;
        private static RectTransform _dialRt;
        private static RectTransform _sweepRt;
        private static RectTransform _turretPointerRt;
        private static Text _titleTxt;
        private static Text _rangeBtnTxt;
        private static Text _countsTxt;
        private static GameObject _offlineMaskGo;
        private static Text _offlineMsgTxt;

        private static readonly Image[] _blipImages = new Image[MaxBlipPool];
        private static readonly RectTransform[] _blipRts = new RectTransform[MaxBlipPool];
        private static readonly List<RadarContact> _contacts = new List<RadarContact>(MaxBlipPool);
        private static readonly List<RadarContact> _candidates = new List<RadarContact>(256);
        private static readonly HashSet<IntPtr> _seenCharPtrs = new HashSet<IntPtr>(128);
        private static readonly List<GameObject> _hiddenVanillaGos = new List<GameObject>(16);
        private static readonly List<UnityEngine.Object> _pinnedAssets = new List<UnityEngine.Object>(16);

        private static Sprite _spWhite;
        private static Sprite _spDial;
        private static Sprite _spSweepCone;
        private static Sprite _spBlipCircle;
        private static Sprite _spBlipDiamond;
        private static Sprite _spPointerArrow;
        private static Font _uiFont;

        private static float _sweepDeg;
        private static float _nextScanAt;
        private static int _cntEnemy;
        private static int _cntNeutral;
        private static int _cntFriendly;

        internal static void SyncRadar(bool shouldShow, TitanMechAttachment mech)
        {
            var mp = MinimapPanel._instance;
            if (!shouldShow || mech == null || mp == null || mp.windowRoot == null)
            {
                if (_isShowing) HideAndRestoreVanilla(mp);
                return;
            }

            if (!EnsureRadarHierarchy(mp))
            {
                if (_isShowing) HideAndRestoreVanilla(mp);
                return;
            }

            HideVanillaMapLayers(mp);
            if (!_radarRootGo.activeSelf) _radarRootGo.SetActive(true);
            _radarRootGo.transform.SetAsLastSibling();
            _isShowing = true;

            LayoutDialSquare();

            if (_titleTxt != null)
            {
                string expTitle = TitanL10n.L("猎坦相控阵", "獵坦相控陣", "Hunter Radar");
                if (!string.Equals(_titleTxt.text, expTitle, StringComparison.Ordinal))
                    _titleTxt.text = expTitle;
            }

            bool radarPowered = mech.IsEngineRunning && !mech.IsArmorDisabled && !mech.IsFuelDepleted;
            if (_offlineMaskGo != null && _offlineMaskGo.activeSelf != !radarPowered)
                _offlineMaskGo.SetActive(!radarPowered);

            if (!radarPowered)
            {
                if (_offlineMsgTxt != null)
                {
                    _offlineMsgTxt.text = mech.IsArmorDisabled
                        ? TitanL10n.L("雷达受损离线\n[需先焊补装甲]", "雷達受損離線\n[需先焊補裝甲]", "Radar Damaged\n[Weld Armor First]")
                        : (mech.IsFuelDepleted
                            ? TitanL10n.L("雷达离线\n[核心能源耗尽]", "雷達離線\n[核心能源耗盡]", "Radar Offline\n[Reactor Depleted]")
                            : TitanL10n.L("雷达待机离线\n[按 K 启动引擎]", "雷達待機離線\n[按 K 啟動引擎]", "Radar Standby\n[Press K Ignition]"));
                }
                for (int i = 0; i < MaxBlipPool; i++)
                {
                    if (_blipImages[i] != null && _blipImages[i].gameObject.activeSelf)
                        _blipImages[i].gameObject.SetActive(false);
                }
                if (_countsTxt != null) _countsTxt.text = TitanL10n.L("相控阵模块未供电", "相控陣模組未供電", "Radar Unpowered");
                return;
            }

            float dt = Time.deltaTime;
            _sweepDeg = (_sweepDeg - 135f * dt) % 360f;
            if (_sweepRt != null)
                _sweepRt.localEulerAngles = new Vector3(0f, 0f, _sweepDeg);

            UpdateTurretPointer(mech);

            if (Time.unscaledTime >= _nextScanAt)
            {
                _nextScanAt = Time.unscaledTime + 0.14f;
                RefreshRadarContacts(mech);
            }

            RenderBlipsAndCounts();
        }

        internal static void RestoreAndDispose()
        {
            try
            {
                HideAndRestoreVanilla(MinimapPanel._instance);
                if (_radarRootGo != null)
                {
                    UnityEngine.Object.Destroy(_radarRootGo);
                    _radarRootGo = null;
                }
            }
            catch { }
            _boundWindowRootPtr = IntPtr.Zero;
            _isShowing = false;
            _contacts.Clear();
            _candidates.Clear();
            _seenCharPtrs.Clear();
            _hiddenVanillaGos.Clear();
        }

        private static bool EnsureRadarHierarchy(MinimapPanel mp)
        {
            var winRoot = mp.windowRoot;
            if (winRoot == null) return false;

            if (_radarRootGo != null && _boundWindowRootPtr == winRoot.Pointer)
                return true;

            if (_radarRootGo != null)
            {
                try { UnityEngine.Object.Destroy(_radarRootGo); } catch { }
                _radarRootGo = null;
            }

            try
            {
                EnsureSprites();
                if (_uiFont == null)
                {
                    try { _uiFont = ToolSelectPanel.GetFont(); } catch { }
                    if (_uiFont == null) _uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                }

                _boundWindowRootPtr = winRoot.Pointer;
                _radarRootGo = new GameObject("ZedTitanReconRadarRoot");
                var rootRt = _radarRootGo.AddComponent<RectTransform>();
                rootRt.SetParent(winRoot.transform, false);
                rootRt.anchorMin = Vector2.zero;
                rootRt.anchorMax = Vector2.one;
                rootRt.offsetMin = new Vector2(3f, 3f);
                rootRt.offsetMax = new Vector2(-3f, -3f);

                var bgImg = _radarRootGo.AddComponent<Image>();
                bgImg.sprite = _spWhite;
                bgImg.color = new Color(0.030f, 0.062f, 0.055f, 1.0f);
                bgImg.raycastTarget = false;

                // Top compact header strip
                var topGo = new GameObject("TopBar");
                var topRt = topGo.AddComponent<RectTransform>();
                topRt.SetParent(rootRt, false);
                topRt.anchorMin = new Vector2(0f, 1f);
                topRt.anchorMax = new Vector2(1f, 1f);
                topRt.pivot = new Vector2(0.5f, 1f);
                topRt.anchoredPosition = Vector2.zero;
                topRt.sizeDelta = new Vector2(0f, 22f);
                var topImg = topGo.AddComponent<Image>();
                topImg.sprite = _spWhite;
                topImg.color = new Color(0.048f, 0.115f, 0.098f, 0.96f);
                topImg.raycastTarget = false;

                _titleTxt = CreateLabel(topRt, "Title", 6f, 0f, -54f, 22f, true, TitanL10n.L("猎坦相控阵", "獵坦相控陣", "Hunter Radar"), 11,
                    new Color(0.46f, 0.94f, 0.78f, 1f), TextAnchor.MiddleLeft);

                var rngGo = new GameObject("BtnRange");
                var rngRt = rngGo.AddComponent<RectTransform>();
                rngRt.SetParent(topRt, false);
                rngRt.anchorMin = new Vector2(1f, 0f);
                rngRt.anchorMax = new Vector2(1f, 1f);
                rngRt.pivot = new Vector2(1f, 0.5f);
                rngRt.anchoredPosition = new Vector2(-3f, 0f);
                rngRt.sizeDelta = new Vector2(46f, -4f);
                var rngImg = rngGo.AddComponent<Image>();
                rngImg.sprite = _spWhite;
                rngImg.color = new Color(0.11f, 0.25f, 0.21f, 0.96f);
                rngImg.raycastTarget = true;
                var rngBtn = rngGo.AddComponent<Button>();
                rngBtn.targetGraphic = rngImg;
                rngBtn.onClick.AddListener((UnityAction)new Action(() =>
                {
                    _rangeIndex = (_rangeIndex + 1) % RangeSteps.Length;
                    _nextScanAt = 0f;
                    if (_rangeBtnTxt != null) _rangeBtnTxt.text = $"{RangeSteps[_rangeIndex]:F0}m";
                }));
                _rangeBtnTxt = CreateFullLabel(rngRt, "RangeTxt", $"{RangeSteps[_rangeIndex]:F0}m", 10,
                    new Color(0.68f, 0.98f, 0.86f, 1f), TextAnchor.MiddleCenter);

                // Radar circular dial container in center
                var dialGo = new GameObject("RadarDial");
                _dialRt = dialGo.AddComponent<RectTransform>();
                _dialRt.SetParent(rootRt, false);
                _dialRt.anchorMin = new Vector2(0.5f, 0.5f);
                _dialRt.anchorMax = new Vector2(0.5f, 0.5f);
                _dialRt.pivot = new Vector2(0.5f, 0.5f);
                _dialRt.anchoredPosition = Vector2.zero;
                _dialRt.sizeDelta = new Vector2(148f, 148f);
                var dialImg = dialGo.AddComponent<Image>();
                dialImg.sprite = _spDial;
                dialImg.color = Color.white;
                dialImg.raycastTarget = false;

                // Rotating sweep beam
                var sweepGo = new GameObject("RadarSweep");
                _sweepRt = sweepGo.AddComponent<RectTransform>();
                _sweepRt.SetParent(_dialRt, false);
                _sweepRt.anchorMin = Vector2.zero;
                _sweepRt.anchorMax = Vector2.one;
                _sweepRt.offsetMin = Vector2.zero;
                _sweepRt.offsetMax = Vector2.zero;
                var sweepImg = sweepGo.AddComponent<Image>();
                sweepImg.sprite = _spSweepCone;
                sweepImg.color = new Color(0.32f, 0.98f, 0.74f, 0.78f);
                sweepImg.raycastTarget = false;

                // Blip pool
                for (int i = 0; i < MaxBlipPool; i++)
                {
                    var bGo = new GameObject($"Blip_{i}");
                    var bRt = bGo.AddComponent<RectTransform>();
                    bRt.SetParent(_dialRt, false);
                    bRt.anchorMin = new Vector2(0.5f, 0.5f);
                    bRt.anchorMax = new Vector2(0.5f, 0.5f);
                    bRt.pivot = new Vector2(0.5f, 0.5f);
                    bRt.sizeDelta = new Vector2(7f, 7f);
                    var bImg = bGo.AddComponent<Image>();
                    bImg.sprite = _spBlipCircle;
                    bImg.color = Color.white;
                    bImg.raycastTarget = false;
                    bGo.SetActive(false);
                    _blipRts[i] = bRt;
                    _blipImages[i] = bImg;
                }

                // Center Mech Turret Heading Indicator + Center Anchor
                var ptrGo = new GameObject("TurretPointer");
                _turretPointerRt = ptrGo.AddComponent<RectTransform>();
                _turretPointerRt.SetParent(_dialRt, false);
                _turretPointerRt.anchorMin = new Vector2(0.5f, 0.5f);
                _turretPointerRt.anchorMax = new Vector2(0.5f, 0.5f);
                _turretPointerRt.pivot = new Vector2(0.5f, 0.5f);
                _turretPointerRt.anchoredPosition = Vector2.zero;
                _turretPointerRt.sizeDelta = new Vector2(20f, 20f);
                var ptrImg = ptrGo.AddComponent<Image>();
                ptrImg.sprite = _spPointerArrow;
                ptrImg.color = new Color(0.42f, 0.98f, 0.88f, 0.98f);
                ptrImg.raycastTarget = false;

                // Bottom legend & count bar
                var botGo = new GameObject("BottomBar");
                var botRt = botGo.AddComponent<RectTransform>();
                botRt.SetParent(rootRt, false);
                botRt.anchorMin = new Vector2(0f, 0f);
                botRt.anchorMax = new Vector2(1f, 0f);
                botRt.pivot = new Vector2(0.5f, 0f);
                botRt.anchoredPosition = Vector2.zero;
                botRt.sizeDelta = new Vector2(0f, 22f);
                var botImg = botGo.AddComponent<Image>();
                botImg.sprite = _spWhite;
                botImg.color = new Color(0.048f, 0.115f, 0.098f, 0.96f);
                botImg.raycastTarget = false;
                _countsTxt = CreateFullLabel(botRt, "CountsTxt", "敌0 · 中0 · 友0", 11,
                    new Color(0.86f, 0.94f, 0.90f, 1f), TextAnchor.MiddleCenter);
                _countsTxt.supportRichText = true;

                // Offline overlay
                _offlineMaskGo = new GameObject("OfflineMask");
                var offRt = _offlineMaskGo.AddComponent<RectTransform>();
                offRt.SetParent(_dialRt, false);
                offRt.anchorMin = Vector2.zero;
                offRt.anchorMax = Vector2.one;
                offRt.offsetMin = Vector2.zero;
                offRt.offsetMax = Vector2.zero;
                var offImg = _offlineMaskGo.AddComponent<Image>();
                offImg.sprite = _spWhite;
                offImg.color = new Color(0.06f, 0.03f, 0.03f, 0.72f);
                offImg.raycastTarget = false;
                _offlineMsgTxt = CreateFullLabel(offRt, "OffTxt", "雷达离线", 11,
                    new Color(1.0f, 0.45f, 0.40f, 1f), TextAnchor.MiddleCenter);
                _offlineMaskGo.SetActive(false);

                LayoutDialSquare();
                _radarRootGo.SetActive(false);
                return true;
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] 构建猎坦相控阵雷达 UI 失败: " + ex.Message);
                return false;
            }
        }

        private static void LayoutDialSquare()
        {
            if (_radarRootGo == null || _dialRt == null) return;
            var rootRt = _radarRootGo.GetComponent<RectTransform>();
            if (rootRt == null) return;
            float w = rootRt.rect.width;
            float h = rootRt.rect.height - 46f;
            float sz = Mathf.Clamp(Mathf.Min(w, h) - 6f, 84f, 340f);
            if (Mathf.Abs(_dialRt.sizeDelta.x - sz) > 0.5f)
            {
                _dialRt.sizeDelta = new Vector2(sz, sz);
            }
        }

        private static void HideVanillaMapLayers(MinimapPanel mp)
        {
            void HideGo(GameObject go)
            {
                if (go == null || !go.activeSelf) return;
                bool tracked = false;
                for (int i = 0; i < _hiddenVanillaGos.Count; i++)
                {
                    if (_hiddenVanillaGos[i] != null && _hiddenVanillaGos[i].Pointer == go.Pointer)
                    {
                        tracked = true;
                        break;
                    }
                }
                if (!tracked) _hiddenVanillaGos.Add(go);
                go.SetActive(false);
            }

            HideGo(mp.mapContent?.gameObject);
            HideGo(mp.markerLayer?.gameObject);
            HideGo(mp.placeLayer?.gameObject);
            HideGo(mp.customMarkerLayer?.gameObject);
            HideGo(mp.entranceLayer?.gameObject);
            HideGo(mp.playerArrowRT?.gameObject);
            HideGo(mp.vehicleMarkerRT?.gameObject);
            HideGo(mp.cataclysmMarkerRT?.gameObject);
            HideGo(mp.autopilotRouteLine?.gameObject);
            HideGo(mp.autopilotDestinationMarkerRT?.gameObject);
            HideGo(mp.viewportBG?.gameObject);
        }

        private static void HideAndRestoreVanilla(MinimapPanel mp)
        {
            _isShowing = false;
            if (_radarRootGo != null && _radarRootGo.activeSelf)
                _radarRootGo.SetActive(false);

            for (int i = 0; i < _hiddenVanillaGos.Count; i++)
            {
                var go = _hiddenVanillaGos[i];
                if (go != null && !go.activeSelf)
                {
                    try { go.SetActive(true); } catch { }
                }
            }
            _hiddenVanillaGos.Clear();

            if (mp != null)
            {
                try { mp.UpdateMapTransform(); } catch { }
            }
        }

        private static void GetCameraScreenAxes(out Vector2 camRight, out Vector2 camUp)
        {
            Camera cam = null;
            try { cam = CameraControl.mainCam; } catch { }
            if (cam == null) cam = Camera.main;
            if (cam == null)
            {
                camRight = Vector2.right;
                camUp = Vector2.up;
                return;
            }
            Vector2 r = new Vector2(cam.transform.right.x, cam.transform.right.y);
            Vector2 u = new Vector2(cam.transform.up.x, cam.transform.up.y);
            camRight = r.sqrMagnitude > 1e-4f ? r.normalized : Vector2.right;
            camUp = u.sqrMagnitude > 1e-4f ? u.normalized : Vector2.up;
        }

        private static void UpdateTurretPointer(TitanMechAttachment mech)
        {
            if (_turretPointerRt == null) return;
            GetCameraScreenAxes(out Vector2 camR, out Vector2 camU);
            Vector2 wd = mech.TorsoDirWorld2D;
            float sx = Vector2.Dot(wd, camR);
            float sy = Vector2.Dot(wd, camU);
            if (sx * sx + sy * sy > 1e-4f)
            {
                float zAngle = -Mathf.Atan2(sx, sy) * Mathf.Rad2Deg;
                _turretPointerRt.localEulerAngles = new Vector3(0f, 0f, zAngle);
            }
        }

        private static void RefreshRadarContacts(TitanMechAttachment mech)
        {
            _contacts.Clear();
            _candidates.Clear();
            _seenCharPtrs.Clear();
            _cntEnemy = 0;
            _cntNeutral = 0;
            _cntFriendly = 0;

            var gc = GameController.instance;
            var veh = mech.GetVehicle();
            if (gc == null || veh == null) return;

            var player = gc.playerCharacter;
            int myVz = player != null ? player.standVz : (int)veh.ZLevel;
            Vector2 center = veh.transform.position;
            float rangeM = RangeSteps[_rangeIndex];
            float maxSqr = rangeM * rangeM * 1.15f;

            GetCameraScreenAxes(out Vector2 camR, out Vector2 camU);

            void TryCollectCharacter(BasicCharacterController ch)
            {
                try
                {
                    if (ch == null || ch.deadFlag || ch.netDeadFlag || ch.netSeatHoldHidden || ch.isPlayer) return;
                    if (player != null && ch.Pointer == player.Pointer) return;
                    if (!_seenCharPtrs.Add(ch.Pointer)) return;
                    if (ch.gameObject == null || !ch.gameObject.activeInHierarchy) return;

                    var hz = ch.TryCast<HordeZombieController>();
                    if (hz != null && !hz.hzActive) return;

                    int chVz = ch.standVz;
                    bool sameFloor = Mathf.Abs(chVz - myVz) <= 1;
                    if (!sameFloor && chVz == 0 && ch.characterData != null)
                        sameFloor = Mathf.Abs(ch.characterData.zLevel - myVz) <= 1;
                    if (!sameFloor) return;

                    Vector2 delta = (Vector2)ch.transform.position - center;
                    float sqr = delta.sqrMagnitude;
                    if (sqr > maxSqr) return;

                    float dist = Mathf.Sqrt(sqr);
                    Vector2 dirScreen = dist > 0.01f
                        ? new Vector2(Vector2.Dot(delta, camR) / dist, Vector2.Dot(delta, camU) / dist)
                        : Vector2.up;
                    float normDist = Mathf.Clamp01(dist / rangeM);
                    if (dist > rangeM) normDist = 0.97f;

                    ClassifyContact(ch, player, out ContactFaction fac, out bool isBoss);
                    if (fac == ContactFaction.Enemy) _cntEnemy++;
                    else if (fac == ContactFaction.Friendly) _cntFriendly++;
                    else _cntNeutral++;

                    float cwDeg = (Mathf.Atan2(dirScreen.x, dirScreen.y) * Mathf.Rad2Deg + 360f) % 360f;
                    _candidates.Add(new RadarContact
                    {
                        ScreenRel = dirScreen * normDist,
                        ClampedNormDist = normDist,
                        CwAngleDeg = cwDeg,
                        Faction = fac,
                        IsBoss = isBoss,
                        DistSqr = sqr,
                    });
                }
                catch { }
            }

            // Source 1: gc.characterList
            var list = gc.characterList;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    TryCollectCharacter(list[i]);
                }
            }

            // Source 2: gc.aiList fallback
            var aiList = gc.aiList;
            if (aiList != null)
            {
                for (int i = 0; i < aiList.Count; i++)
                {
                    BasicCharacterController ch = null;
                    try { ch = aiList[i]?.character; } catch { }
                    if (ch != null) TryCollectCharacter(ch);
                }
            }

            // Source 3: HordeZombieManager active slots (strictly read static s_instance!)
            try
            {
                var hzm = HordeZombieManager.s_instance;
                if (hzm != null && hzm.activeSlotCount > 0)
                {
                    var states = hzm.state;
                    int slotCount = hzm.activeSlotCount;
                    for (int k = 0; k < slotCount; k++)
                    {
                        try
                        {
                            int slot = hzm.GetActiveSlot(k);
                            if (slot < 0) continue;
                            if (states != null && slot < states.Length)
                            {
                                byte st = states[slot];
                                if (st == 0 || st == 5) continue;
                            }
                            if (Mathf.Abs(hzm.GetSlotZLevel(slot) - myVz) > 1) continue;

                            var ctrl = hzm.GetController(slot);
                            if (ctrl != null)
                            {
                                if (ctrl.deadFlag || ctrl.netDeadFlag || ctrl.netSeatHoldHidden) continue;
                                if (!_seenCharPtrs.Add(ctrl.Pointer)) continue;
                            }

                            Vector2 hPos = hzm.GetSlotPositionSafe(slot);
                            Vector2 delta = hPos - center;
                            float sqr = delta.sqrMagnitude;
                            if (sqr > maxSqr) continue;

                            float dist = Mathf.Sqrt(sqr);
                            Vector2 dirScreen = dist > 0.01f
                                ? new Vector2(Vector2.Dot(delta, camR) / dist, Vector2.Dot(delta, camU) / dist)
                                : Vector2.up;
                            float normDist = Mathf.Clamp01(dist / rangeM);
                            if (dist > rangeM) normDist = 0.97f;

                            _cntEnemy++;
                            float cwDeg = (Mathf.Atan2(dirScreen.x, dirScreen.y) * Mathf.Rad2Deg + 360f) % 360f;
                            _candidates.Add(new RadarContact
                            {
                                ScreenRel = dirScreen * normDist,
                                ClampedNormDist = normDist,
                                CwAngleDeg = cwDeg,
                                Faction = ContactFaction.Enemy,
                                IsBoss = false,
                                DistSqr = sqr,
                            });
                        }
                        catch { }
                    }
                }
            }
            catch { }

            if (_candidates.Count > MaxBlipPool)
            {
                _candidates.Sort((a, b) =>
                {
                    if (a.IsBoss != b.IsBoss) return b.IsBoss.CompareTo(a.IsBoss);
                    return a.DistSqr.CompareTo(b.DistSqr);
                });
            }

            int take = Mathf.Min(_candidates.Count, MaxBlipPool);
            for (int i = 0; i < take; i++)
            {
                _contacts.Add(_candidates[i]);
            }
        }

        private static void ClassifyContact(BasicCharacterController ch, HumanCharacterController player, out ContactFaction faction, out bool isBoss)
        {
            isBoss = false;
            try
            {
                isBoss = ch.ShowBossPhaseTicks ||
                         ch.TryCast<GiantZombieController>() != null ||
                         ch.TryCast<FactoryMechController>() != null ||
                         ch.TryCast<FinalBossController>() != null ||
                         ch.TryCast<TankController>() != null;
            }
            catch { }

            // 1. Peaceful wild animals (Deer, non-predator wild animals) -> Neutral (White)
            bool isPredatorOrMonster = false;
            try
            {
                isPredatorOrMonster =
                    ch.TryCast<BearController>() != null ||
                    ch.TryCast<SnakeCharacterController>() != null ||
                    ch.TryCast<GiantLizardController>() != null ||
                    ch.TryCast<GiantPythonController>() != null ||
                    ch.TryCast<ZombieController>() != null ||
                    ch.TryCast<HordeZombieController>() != null ||
                    ch.TryCast<GiantZombieController>() != null ||
                    ch.TryCast<FactoryMechController>() != null ||
                    ch.TryCast<FinalBossController>() != null ||
                    ch.TryCast<BoomerController>() != null ||
                    ch.TryCast<TankController>() != null ||
                    ch.TryCast<ScreamerController>() != null ||
                    ch.TryCast<MutationCharacterController>() != null ||
                    ch.TryCast<MultileggedController>() != null ||
                    ch.TryCast<TentacleSpiderController>() != null ||
                    ch.TryCast<CrawlCharacterController>() != null ||
                    ch.TryCast<CorpsewheelController>() != null ||
                    ch.TryCast<CarrionCharacterController>() != null;
            }
            catch { }

            bool isWildPeaceful = false;
            try
            {
                if (ch.TryCast<DeerController>() != null)
                {
                    isWildPeaceful = true;
                }
                else if (!isPredatorOrMonster && ch.characterData != null && ch.characterData.camp == CharacterData.CampWildAnimal)
                {
                    isWildPeaceful = true;
                }
            }
            catch { }

            if (isWildPeaceful)
            {
                faction = ContactFaction.Neutral;
                return;
            }

            // 2. Friendly (Green): player allies, team NPCs, recruited followers, same camp for damage
            try
            {
                if (BasicCharacterController.IsPlayerSideCharacter(ch) ||
                    (player != null && BasicCharacterController.IsSameSideForDamage(player, ch)))
                {
                    faction = ContactFaction.Friendly;
                    return;
                }
            }
            catch { }

            // 3. Hostile (Red): zombies, monsters, predators, hostile NPC camps (including ZedNemesis hostile factions)
            bool hostile = isPredatorOrMonster || ch.isVehicleZombie || ch.monsterAttr != null;
            if (!hostile && ch.characterData != null)
            {
                try
                {
                    hostile = BasicCharacterController.IsHostileCamp(ch.characterData) ||
                              CharacterData.IsHostileCamp(ch.characterData.camp);
                }
                catch { }
            }
            if (hostile)
            {
                faction = ContactFaction.Enemy;
                return;
            }

            // 4. Everything else living (neutral merchants, non-hostile survivors, unaggroed patrol factions) -> Neutral (White)
            faction = ContactFaction.Neutral;
        }

        private static void RenderBlipsAndCounts()
        {
            if (_dialRt == null) return;
            float radiusPx = Mathf.Max(20f, _dialRt.sizeDelta.x * 0.455f);
            float beamCwDeg = ((-_sweepDeg % 360f) + 360f) % 360f;

            int n = Mathf.Min(_contacts.Count, MaxBlipPool);
            for (int i = 0; i < MaxBlipPool; i++)
            {
                var img = _blipImages[i];
                var rt = _blipRts[i];
                if (img == null || rt == null) continue;

                if (i >= n)
                {
                    if (img.gameObject.activeSelf) img.gameObject.SetActive(false);
                    continue;
                }

                var c = _contacts[i];
                if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
                rt.anchoredPosition = c.ScreenRel * radiusPx;

                float lagDeg = (beamCwDeg - c.CwAngleDeg + 360f) % 360f;
                float ping = lagDeg < 58f ? (1f - lagDeg / 58f) : 0f;

                float baseSz = c.IsBoss ? 10.5f : (c.Faction == ContactFaction.Enemy ? 6.8f : 6.2f);
                float sz = baseSz * (1f + 0.42f * ping);
                rt.sizeDelta = new Vector2(sz, sz);

                Sprite targetSp = c.IsBoss ? _spBlipDiamond : _spBlipCircle;
                if (img.sprite != targetSp) img.sprite = targetSp;

                Color baseCol;
                if (c.Faction == ContactFaction.Enemy)
                    baseCol = new Color(1.0f, 0.24f, 0.20f, 1f);
                else if (c.Faction == ContactFaction.Friendly)
                    baseCol = new Color(0.22f, 0.94f, 0.48f, 1f);
                else
                    baseCol = new Color(0.96f, 0.98f, 1.0f, 1f);

                float alpha = c.IsBoss ? (0.82f + 0.18f * ping) : (0.58f + 0.42f * ping);
                img.color = Color.Lerp(baseCol, Color.white, ping * 0.28f) * new Color(1f, 1f, 1f, alpha);
            }

            if (_countsTxt != null)
            {
                string lblE = TitanL10n.L("敌", "敵", "E");
                string lblN = TitanL10n.L("中", "中", "N");
                string lblF = TitanL10n.L("友", "友", "F");
                _countsTxt.text =
                    $"<color=#FF5B52>{lblE} {_cntEnemy}</color>   " +
                    $"<color=#F2F6FA>{lblN} {_cntNeutral}</color>   " +
                    $"<color=#44EB7E>{lblF} {_cntFriendly}</color>";
            }
        }

        private static Text CreateLabel(
            RectTransform parent, string name, float x, float y, float wAdd, float h,
            bool stretchX, string txt, int fontSize, Color col, TextAnchor align)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(stretchX ? 1f : 0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.offsetMin = new Vector2(x, 0f);
            rt.offsetMax = new Vector2(wAdd, 0f);
            var t = go.AddComponent<Text>();
            if (_uiFont != null) t.font = _uiFont;
            t.fontSize = fontSize;
            t.color = col;
            t.alignment = align;
            t.text = txt;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        private static Text CreateFullLabel(
            RectTransform parent, string name, string txt, int fontSize, Color col, TextAnchor align)
        {
            return CreateLabel(parent, name, 2f, 0f, -2f, 0f, true, txt, fontSize, col, align);
        }

        private static void EnsureSprites()
        {
            if (_spWhite == null)
            {
                var wtex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                wtex.hideFlags = HideFlags.HideAndDontSave;
                var cols = new Color[16];
                for (int i = 0; i < 16; i++) cols[i] = Color.white;
                wtex.SetPixels(cols);
                wtex.Apply(false, false);
                wtex.filterMode = FilterMode.Point;
                _spWhite = PinSprite(wtex, new Vector2(0.5f, 0.5f));
            }
            if (_spDial == null) _spDial = BuildDialSprite(256);
            if (_spSweepCone == null) _spSweepCone = BuildSweepSprite(256);
            if (_spBlipCircle == null) _spBlipCircle = BuildCircleSprite(24);
            if (_spBlipDiamond == null) _spBlipDiamond = BuildDiamondSprite(24);
            if (_spPointerArrow == null) _spPointerArrow = BuildPointerSprite(32);
        }

        private static Sprite PinSprite(Texture2D tex, Vector2 pivot)
        {
            var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), pivot, 100f);
            sp.hideFlags = HideFlags.HideAndDontSave;
            _pinnedAssets.Add(tex);
            _pinnedAssets.Add(sp);
            return sp;
        }

        private static Sprite BuildDialSprite(int sz)
        {
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            var cols = new Color32[sz * sz];
            float half = (sz - 1) * 0.5f;
            float maxR = half - 2f;

            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float rn = r / maxR;

                    if (rn > 1.01f)
                    {
                        cols[y * sz + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    // Base dark phosphor scope plate
                    Color c = new Color(0.032f, 0.088f, 0.072f, 0.98f);

                    // Outer luminous ring
                    if (Mathf.Abs(r - maxR) <= 1.35f)
                    {
                        c = new Color(0.28f, 0.85f, 0.66f, 0.92f);
                    }
                    // Inner concentric range rings (1/3 and 2/3)
                    else if (Mathf.Abs(rn - 0.333f) <= 0.009f || Mathf.Abs(rn - 0.667f) <= 0.009f)
                    {
                        c = Color.Lerp(c, new Color(0.24f, 0.72f, 0.56f, 1f), 0.55f);
                    }
                    // Soft crosshairs
                    else if (Mathf.Abs(dx) <= 0.75f || Mathf.Abs(dy) <= 0.75f)
                    {
                        c = Color.Lerp(c, new Color(0.20f, 0.60f, 0.48f, 1f), 0.32f);
                    }
                    // 12 radial tick marks near outer rim
                    else if (rn > 0.91f && rn < 0.99f)
                    {
                        float ang = (Mathf.Atan2(dy, dx) * Mathf.Rad2Deg + 360f) % 30f;
                        if (ang < 1.8f || ang > 28.2f)
                            c = Color.Lerp(c, new Color(0.40f, 0.92f, 0.74f, 1f), 0.72f);
                    }

                    cols[y * sz + x] = c;
                }
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            return PinSprite(tex, new Vector2(0.5f, 0.5f));
        }

        private static Sprite BuildSweepSprite(int sz)
        {
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            var cols = new Color32[sz * sz];
            float half = (sz - 1) * 0.5f;
            float maxR = half - 3f;

            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r > maxR || r < 2f)
                    {
                        cols[y * sz + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }
                    // Clockwise angle from 12 o'clock: beam trails behind (CCW of 0 deg -> 295..360)
                    float cwDeg = (Mathf.Atan2(dx, dy) * Mathf.Rad2Deg + 360f) % 360f;
                    float trailDeg = (360f - cwDeg) % 360f; // 0 at leading edge, grows behind CCW
                    if (trailDeg > 66f)
                    {
                        cols[y * sz + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }
                    float t = 1f - trailDeg / 66f;
                    float edgeBoost = trailDeg < 2.2f ? 1.0f : Mathf.Pow(t, 2.1f) * 0.56f;
                    float rFade = Mathf.Clamp01((maxR - r) / 4f);
                    cols[y * sz + x] = new Color(1f, 1f, 1f, edgeBoost * rFade);
                }
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            return PinSprite(tex, new Vector2(0.5f, 0.5f));
        }

        private static Sprite BuildCircleSprite(int sz)
        {
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[sz * sz];
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float d = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half;
                    float a = Mathf.Clamp01((1.0f - d) * 2.4f);
                    cols[y * sz + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            return PinSprite(tex, new Vector2(0.5f, 0.5f));
        }

        private static Sprite BuildDiamondSprite(int sz)
        {
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[sz * sz];
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float d = (Mathf.Abs(x - half) + Mathf.Abs(y - half)) / half;
                    float a = Mathf.Clamp01((1.0f - d) * 2.5f);
                    cols[y * sz + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            return PinSprite(tex, new Vector2(0.5f, 0.5f));
        }

        private static Sprite BuildPointerSprite(int sz)
        {
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[sz * sz];
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float nx = Mathf.Abs(x - half) / half;
                    float ny = (y - half) / half;
                    bool inTriangle = ny >= -0.35f && ny <= 0.85f && nx <= Mathf.Max(0f, (0.85f - ny) * 0.45f);
                    bool inCenterDot = (nx * nx + ny * ny) <= 0.09f;
                    cols[y * sz + x] = (inTriangle || inCenterDot) ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
                }
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            return PinSprite(tex, new Vector2(0.5f, 0.5f));
        }
    }
}
