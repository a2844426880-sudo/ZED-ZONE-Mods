using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ZedNemesis
{
    internal sealed class VehicleDebuffState
    {
        public float EmpSlowUntil;
        public float VoltDrainUntil;
        public float AcidSlowUntil;
        public float ThermiteBurnUntil;
        public float ThermiteDps;
        public float BurnTickTimer;
    }

    public sealed class NemesisManager : MonoBehaviour
    {
        internal static NemesisManager Instance;

        // Iron Law 11 / 18: Pure C# state flags for fast O(1) OnGUI / raycast blocking checks
        internal static bool IsPanelOpen;
        internal static Rect LastPanelGuiRect;
        internal static float BlockClickUntil;

        private static readonly Dictionary<IntPtr, VehicleDebuffState> _vehDebuffs = new Dictionary<IntPtr, VehicleDebuffState>();

        private int _selectedIndex = 0;
        private bool _wasInWorld = false;
        private float _lastHotkeyTime = -10f;

        private bool _stylesReady;
        private Font _cachedFont;
        private Texture2D _texBgDark;
        private Texture2D _texCardBg;
        private Texture2D _texCardSelected;
        private Texture2D _texHeaderBar;
        private Texture2D _texAmberAccent;
        private Texture2D _texBtnNormal;
        private Texture2D _texBtnHover;

        private GUIStyle _stylePanel;
        private GUIStyle _styleCard;
        private GUIStyle _styleCardSel;
        private GUIStyle _styleHeader;
        private GUIStyle _styleAmberBar;
        private GUIStyle _styleBtn;
        private GUIStyle _styleBtnAccent;
        private GUIStyle _styleTitle;
        private GUIStyle _styleBody;
        private GUIStyle _styleSub;

        private readonly Dictionary<string, GUIStyle> _codexIconStyles = new Dictionary<string, GUIStyle>(StringComparer.Ordinal);
        private readonly Dictionary<NemesisFaction, Texture2D> _factionTex = new Dictionary<NemesisFaction, Texture2D>();
        private readonly Dictionary<NemesisFaction, GUIStyle> _factionBarStyles = new Dictionary<NemesisFaction, GUIStyle>();
        private readonly Dictionary<NemesisFaction, GUIStyle> _factionCardIconStyles = new Dictionary<NemesisFaction, GUIStyle>();

        public NemesisManager(IntPtr ptr) : base(ptr) { }

        public void Awake()
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        [HideFromIl2Cpp]
        internal static bool ShouldBlockWorldInput()
        {
            return IsPanelOpen || NemesisTradeHallUI.IsOpen || Time.unscaledTime < BlockClickUntil;
        }

        [HideFromIl2Cpp]
        internal static void DevOpenPanel()
        {
            NemesisAudioSynth.EnsureInitialized();
            NemesisAssets.EnsureLoaded(ZedNemesisPlugin.ModDirectory);
            SetPanelOpen(true);
            BlockClickUntil = Time.unscaledTime + 0.25f;
        }

        [HideFromIl2Cpp]
        internal static void DevSpawnSelected()
        {
            if (Instance == null) return;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || !GameController.initFinishFlag || player == null) return;
            string id = NemesisCatalog.OrderedIds[Mathf.Clamp(Instance._selectedIndex, 0, NemesisCatalog.OrderedIds.Length - 1)];
            Instance.SpawnSingleAroundPlayer(gc, player, id, 1);
        }

        [HideFromIl2Cpp]
        internal static void DevSpawnSkirmish(bool allFour)
        {
            if (Instance == null) return;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || !GameController.initFinishFlag || player == null) return;
            Instance.SpawnMultiFactionSkirmish(gc, player, allFour);
        }

        [HideFromIl2Cpp]
        private static void SetPanelOpen(bool open)
        {
            if (IsPanelOpen == open) return;
            IsPanelOpen = open;
            if (open)
            {
                try
                {
                    Cursor.visible = true;
                    Cursor.lockState = CursorLockMode.None;
                    MouseController.InvalidateCursorCache();
                }
                catch { }
            }
            else
            {
                try
                {
                    MouseController.InvalidateCursorCache();
                }
                catch { }
            }
        }

        [HideFromIl2Cpp]
        internal static bool IsMouseOverVisibleModPanel()
        {
            if (NemesisTradeHallUI.IsOpen) return false;
            if (Time.unscaledTime < BlockClickUntil) return true;
            if (!IsPanelOpen) return false;
            try
            {
                Vector2 m = Input.mousePosition;
                Vector2 guiPt = new Vector2(m.x, Screen.height - m.y);
                return LastPanelGuiRect.Contains(guiPt);
            }
            catch { }
            return false;
        }

        [HideFromIl2Cpp]
        internal static bool IsBlockingUIOpen()
        {
            try
            {
                if (Time.timeScale <= 0.001f) return true;
                var gc = GameController.instance;
                if (gc != null && gc.isSoftPaused) return true;

                if (IsMonoActive(PauseMenuPanel._instance)) return true;
                if (IsMonoActive(GameOptionsPanel._instance)) return true;
                if (IsMonoActive(GameplaySettingsPanel._instance)) return true;
                if (IsMonoActive(KeyMappingPanel._instance)) return true;
                if (IsMonoActive(GameDataPanel_IngameSave._instance)) return true;
                if (IsMonoActive(GameDataPanel_IngameLoad._instance)) return true;
                if (IsMonoActive(WeaponModifyPanel._instance)) return true;
                if (IsMonoActive(TradePanel._instance)) return true;
                if (IsMonoActive(NPCDialogPanel._instance)) return true;
                if (IsMonoActive(DialoguePanel._instance)) return true;
                if (IsMonoActive(SleepingPanel._instance)) return true;
                if (IsMonoActive(ComputerPanel._instance)) return true;

                var tip = TextInputPanel._instance;
                if (tip != null && !tip.closed && IsMonoActive(tip)) return true;
                if (InlineRenameField.IsOpen) return true;

                var inv = PlayerInventoryPanel._instance;
                if (IsMonoActive(inv) && IsCanvasVisible(inv)) return true;
                var loot = LootInventoryPanel._instance;
                if (IsMonoActive(loot) && IsCanvasVisible(loot)) return true;
                var craft = CraftPanel._instance;
                if (IsMonoActive(craft) && IsCanvasVisible(craft)) return true;
                var cons = ConstructionPanel._instance;
                if (cons != null && cons.built && IsMonoActive(cons)) return true;
            }
            catch { }
            return false;
        }

        [HideFromIl2Cpp]
        private static bool IsMonoActive(MonoBehaviour mb) => mb != null && mb.gameObject != null && mb.gameObject.activeInHierarchy;

        [HideFromIl2Cpp]
        private static bool IsCanvasVisible(MonoBehaviour mb)
        {
            if (mb == null) return false;
            var cg = mb.GetComponentInParent<CanvasGroup>();
            return cg == null || cg.alpha > 0.05f;
        }

        [HideFromIl2Cpp]
        private static VehicleDebuffState GetOrAddDebuff(BasicVehicle veh)
        {
            if (!_vehDebuffs.TryGetValue(veh.Pointer, out var st))
            {
                st = new VehicleDebuffState();
                _vehDebuffs[veh.Pointer] = st;
            }
            return st;
        }

        [HideFromIl2Cpp]
        internal static void ApplyEmpSlow(BasicVehicle veh, float duration)
        {
            if (veh == null) return;
            var st = GetOrAddDebuff(veh);
            st.EmpSlowUntil = Mathf.Max(st.EmpSlowUntil, Time.time + duration);
        }

        [HideFromIl2Cpp]
        internal static void ApplyVoltDrain(BasicVehicle veh, float duration)
        {
            if (veh == null) return;
            var st = GetOrAddDebuff(veh);
            st.VoltDrainUntil = Mathf.Max(st.VoltDrainUntil, Time.time + duration);
        }

        [HideFromIl2Cpp]
        internal static void ApplyAcidSlow(BasicVehicle veh, float duration)
        {
            if (veh == null) return;
            var st = GetOrAddDebuff(veh);
            st.AcidSlowUntil = Mathf.Max(st.AcidSlowUntil, Time.time + duration);
        }

        [HideFromIl2Cpp]
        internal static void ApplyThermiteBurn(BasicVehicle veh, float duration, float dps)
        {
            if (veh == null) return;
            var st = GetOrAddDebuff(veh);
            st.ThermiteBurnUntil = Mathf.Max(st.ThermiteBurnUntil, Time.time + duration);
            st.ThermiteDps = Mathf.Max(st.ThermiteDps, dps);
        }

        [HideFromIl2Cpp]
        internal static float GetVehicleMoveMultiplier(BasicVehicle veh)
        {
            if (veh == null || !_vehDebuffs.TryGetValue(veh.Pointer, out var st)) return 1.0f;
            float mult = 1.0f;
            float now = Time.time;
            if (now < st.EmpSlowUntil) mult = Mathf.Min(mult, 0.20f);
            if (now < st.VoltDrainUntil) mult = Mathf.Min(mult, 0.65f);
            if (now < st.AcidSlowUntil) mult = Mathf.Min(mult, 0.75f);
            return mult;
        }

        public void Update()
        {
            try
            {
                var gc = GameController.instance;
                if (gc == null || !GameController.initFinishFlag || gc.playerCharacter == null)
                {
                    if (_wasInWorld)
                    {
                        _wasInWorld = false;
                        NemesisFactionDiplomacy.ResetAllState();
                        NemesisBossDirector.ResetAll();
                    }
                    NemesisTradeHallUI.Close(silent: true);
                    SetPanelOpen(false);
                    return;
                }
                _wasInWorld = true;

                float dt = Time.deltaTime;
                NemesisBossAudio.Tick(dt);
                if (Time.timeScale > 0.001f)
                {
                    NemesisCombatEffects.Tick(dt);
                    TickVehicleDebuffs(dt);
                    NemesisUnitController.PruneDeadOrNull();
                    NemesisHumanUnit.PruneDeadOrNull();
                    NemesisSquadDirector.Tick(dt, gc, gc.playerCharacter);
                    NemesisFactionDiplomacy.Tick(dt, gc, gc.playerCharacter, this);
                    NemesisFactionTradeSystem.Tick(dt, gc, gc.playerCharacter);
                    NemesisBossDirector.Tick(dt, gc, gc.playerCharacter);
                }

                bool blocking = IsBlockingUIOpen();
                if (blocking && IsPanelOpen) SetPanelOpen(false);
                if (blocking && NemesisTradeHallUI.IsOpen) NemesisTradeHallUI.Close(silent: true);
                if (!blocking) NemesisTradeHallUI.Tick(dt);

                if (IsPanelOpen)
                {
                    try
                    {
                        Cursor.visible = true;
                        Cursor.lockState = CursorLockMode.None;
                    }
                    catch { }
                }

                if (Time.timeScale > 0.001f && !blocking)
                {
                    if (IsPanelOpen &&
                        (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Tab)) &&
                        Time.unscaledTime - _lastHotkeyTime > 0.20f)
                    {
                        _lastHotkeyTime = Time.unscaledTime;
                        BlockClickUntil = Time.unscaledTime + 0.25f;
                        SetPanelOpen(false);
                    }

                    NemesisZoneSpawner.Tick(dt, gc, gc.playerCharacter, this);
                }
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] Manager Update error: " + ex.Message);
            }
        }

        [HideFromIl2Cpp]
        private void TickVehicleDebuffs(float dt)
        {
            if (_vehDebuffs.Count == 0) return;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            var veh = (player != null && player.isDriving) ? player.drivingVehicle : null;
            if (veh != null && _vehDebuffs.TryGetValue(veh.Pointer, out var st))
            {
                if (Time.time < st.ThermiteBurnUntil)
                {
                    st.BurnTickTimer -= dt;
                    if (st.BurnTickTimer <= 0f)
                    {
                        st.BurnTickTimer = 0.50f;
                        float tickDmg = st.ThermiteDps * 0.50f;
                        NemesisCombatEffects.ApplyDamageToPlayerOrVehicle(tickDmg, 0f, veh.transform.position, Vector2.zero, null);
                    }
                }
            }
        }

        [HideFromIl2Cpp]
        internal void SpawnFactionSquadNearPlayer(GameController gc, HumanCharacterController player, NemesisFaction faction, int tier)
        {
            if (!EnsureReadyOrNotify() || gc == null || player == null) return;
            Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                ? (Vector2)player.drivingVehicle.transform.position
                : (Vector2)player.transform.position;
            float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            Vector2 center = pPos + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 13.5f;
            int n = SpawnFactionSquadAtWorldPos(faction, tier, center);
            if (n > 0)
            {
                string extra = string.Empty;
                if (faction == NemesisFaction.IronOrder)
                {
                    extra = NemesisFactionDiplomacy.WantedStars > 0
                        ? "（通缉生效中，已展开追捕）"
                        : "（中立巡逻，主动清尸，靠近军官按[F]可交易）";
                }
                ShowAlertToast(
                    "【战术空投】[" + NemesisCatalog.GetFactionDisplayName(faction) + "] 战斗小队 ×" + n + " 已就位！" + extra,
                    true);
            }
            else
            {
                ShowAlertToast("【战术空投】附近地形受阻，未成功创建单位，请移动到开阔地带重试。", false);
            }
        }

        [HideFromIl2Cpp]
        internal int SpawnFactionSquadAtWorldPos(NemesisFaction faction, int tier, Vector2 centerPos)
        {
            if (!EnsureReadyOrNotify()) return 0;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || player == null) return 0;

            string[] roster = NemesisCatalog.GetSquadRoster(faction, tier);
            if (roster == null || roster.Length == 0) return 0;

            SByte zLevel = ZedZone.Net.NetZLayers.LocalZLevel();
            NemesisSquadInstance squad = (faction != NemesisFaction.BiotechMutants)
                ? NemesisSquadDirector.CreateSquad(faction, centerPos, zLevel)
                : null;

            int ok = 0;
            float baseAng = UnityEngine.Random.Range(0f, 360f);
            for (int i = 0; i < roster.Length; i++)
            {
                float rad = (baseAng + i * (360f / roster.Length)) * Mathf.Deg2Rad;
                float r = 2.1f + (i % 2) * 1.1f;
                Vector2 pos = centerPos + new Vector2(Mathf.Cos(rad) * r, Mathf.Sin(rad) * r);
                if (SpawnEnemyNearPosition(gc, player, roster[i], pos, squad))
                {
                    ok++;
                }
            }
            return ok;
        }

        [HideFromIl2Cpp]
        internal int SpawnCustomRoleSquadAtWorldPos(
            NemesisFaction faction,
            string[] roles,
            Vector2 centerPos,
            out NemesisSquadInstance squad,
            BasicCharacterController alertTarget = null)
        {
            squad = null;
            if (!EnsureReadyOrNotify() || roles == null || roles.Length == 0) return 0;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || player == null) return 0;

            SByte zLevel = ZedZone.Net.NetZLayers.LocalZLevel();
            squad = (faction != NemesisFaction.BiotechMutants)
                ? NemesisSquadDirector.CreateSquad(faction, centerPos, zLevel)
                : null;

            int ok = 0;
            float baseAng = UnityEngine.Random.Range(0f, 360f);
            for (int i = 0; i < roles.Length; i++)
            {
                if (string.IsNullOrEmpty(roles[i])) continue;
                float rad = (baseAng + i * (360f / roles.Length)) * Mathf.Deg2Rad;
                float r = 2.0f + (i % 2) * 1.1f;
                Vector2 pos = centerPos + new Vector2(Mathf.Cos(rad) * r, Mathf.Sin(rad) * r);
                if (SpawnEnemyNearPosition(gc, player, roles[i], pos, squad))
                {
                    ok++;
                }
            }

            if (ok > 0 && squad != null && alertTarget != null && !alertTarget.deadFlag)
            {
                for (int i = 0; i < squad.Members.Count; i++)
                {
                    var m = squad.Members[i];
                    if (m != null && m.IsAlive) m.AlertTarget(alertTarget);
                }
            }
            return ok;
        }

        [HideFromIl2Cpp]
        internal void SpawnMultiFactionSkirmish(GameController gc, HumanCharacterController player, bool allFour)
        {
            if (!EnsureReadyOrNotify() || gc == null || player == null) return;
            Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                ? (Vector2)player.drivingVehicle.transform.position
                : (Vector2)player.transform.position;

            int total = 0;
            if (allFour)
            {
                NemesisFaction[] all =
                {
                    NemesisFaction.IronOrder,
                    NemesisFaction.ObsidianMercs,
                    NemesisFaction.MadDogRaiders,
                    NemesisFaction.BiotechMutants,
                };
                for (int i = 0; i < all.Length; i++)
                {
                    float ang = (45f + i * 90f) * Mathf.Deg2Rad;
                    Vector2 c = pPos + new Vector2(Mathf.Cos(ang) * 15.5f, Mathf.Sin(ang) * 15.5f);
                    total += SpawnFactionSquadAtWorldPos(all[i], 2, c);
                }
                ShowAlertToast("【四方混战演习】全 4 大敌对势力小队共计 " + total + " 名单位空降交火！", true);
            }
            else
            {
                NemesisFaction fA = (NemesisFaction)UnityEngine.Random.Range(0, 3);
                NemesisFaction fB = (NemesisFaction)(((int)fA + 1) % 4);
                float baseAng = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                Vector2 forward = pPos + new Vector2(Mathf.Cos(baseAng), Mathf.Sin(baseAng)) * 16.0f;
                Vector2 perp = new Vector2(-Mathf.Sin(baseAng), Mathf.Cos(baseAng)) * 6.0f;

                total += SpawnFactionSquadAtWorldPos(fA, 2, forward - perp);
                total += SpawnFactionSquadAtWorldPos(fB, 2, forward + perp);
                ShowAlertToast(
                    "【多阵营冲突】[" + NemesisCatalog.GetFactionDisplayName(fA) + "] vs [" +
                    NemesisCatalog.GetFactionDisplayName(fB) + "] 合计 " + total + " 单位开战！",
                    true);
            }
        }

        [HideFromIl2Cpp]
        internal void SpawnSingleAroundPlayer(GameController gc, HumanCharacterController player, string enemyId, int count, bool isAmbush = false)
        {
            if (!EnsureReadyOrNotify() || gc == null || player == null) return;
            if (!NemesisCatalog.ById.TryGetValue(enemyId, out var def)) return;

            Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                ? (Vector2)player.drivingVehicle.transform.position
                : (Vector2)player.transform.position;

            NemesisSquadInstance squad = def.IsHuman
                ? NemesisSquadDirector.CreateSquad(def.Faction, pPos, ZedZone.Net.NetZLayers.LocalZLevel())
                : null;

            int ok = 0;
            for (int i = 0; i < count; i++)
            {
                float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float dist = isAmbush ? UnityEngine.Random.Range(14f, 18f) : UnityEngine.Random.Range(9.5f, 13.5f);
                Vector2 target = pPos + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * dist;
                if (SpawnEnemyNearPosition(gc, player, enemyId, target, squad)) ok++;
            }

            if (ok > 0)
            {
                string prefix = isAmbush ? "【野外强敌警报】" : "【战术空投生成】";
                ShowAlertToast(prefix + "[" + def.FactionCn + "] " + def.NameCn + " ×" + ok + " 已现身！" + def.WeakpointCn, true);
            }
            else
            {
                ShowAlertToast("【反机甲强敌】附近落点暂时被地形堵住或无法创建宿主，请到开阔处重试！", false);
            }
        }

        [HideFromIl2Cpp]
        private bool EnsureReadyOrNotify()
        {
            NemesisAudioSynth.EnsureInitialized();
            if (!NemesisAssets.EnsureLoaded(ZedNemesisPlugin.ModDirectory))
            {
                ShowAlertToast("【ZedNemesis】未找到 2D 资源图集，请检查 Mods\\ZedNemesis\\assets 完整度！", true);
                return false;
            }
            return true;
        }

        [HideFromIl2Cpp]
        internal static int GetActiveSessionPlayerCount()
        {
            try
            {
                if (ZedZone.Net.NetPlayerSync.instance != null)
                {
                    int remote = Mathf.Max(0, ZedZone.Net.NetPlayerSync.remotePlayerCount);
                    return Mathf.Max(1, 1 + remote);
                }
            }
            catch { }
            return 1;
        }

        [HideFromIl2Cpp]
        internal static float ComputePlayerCountHpFactor(int playerCount)
        {
            int p = Mathf.Max(1, playerCount);
            if (p == 1) return 0.38f;
            if (p == 2) return 0.69f;
            if (p == 3) return 1.00f;
            return Mathf.Clamp(1.00f + (p - 3) * 0.30f, 1.00f, 3.40f);
        }

        [HideFromIl2Cpp]
        internal static float ComputeEffectiveEnemyHpScale(int? overridePlayerCount = null)
        {
            int count = overridePlayerCount.HasValue ? Mathf.Max(1, overridePlayerCount.Value) : GetActiveSessionPlayerCount();
            float cfg = ZedNemesisPlugin.CfgGlobalHpScale != null
                ? Mathf.Clamp(ZedNemesisPlugin.CfgGlobalHpScale.Value, 0.25f, 5.0f)
                : 1.0f;
            return Mathf.Clamp(ComputePlayerCountHpFactor(count) * cfg, 0.15f, 5.0f);
        }

        [HideFromIl2Cpp]
        private bool SpawnEnemyNearPosition(GameController gc, HumanCharacterController player, string enemyId, Vector2 desiredPos, NemesisSquadInstance squad = null)
        {
            if (!NemesisCatalog.ById.TryGetValue(enemyId, out var def)) return false;

            Vector2 clearPos = FindClearPoint(desiredPos);
            SByte zLevel = ZedZone.Net.NetZLayers.LocalZLevel();
            float effectiveHpScale = ComputeEffectiveEnemyHpScale();

            if (def.IsHuman)
            {
                bool spawned = NemesisFactionAndGear.SpawnEliteHuman(
                    def, clearPos, zLevel,
                    effectiveHpScale,
                    ZedNemesisPlugin.CfgGlobalDamageScale.Value,
                    squad,
                    out _, out var humanUnit);
                if (spawned && humanUnit != null)
                {
                    try { gc.SonarWaveEffect(clearPos, 3.0f, 14f, 4f, 0.45f, 0.25f, true); } catch { }
                    return true;
                }
                return false;
            }

            var ctrl = SpawnNemesisMonsterInternal(def, clearPos, ZedZone.Net.NetZLayers.LocalZLevel(),
                effectiveHpScale, ZedNemesisPlugin.CfgGlobalDamageScale.Value);
            if (ctrl == null) return false;

            try { gc.SonarWaveEffect(clearPos, 3.2f, 16f, 4f, 0.5f, 0.30f, true); } catch { }
            return true;
        }

        [HideFromIl2Cpp]
        internal static NemesisUnitController SpawnIronWarHoundAt(Vector2 desiredPos, float hpScale, float dmgScale)
        {
            NemesisAudioSynth.EnsureInitialized();
            if (!NemesisAssets.EnsureLoaded(ZedNemesisPlugin.ModDirectory)) return null;
            if (!NemesisCatalog.ById.TryGetValue(NemesisCatalog.ID_IRON_WAR_HOUND, out var def) || def == null)
                return null;
            Vector2 clearPos = FindClearPoint(desiredPos);
            return SpawnNemesisMonsterInternal(def, clearPos, ZedZone.Net.NetZLayers.LocalZLevel(), hpScale, dmgScale);
        }

        [HideFromIl2Cpp]
        private static NemesisUnitController SpawnNemesisMonsterInternal(
            NemesisEnemyDef def,
            Vector2 clearPos,
            SByte zLevel,
            float hpScale,
            float dmgScale)
        {
            var mm = MonsterManager.instance;
            var igc = InGameController.instance;
            if (mm == null || igc == null || def == null) return null;

            MonsterAttr baseAttr = MonsterManager.GetOrdinaryInfectedAttr();
            if (baseAttr == null && mm.monsterAttrs != null && mm.monsterAttrs.Count > 0)
            {
                baseAttr = mm.monsterAttrs[0];
            }
            if (baseAttr == null)
            {
                ZedNemesisPlugin.LogSource?.LogError("[ZedNemesis] Cannot find base MonsterAttr from MonsterManager.");
                return null;
            }

            BasicCharacterController bcc = null;
            NemesisPatches.SuppressNuclearMutationOnSpawn = true;
            try
            {
                bcc = igc.CreateMonster(baseAttr, new Vector3(clearPos.x, clearPos.y, 0f), zLevel, true);
            }
            finally
            {
                NemesisPatches.SuppressNuclearMutationOnSpawn = false;
            }
            var zc = bcc != null ? bcc.TryCast<ZombieController>() : null;
            if (zc == null)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] CreateMonster returned non-ZombieController or null.");
                return null;
            }

            var ctrl = zc.gameObject.GetComponent<NemesisUnitController>() ?? zc.gameObject.AddComponent<NemesisUnitController>();
            ctrl.Bind(zc, def, hpScale, dmgScale);
            return ctrl;
        }

        [HideFromIl2Cpp]
        private static Vector2 FindClearPoint(Vector2 pos)
        {
            Vector2[] candidates =
            {
                pos,
                pos + new Vector2(2f, 0f),
                pos + new Vector2(-2f, 0f),
                pos + new Vector2(0f, 2f),
                pos + new Vector2(0f, -2f),
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                try
                {
                    var cols = Physics2D.OverlapCircleAll(candidates[i], 0.9f);
                    bool blocked = false;
                    if (cols != null)
                    {
                        for (int k = 0; k < cols.Length; k++)
                        {
                            var c = cols[k];
                            if (c == null || c.isTrigger) continue;
                            if (c.GetComponentInParent<TerrainObject>() != null || c.GetComponentInParent<BasicVehicle>() != null)
                            {
                                blocked = true;
                                break;
                            }
                        }
                    }
                    if (!blocked) return candidates[i];
                }
                catch { return candidates[i]; }
            }
            return pos;
        }

        [HideFromIl2Cpp]
        internal static void ShowAlertToast(string msg, bool chime)
        {
            try { SystemNotificationPanel.ShowNotificationSafe(msg, chime); } catch { }
            ZedNemesisPlugin.LogSource?.LogInfo(msg);
        }

        [HideFromIl2Cpp]
        internal void ShowBannerToast(string msg, float duration = 4.5f)
        {
            try { SystemNotificationPanel.ShowNotificationSafe(msg, true); } catch { }
            ZedNemesisPlugin.LogSource?.LogInfo(msg);
        }

        // =====================================================================
        // IMGUI Tactical Panel (F7), Wanted HUD & Offscreen Gunship Pointer ONLY!
        // =====================================================================
        public void OnGUI()
        {
            bool hasWanted = NemesisFactionDiplomacy.WantedStars > 0 && NemesisFactionDiplomacy.IsIronOrderEnabled;
            bool needEncounterPointer = !IsPanelOpen && NemesisBossDirector.IsEncounterActive;
            if (!IsPanelOpen && !hasWanted && !needEncounterPointer) return;

            EnsureGuiStyles();
            if (!_stylesReady) return;

            if (hasWanted)
            {
                NemesisFactionDiplomacy.DrawWantedHud(_cachedFont);
            }

            if (needEncounterPointer)
            {
                NemesisBossDirector.DrawOffscreenGunshipIndicatorIfNeeded(_cachedFont);
            }

            if (IsPanelOpen)
            {
                DrawTacticalSpawnerPanel();
            }
        }

        [HideFromIl2Cpp]
        private void DrawTacticalSpawnerPanel()
        {
            if (!NemesisAssets.IsLoaded) NemesisAssets.EnsureLoaded(ZedNemesisPlugin.ModDirectory);
            EnsureCodexIconStyles();

            float w = 700f;
            float h = 728f;
            float x = 22f;
            float y = Mathf.Max(10f, (Screen.height - h) * 0.45f);
            LastPanelGuiRect = new Rect(x, y, w, h);

            GUI.Box(LastPanelGuiRect, "", _stylePanel);
            GUI.Box(new Rect(x + 1f, y + 1f, w - 2f, 28f), "", _styleHeader);
            GUI.Box(new Rect(x + 1f, y + 1f, 4f, 28f), "", _styleAmberBar);
            GUI.Box(new Rect(x + 12f, y + 4f, w - 74f, 22f),
                "铁幕基地与反机甲强敌战术台 v0.4.0 (活态三阵营 · GTA通缉 · 3D探照灯)", _styleTitle);

            if (GUI.Button(new Rect(x + w - 52f, y + 4f, 42f, 22f), "关闭", _styleBtn))
            {
                BlockClickUntil = Time.unscaledTime + 0.25f;
                SetPanelOpen(false);
                return;
            }

            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            int day = NemesisZoneSpawner.GetCurrentSurvivalDay(gc);
            int island = NemesisZoneSpawner.IsSecondIsland(gc) ? 2 : 1;
            Vector2 pPos = (player != null)
                ? ((player.isDriving && player.drivingVehicle != null) ? (Vector2)player.drivingVehicle.transform.position : (Vector2)player.transform.position)
                : Vector2.zero;
            ChunkType ct = ChunkType.Field;
            int danger = (gc != null && player != null) ? NemesisZoneSpawner.ClassifyZoneDanger(gc, pPos, out ct) : 0;
            string zoneLabel = NemesisZoneSpawner.FormatZoneStatusLabel(danger, ct);
            bool wildOn = ZedNemesisPlugin.CfgEnableWildEncounters != null && ZedNemesisPlugin.CfgEnableWildEncounters.Value;
            string wildStatusTag = wildOn ? "自动刷新:开" : "自动刷新:关";
            int activePlayers = GetActiveSessionPlayerCount();
            int effHpPct = Mathf.RoundToInt(ComputeEffectiveEnemyHpScale(activePlayers) * 100f);

            GUI.Box(new Rect(x + 12f, y + 32f, w - 24f, 20f),
                $"第 {day} 天(第{island}岛) | {zoneLabel} | {wildStatusTag} | 联机:{activePlayers}人(血量{effHpPct}%) | 在场:{NemesisHumanUnit.LiveHumans.Count}人/{NemesisUnitController.LiveUnits.Count}异形",
                _styleSub);

            // Squad & Skirmish quick-deploy bar
            float sqY = y + 54f;
            float sqW = (w - 39f) / 4f;
            if (GUI.Button(new Rect(x + 12f, sqY, sqW, 24f), "钢铁正规军小队", _styleBtn))
            {
                BlockClickUntil = Time.unscaledTime + 0.18f;
                if (gc != null && player != null) SpawnFactionSquadNearPlayer(gc, player, NemesisFaction.IronOrder, 2);
            }
            if (GUI.Button(new Rect(x + 17f + sqW, sqY, sqW, 24f), "黑曜雇佣兵小队", _styleBtn))
            {
                BlockClickUntil = Time.unscaledTime + 0.18f;
                if (gc != null && player != null) SpawnFactionSquadNearPlayer(gc, player, NemesisFaction.ObsidianMercs, 2);
            }
            if (GUI.Button(new Rect(x + 22f + sqW * 2f, sqY, sqW, 24f), "疯狗掠夺者小队", _styleBtn))
            {
                BlockClickUntil = Time.unscaledTime + 0.18f;
                if (gc != null && player != null) SpawnFactionSquadNearPlayer(gc, player, NemesisFaction.MadDogRaiders, 2);
            }
            if (GUI.Button(new Rect(x + 27f + sqW * 3f, sqY, sqW, 24f), "进化异形兽群", _styleBtn))
            {
                BlockClickUntil = Time.unscaledTime + 0.18f;
                if (gc != null && player != null) SpawnFactionSquadNearPlayer(gc, player, NemesisFaction.BiotechMutants, 3);
            }

            float skY = sqY + 28f;
            float skW = (w - 34f) / 3f;
            if (GUI.Button(new Rect(x + 12f, skY, skW, 24f), "双阵营遭遇战", _styleBtnAccent))
            {
                BlockClickUntil = Time.unscaledTime + 0.18f;
                if (gc != null && player != null) SpawnMultiFactionSkirmish(gc, player, false);
            }
            if (GUI.Button(new Rect(x + 17f + skW, skY, skW, 24f), "四方势力大混战", _styleBtnAccent))
            {
                BlockClickUntil = Time.unscaledTime + 0.18f;
                if (gc != null && player != null) SpawnMultiFactionSkirmish(gc, player, true);
            }
            if (GUI.Button(new Rect(x + 22f + skW * 2f, skY, skW, 24f), "一键清理战场强敌", _styleBtn))
            {
                BlockClickUntil = Time.unscaledTime + 0.18f;
                NemesisUnitController.ClearAllLive();
                NemesisHumanUnit.ClearAll();
                NemesisSquadDirector.ClearAll();
                NemesisCombatEffects.ClearAll();
                NemesisFactionDiplomacy.AbortActiveRaidForDebugClear();
                ShowAlertToast("【战术指挥台】已清理当前战场全部敌对小队、异形及战地特效。", false);
            }

            // Iron Order Base Test & Map Focus Strip
            float baseY = skY + 28f;
            string siteInfo = NemesisIronCitadel.GetHudStatusLine(pPos);
            GUI.Box(new Rect(x + 12f, baseY, w - 24f, 18f), siteInfo, _styleSub);
            float baseBtnY = baseY + 20f;
            float baseBtnW = (w - 30f) / 2f;
            if (GUI.Button(new Rect(x + 12f, baseBtnY, baseBtnW, 24f), "就近生成测试 1x1 钢铁前哨", _styleBtnAccent))
            {
                BlockClickUntil = Time.unscaledTime + 0.18f;
                if (player != null)
                {
                    NemesisIronCitadel.TryPlanTestOutpostNearPlayer(player, out string baseMsg);
                    ShowAlertToast("【基地控制台】" + baseMsg, true);
                }
            }
            if (GUI.Button(new Rect(x + 18f + baseBtnW, baseBtnY, baseBtnW, 24f), "大地图聚焦最近钢铁基地 (按M查看)", _styleBtn))
            {
                BlockClickUntil = Time.unscaledTime + 0.18f;
                if (player != null)
                {
                    NemesisIronCitadel.TryFocusNearestSiteOnMap(pPos, out string focusMsg);
                    ShowAlertToast("【基地坐标】" + focusMsg, false);
                }
            }

            // v0.4.0 Living Ecology, Progressive Raider Director & GTA Wanted Quick Controls
            float raidInfoY = baseBtnY + 28f;
            GUI.Box(new Rect(x + 12f, raidInfoY, w - 24f, 18f),
                NemesisFactionDiplomacy.GetRaiderDirectorHudLine(gc), _styleSub);
            float ecoBtnY = raidInfoY + 20f;
            float ecoW = (w - 39f) / 4f;
            if (GUI.Button(new Rect(x + 12f, ecoBtnY, ecoW, 24f), "城区铁幕巡逻(可交易)", _styleBtn))
            {
                BlockClickUntil = Time.unscaledTime + 0.18f;
                if (gc != null && player != null) NemesisFactionDiplomacy.TriggerCityIronOrderPatrol(gc, player, this, false);
            }
            if (GUI.Button(new Rect(x + 17f + ecoW, ecoBtnY, ecoW, 24f),
                $"疯狗抄家 Lv.{NemesisFactionDiplomacy.RaidThreatLevel}", _styleBtnAccent))
            {
                BlockClickUntil = Time.unscaledTime + 0.18f;
                if (gc != null && player != null) NemesisFactionDiplomacy.TriggerMadDogHomeRaid(gc, player, this, true);
            }
            if (GUI.Button(new Rect(x + 22f + ecoW * 2f, ecoBtnY, ecoW, 24f), "+1通缉星", _styleBtnAccent))
            {
                BlockClickUntil = Time.unscaledTime + 0.18f;
                NemesisFactionDiplomacy.DebugAddWantedStar();
            }
            if (GUI.Button(new Rect(x + 27f + ecoW * 3f, ecoBtnY, ecoW, 24f), "清空通缉", _styleBtn))
            {
                BlockClickUntil = Time.unscaledTime + 0.18f;
                NemesisFactionDiplomacy.ClearWantedStars(false);
            }

            // 2-Column Compact Roster for all 17 roles (9 rows)
            float gridTop = ecoBtnY + 28f;
            float colW = (w - 32f) / 2f;
            float cardH = 44f;
            float gapY = 2f;

            for (int i = 0; i < NemesisCatalog.AllDefs.Length; i++)
            {
                var def = NemesisCatalog.AllDefs[i];
                int col = i % 2;
                int row = i / 2;
                float cx = x + 12f + col * (colW + 8f);
                float cy = gridTop + row * (cardH + gapY);

                bool selected = (i == _selectedIndex);
                Rect cardR = new Rect(cx, cy, colW, cardH);
                GUI.Box(cardR, "", selected ? _styleCardSel : _styleCard);

                GUIStyle facBar = _factionBarStyles.TryGetValue(def.Faction, out var fb) ? fb : _styleAmberBar;
                GUI.Box(new Rect(cardR.x + 1f, cardR.y + 1f, 3f, cardR.height - 2f), "", facBar);

                if (_codexIconStyles.TryGetValue(def.Id, out var iconStyle))
                {
                    GUI.Box(new Rect(cardR.x + 6f, cardR.y + 4f, 36f, 36f), "", iconStyle);
                }
                else if (_factionCardIconStyles.TryGetValue(def.Faction, out var fIcon))
                {
                    GUI.Box(new Rect(cardR.x + 6f, cardR.y + 4f, 36f, 36f), "", fIcon);
                }

                string kindTag = def.Kind == NemesisKind.IronCommanderBoss ? "BOSS"
                    : (def.Kind == NemesisKind.IronWarHound ? "军犬" : (def.IsHuman ? "人类" : "异形"));
                GUI.Box(new Rect(cardR.x + 48f, cardR.y + 2f, colW - 110f, 17f),
                    $"{def.ShortNameCn} [{kindTag}] HP:{def.BaseHp:F0}", _styleTitle);
                GUI.Box(new Rect(cardR.x + 48f, cardR.y + 20f, colW - 110f, 21f),
                    $"{def.FactionCn} | {def.TacticalHintCn}", _styleBody);

                if (GUI.Button(new Rect(cardR.x + cardR.width - 58f, cardR.y + 6f, 52f, 32f), "空降x1", _styleBtnAccent))
                {
                    BlockClickUntil = Time.unscaledTime + 0.18f;
                    _selectedIndex = i;
                    if (gc != null && player != null) SpawnSingleAroundPlayer(gc, player, def.Id, 1);
                }
            }

            // Trade Hall Quick Access Row (Phase 1 Multi-Faction UI)
            float tradeY = y + h - 84f;
            float tw = (w - 30f) / 2f;
            if (GUI.Button(new Rect(x + 12f, tradeY, tw, 24f), "打开钢铁秩序军需大厅 (声望/悬赏/服务)", _styleBtnAccent))
            {
                SetPanelOpen(false);
                BlockClickUntil = 0f;
                NemesisTradeHallUI.OpenForFaction(NemesisFaction.IronOrder, null);
                return;
            }
            if (GUI.Button(new Rect(x + 18f + tw, tradeY, tw, 24f), "打开黑曜雇佣兵交易大厅 (破冰/军火/情报)", _styleBtn))
            {
                SetPanelOpen(false);
                BlockClickUntil = 0f;
                NemesisTradeHallUI.OpenForFaction(NemesisFaction.ObsidianMercs, null);
                return;
            }

            // Bottom Footer Config Bar (Row 1 + Row 2)
            float footY1 = y + h - 56f;
            float footY2 = y + h - 30f;
            float fw = (w - 30f) / 2f;
            string wildTxt = wildOn ? "自动野外刷新: 已开启 (点此关闭)" : "自动野外刷新: 已关闭·仅手动刷怪 (点此开启)";
            if (GUI.Button(new Rect(x + 12f, footY1, fw, 22f), wildTxt, _styleBtn))
            {
                BlockClickUntil = Time.unscaledTime + 0.18f;
                if (ZedNemesisPlugin.CfgEnableWildEncounters != null)
                {
                    ZedNemesisPlugin.CfgEnableWildEncounters.Value = !wildOn;
                    NemesisZoneSpawner.ResetTimers();
                }
            }

            int minDay = ZedNemesisPlugin.CfgMinWildSpawnDay.Value;
            string gateTxt = minDay > 1
                ? $"前 {minDay - 1} 天新手期禁刷: 开启 (点此切第1天)"
                : "前 4 天新手期禁刷: 已关闭 (点此恢复第5天)";
            if (GUI.Button(new Rect(x + 18f + fw, footY1, fw, 22f), gateTxt, _styleBtn))
            {
                BlockClickUntil = Time.unscaledTime + 0.18f;
                ZedNemesisPlugin.CfgMinWildSpawnDay.Value = (minDay > 1) ? 1 : 5;
            }

            bool rebalOn = ZedNemesisPlugin.CfgRebalanceVanillaHumanCombat != null && ZedNemesisPlugin.CfgRebalanceVanillaHumanCombat.Value;
            float hpMult = ZedNemesisPlugin.CfgVanillaHumanHpMultiplier != null ? ZedNemesisPlugin.CfgVanillaHumanHpMultiplier.Value : 3.2f;
            float dmgMult = ZedNemesisPlugin.CfgVanillaHumanDamageMultiplier != null ? ZedNemesisPlugin.CfgVanillaHumanDamageMultiplier.Value : 0.45f;
            string rebalTxt = rebalOn
                ? $"原版敌对人类去秒杀平衡: 已开启 (耐打×{hpMult:F1} / 伤×{dmgMult:F2})"
                : "原版敌对人类去秒杀平衡: 已关闭 (点此开启)";
            if (GUI.Button(new Rect(x + 12f, footY2, fw, 22f), rebalTxt, _styleBtn))
            {
                BlockClickUntil = Time.unscaledTime + 0.18f;
                if (ZedNemesisPlugin.CfgRebalanceVanillaHumanCombat != null)
                {
                    ZedNemesisPlugin.CfgRebalanceVanillaHumanCombat.Value = !rebalOn;
                }
            }

            float dmgVal = ZedNemesisPlugin.CfgGlobalDamageScale != null ? ZedNemesisPlugin.CfgGlobalDamageScale.Value : 1.0f;
            string tierLbl = dmgVal < 0.85f ? "轻松演练×0.70" : (dmgVal > 1.15f ? "高压硬核×1.35" : "标准战术×1.00");
            if (GUI.Button(new Rect(x + 18f + fw, footY2, fw, 22f), $"强敌总火力档位: {tierLbl} (点击切换)", _styleBtn))
            {
                BlockClickUntil = Time.unscaledTime + 0.18f;
                if (ZedNemesisPlugin.CfgGlobalDamageScale != null)
                {
                    if (dmgVal < 0.85f) ZedNemesisPlugin.CfgGlobalDamageScale.Value = 1.00f;
                    else if (dmgVal <= 1.15f) ZedNemesisPlugin.CfgGlobalDamageScale.Value = 1.35f;
                    else ZedNemesisPlugin.CfgGlobalDamageScale.Value = 0.70f;
                }
            }
        }

        [HideFromIl2Cpp]
        private void EnsureGuiStyles()
        {
            if (_stylesReady) return;
            try
            {
                if (_cachedFont == null)
                {
                    try { _cachedFont = ToolSelectPanel.GetFont(); } catch { }
                    if (_cachedFont == null) _cachedFont = GUI.skin.font;
                }

                _texBgDark = MakeBorderedTex(64, 28, new Color(0.075f, 0.075f, 0.078f, 0.96f), new Color(0.20f, 0.20f, 0.21f, 1f));
                _texCardBg = MakeBorderedTex(64, 28, new Color(0.105f, 0.11f, 0.12f, 0.96f), new Color(0.22f, 0.23f, 0.25f, 1f));
                _texCardSelected = MakeBorderedTex(64, 28, new Color(0.15f, 0.12f, 0.09f, 0.98f), new Color(0.85f, 0.50f, 0.16f, 1f));
                _texHeaderBar = MakeSolidTex(16, 16, new Color(0.115f, 0.115f, 0.12f, 1f));
                _texAmberAccent = MakeSolidTex(16, 16, new Color(0.85f, 0.50f, 0.16f, 1f));
                _texBtnNormal = MakeBorderedTex(64, 28, new Color(0.14f, 0.145f, 0.155f, 0.98f), new Color(0.30f, 0.31f, 0.34f, 1f));
                _texBtnHover = MakeBorderedTex(64, 28, new Color(0.85f, 0.50f, 0.16f, 1f), new Color(0.95f, 0.70f, 0.30f, 1f));

                _stylePanel = MakeBoxStyle(_texBgDark);
                _styleCard = MakeBoxStyle(_texCardBg);
                _styleCardSel = MakeBoxStyle(_texCardSelected);
                _styleHeader = MakeBoxStyle(_texHeaderBar);
                _styleAmberBar = MakeBoxStyle(_texAmberAccent);

                _styleBtn = new GUIStyle(GUI.skin.button);
                if (_cachedFont != null) _styleBtn.font = _cachedFont;
                _styleBtn.fontSize = 11;
                _styleBtn.alignment = TextAnchor.MiddleCenter;
                _styleBtn.normal.background = _texBtnNormal;
                _styleBtn.hover.background = _texBtnHover;
                _styleBtn.normal.textColor = new Color(0.92f, 0.93f, 0.95f, 1f);
                _styleBtn.hover.textColor = new Color(0.08f, 0.08f, 0.08f, 1f);

                _styleBtnAccent = new GUIStyle(GUI.skin.button);
                if (_cachedFont != null) _styleBtnAccent.font = _cachedFont;
                _styleBtnAccent.fontSize = 11;
                _styleBtnAccent.alignment = TextAnchor.MiddleCenter;
                _styleBtnAccent.normal.background = _texAmberAccent;
                _styleBtnAccent.hover.background = _texBtnHover;
                _styleBtnAccent.normal.textColor = new Color(0.08f, 0.08f, 0.08f, 1f);
                _styleBtnAccent.hover.textColor = Color.black;

                _styleTitle = MakeLabelStyle(12, new Color(0.96f, 0.76f, 0.36f, 1f));
                _styleBody = MakeLabelStyle(11, new Color(0.90f, 0.92f, 0.95f, 1f));
                _styleSub = MakeLabelStyle(10, new Color(0.72f, 0.80f, 0.78f, 1f));

                foreach (NemesisFaction fac in Enum.GetValues(typeof(NemesisFaction)))
                {
                    Color fc = NemesisCatalog.GetFactionBadgeColor(fac);
                    Texture2D fBar = MakeSolidTex(16, 16, fc);
                    Texture2D fIcon = MakeBorderedTex(38, 38, new Color(fc.r * 0.28f, fc.g * 0.28f, fc.b * 0.28f, 0.96f), fc);
                    _factionTex[fac] = fBar;
                    _factionBarStyles[fac] = MakeBoxStyle(fBar);
                    _factionCardIconStyles[fac] = MakeBoxStyle(fIcon);
                }

                EnsureCodexIconStyles();

                _stylesReady = true;
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] GUI style init error: " + ex.Message);
            }
        }

        [HideFromIl2Cpp]
        private void EnsureCodexIconStyles()
        {
            if (_codexIconStyles.Count > 0 && _codexIconStyles.Count >= NemesisAssets.CodexTextures.Count) return;
            foreach (var kv in NemesisAssets.CodexTextures)
            {
                if (kv.Value != null && !_codexIconStyles.ContainsKey(kv.Key))
                {
                    var st = new GUIStyle(GUI.skin.label);
                    st.normal.background = kv.Value;
                    _codexIconStyles[kv.Key] = st;
                }
            }
            foreach (var kv in NemesisAssets.Bundles)
            {
                if (kv.Value.CodexTexture != null && !_codexIconStyles.ContainsKey(kv.Key))
                {
                    var st = new GUIStyle(GUI.skin.label);
                    st.normal.background = kv.Value.CodexTexture;
                    _codexIconStyles[kv.Key] = st;
                }
            }
        }

        [HideFromIl2Cpp]
        private static GUIStyle MakeBoxStyle(Texture2D bg)
        {
            var s = new GUIStyle(GUI.skin.box);
            s.normal.background = bg;
            return s;
        }

        [HideFromIl2Cpp]
        private GUIStyle MakeLabelStyle(int size, Color col)
        {
            var s = new GUIStyle(GUI.skin.label);
            if (_cachedFont != null) s.font = _cachedFont;
            s.fontSize = size;
            s.alignment = TextAnchor.MiddleLeft;
            s.normal.textColor = col;
            return s;
        }

        [HideFromIl2Cpp]
        private static Texture2D MakeSolidTex(int w, int h, Color c)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            var cols = new Color[w * h];
            for (int i = 0; i < cols.Length; i++) cols[i] = c;
            tex.SetPixels(cols);
            tex.Apply(false, false);
            return tex;
        }

        [HideFromIl2Cpp]
        private static Texture2D MakeBorderedTex(int w, int h, Color fill, Color border)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            var cols = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool b = (x == 0 || x == w - 1 || y == 0 || y == h - 1);
                    cols[y * w + x] = b ? border : fill;
                }
            }
            tex.SetPixels(cols);
            tex.Apply(false, false);
            return tex;
        }
    }
}
