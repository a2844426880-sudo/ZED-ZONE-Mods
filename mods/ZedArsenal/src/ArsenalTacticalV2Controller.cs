using System;
using System.Collections.Generic;
using System.Globalization;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

namespace ZedArsenal
{
    /// <summary>
    /// 《ZedArsenal v2.0.0》Stage 1C 战术配件功能与全系视效控制中枢：
    /// 1) 下挂武器与刺刀单键二合一（M203 40mm 抛物线榴弹、Masterkey 3 发破门霰弹、M9 近身突刺流血硬直；空膛同键手动装填，绝不自动装弹防超模，且主枪扫射绝不误扣下挂武器自身耐久）；
    /// 2) 多倍率光学瞄具实景切倍（Vudu 1-4-10X、Razor 1-6X、EXPS3+G33 1-3X）；
    /// 3) 智能测距标定红点激光测距线、有效射程色标与三款老倍镜特征增强；
    /// 4) 可见折叠枪托（SIG MCX & PT-1）：持枪快捷键或背包选项一键收折，视觉贴匣、移速提升且显著减轻近墙压枪卡枪；
    /// 5) 32 款老配件视效神技（消焰压火/防烫散热/余烟不降穿甲/火焰猪喷舌/V 字侧排气浪/磁轨电弧环/全收束喉管提速穿甲/两脚架 0.4s 自动架枪/Perst-4 致盲硬直/PRS 首两发稳射/UBR 省耐/液压托泄压阻尼）；
    /// 6) 屏幕右下角轻量暗黑琥珀战术微 HUD（纯原生 Overlay 无阻挡、随面板自动隐退）。
    /// </summary>
    internal static class ArsenalTacticalV2Controller
    {
        private const string PROP_UB_AMMO = "ZA_UB_AMMO";
        private const string PROP_STOCK_FOLDED = "ZA_STOCK_FOLDED";
        private const string PROP_SCOPE_ZOOM_IDX = "ZA_SCOPE_ZOOM_IDX";
        private const float DEFAULT_PART_MAX_SHOTS = 1800f;

        private const int VANILLA_AMMO_12G_ID = 100;
        private const int VANILLA_AMMO_40MM_ID = 120;
        private const int VANILLA_CHINALAKEMK_ID = 485;
        private const int VANILLA_GRENADE_ID = 600;
        private const int BUFF_BLEED_ID = 32;
        private const int BUFF_INJURED_SLOW_ID = 43;

        private const int M203_MAX_AMMO = 1;
        private const float M203_RELOAD_SECS = 1.80f;
        private const float M203_SHOT_DUR_COST = 25f;

        private const int MASTERKEY_MAX_AMMO = 3;
        private const float MASTERKEY_FIRE_INTERVAL = 0.52f;
        private const float MASTERKEY_SHELL_RELOAD_SECS = 0.58f;
        private const float MASTERKEY_SHOT_DUR_COST = 12f;

        private const float BAYONET_COOLDOWN = 0.85f;
        private const float BAYONET_ENERGY_COST = 9f;
        private const float BAYONET_RANGE = 2.35f;
        private const float BAYONET_HALF_ANGLE_DEG = 42f;
        private const float BAYONET_DAMAGE = 240f;
        private const float BAYONET_DUR_COST = 10f;

        private enum UbReloadKind
        {
            None = 0,
            M203Single = 1,
            MasterkeyShell = 2
        }

        private sealed class UbReloadState
        {
            public IntPtr WeaponPtr;
            public ItemData WeaponData;
            public int PartId;
            public UbReloadKind Kind;
            public float Elapsed;
            public float Duration;
        }

        private sealed class ActiveUbGrenade
        {
            public GameObject Go;
            public Vector2 GroundPos;
            public Vector2 PrevGroundPos;
            public Vector2 Vel;
            public float DistanceTravelled;
            public float TargetDist;
            public float MaxArcHeight;
            public float Elapsed;
            public float MaxTime;
            public float SmokeAccum;
            public float BaseWz;
            public int Layer;
            public int SortLayerId;
            public int Order;
            public BasicCharacterController Shooter;
            public int ShooterStandVz;
            public sbyte ShooterZLevel;
            public bool VisualOnly;
            public IntPtr DirectHitCharPtr;
        }

        private sealed class FirePreSnapshot
        {
            public BasicRangedWeapon Weapon;
            public IntPtr WeaponPtr;
            public float PreGunTemp;
            public float PreDurability;
            public int UbPartId;
            public float PreUbShots;
            public int BarrelPartId;
            public int AimerPartId;
            public int StockPartId;
            public int GripOrUbId;
            public int PreFrame;
        }

        private struct ZoomStage
        {
            public string Label;
            public bool SniperView;
            public float Magnification;
            public float ViewSize;
            public float SightRangeMul;
            public float SightAngleMul;
        }

        private static readonly ZoomStage[] VuduZoomStages =
        {
            new ZoomStage { Label = "1X",  SniperView = false, Magnification = 1.0f, ViewSize = 0.72f, SightRangeMul = 1.00f, SightAngleMul = 1.08f },
            new ZoomStage { Label = "4X",  SniperView = true,  Magnification = 2.2f, ViewSize = 0.44f, SightRangeMul = 1.18f, SightAngleMul = 0.96f },
            new ZoomStage { Label = "10X", SniperView = true,  Magnification = 4.4f, ViewSize = 0.52f, SightRangeMul = 1.35f, SightAngleMul = 0.84f }
        };

        private static readonly ZoomStage[] RazorZoomStages =
        {
            new ZoomStage { Label = "1X", SniperView = false, Magnification = 1.0f, ViewSize = 0.72f, SightRangeMul = 1.00f, SightAngleMul = 1.08f },
            new ZoomStage { Label = "6X", SniperView = true,  Magnification = 3.0f, ViewSize = 0.46f, SightRangeMul = 1.24f, SightAngleMul = 0.90f }
        };

        private static readonly ZoomStage[] ExpsG33ZoomStages =
        {
            new ZoomStage { Label = "1X", SniperView = false, Magnification = 1.0f,  ViewSize = 0.72f, SightRangeMul = 1.00f, SightAngleMul = 1.06f },
            new ZoomStage { Label = "3X", SniperView = true,  Magnification = 1.85f, ViewSize = 0.42f, SightRangeMul = 1.14f, SightAngleMul = 0.98f }
        };

        private static readonly List<UnityEngine.Object> _pinnedAssets = new List<UnityEngine.Object>(8);
        private static Sprite _grenadeProjSprite;
        private static GameObject _cachedExplodePrefab;
        private static AudioClip _cachedM203FireClip;
        private static AudioClip _cachedM203ReloadClip;
        private static AudioClip _cachedM203FinishClip;
        private static bool _audioSearched;

        private static readonly List<ActiveUbGrenade> _activeGrenades = new List<ActiveUbGrenade>(8);
        private static readonly List<FirePreSnapshot> _fireStack = new List<FirePreSnapshot>(8);
        private static readonly Dictionary<IntPtr, float> _perstBlindCooldowns = new Dictionary<IntPtr, float>(32);
        private static readonly List<IntPtr> _tempPurgeKeys = new List<IntPtr>(16);

        private static UbReloadState _ubReload;
        private static float _masterkeyLastFireTime = -10f;
        private static float _bayonetLastSwingTime = -10f;
        private static float _lastScopeSwitchTime = -10f;
        private static float _lastStockToggleTime = -10f;

        // PRS 首两发 / 液压缓冲托 / 伺服陀螺连续计数
        private static IntPtr _burstTrackWeaponPtr;
        private static float _lastShotUnscaledTime = -10f;
        private static int _consecShotCount;

        // Harris 两脚架静止架枪状态（记录原始基准防止浮点累乘漂移）
        private static IntPtr _bipodWeaponPtr;
        private static float _bipodStillTime;
        private static bool _bipodDeployed;
        private static float _bipodBaseRecoil = 1f;
        private static float _bipodBaseAccuracy = 1f;

        // 测距标定红点射线对象与最新读数
        private static GameObject _rangefinderGo;
        private static LineRenderer _rangefinderLr;
        private static Material _rangefinderMat;
        private static float _rfLastDist = -1f;
        private static int _rfLastZone; // 0=none, 1=BEST, 2=FALLOFF, 3=OUT
        private static float _smartFcNearEnemyDist = -1f;

        // 背包右键菜单折叠按钮
        private static GameObject _foldMenuBtnGo;

        // 无阻挡战术微 HUD
        private static GameObject _hudCanvasGo;
        private static GameObject _hudBoxGo;
        private static Text _hudTitleText;
        private static Text _hudLine1Text;
        private static Text _hudLine2Text;
        private static Image _hudBarBgImg;
        private static RectTransform _hudBarFillRt;
        private static Image _hudBarFillImg;
        private static Font _cachedHudFont;
        private static int _hudLastBuildLang = -1;

        // ======================================================================
        // 1. 公共查询接口（供 ArsenalAttachmentsAndUnderbarrel 与 ZedArsenalPlugin 调用）
        // ======================================================================

        internal static bool IsWeaponStockFoldable(ItemData weaponData)
        {
            if (weaponData == null) return false;
            int stockId = GetVanillaSlotPartId(weaponData, GunPartType.Gunstock, out float shots);
            if (stockId <= 0 || shots <= 0f) return false;
            return IsCustomId(stockId, Phase2PilotContent.IdPartStockMcxFold)
                || IsCustomId(stockId, Phase2PilotContent.IdPartStockPt1Zenit);
        }

        internal static bool IsWeaponStockFolded(ItemData weaponData)
        {
            if (weaponData == null) return false;
            try
            {
                if (!IsWeaponStockFoldable(weaponData)) return false;
                return weaponData.GetProperty(PROP_STOCK_FOLDED) == "1";
            }
            catch { return false; }
        }

        internal static void ClearUnderbarrelAmmoProperties(ItemData weaponData)
        {
            if (weaponData == null) return;
            try { weaponData.SetProperty(PROP_UB_AMMO, ""); } catch { }
        }

        internal static void ReturnInstalledUnderbarrelAmmo(ItemData weaponData, Il2CppSystem.Collections.Generic.List<ItemData> disassembleList = null)
        {
            if (weaponData == null) return;
            int ubId = UnderbarrelSystem.GetInstalledUnderbarrelId(weaponData);
            if (ubId <= 0)
            {
                ClearUnderbarrelAmmoProperties(weaponData);
                return;
            }

            int count = GetStoredUnderbarrelAmmo(weaponData, ubId);
            ClearUnderbarrelAmmoProperties(weaponData);
            if (count <= 0) return;

            int ammoItemId = ResolveUnderbarrelAmmoItemId(ubId);
            if (ammoItemId <= 0) return;

            var im = ItemManager.instance;
            if (im == null) return;

            try
            {
                var ammoItem = Phase2PilotContent.CreateMintItem(im, ammoItemId, count);
                if (ammoItem == null) return;

                if (disassembleList != null)
                {
                    disassembleList.Add(ammoItem);
                    return;
                }

                var player = GameController.instance?.playerCharacter;
                if (player != null && TryGiveItemToPlayerOrDrop(player, ammoItem))
                {
                    return;
                }

                var gc = GameController.instance;
                if (gc != null && player != null)
                {
                    gc.DropItemByPlayer(ammoItem, (Vector2)player.transform.position, 0f, 0f, player.standVz, ZedZone.Net.NetZLayers.LocalZLevel());
                }
            }
            catch { }
        }

        internal static void AppendWeaponDetailString(ItemData weaponData, ref string detail)
        {
            if (weaponData == null) return;
            try
            {
                bool zh = LanguageRegistry.IsCurrentChinese();
                var sb = new System.Text.StringBuilder();

                int ubId = UnderbarrelSystem.GetInstalledUnderbarrelId(weaponData);
                if (ubId > 0)
                {
                    float ubShots = UnderbarrelSystem.GetInstalledUnderbarrelShots(weaponData, ubId);
                    if (IsCustomId(ubId, Phase2PilotContent.IdPartUbM203Gl))
                    {
                        int cur = GetStoredUnderbarrelAmmo(weaponData, ubId);
                        string st = ubShots <= 0f ? (zh ? "已损坏" : "Broken") : $"{cur}/{M203_MAX_AMMO}";
                        sb.Append(zh
                            ? $"\n  下挂 M203 榴弹：{st}（{GetHotkeyLabel(ZedArsenalPlugin.CfgUnderbarrelPrimaryKey?.Value ?? KeyCode.Mouse4)} 发射 / 空膛同键手装）"
                            : $"\n  M203 40mm GL: {st} ({GetHotkeyLabel(ZedArsenalPlugin.CfgUnderbarrelPrimaryKey?.Value ?? KeyCode.Mouse4)} fire/reload)");
                    }
                    else if (IsCustomId(ubId, Phase2PilotContent.IdPartUbMasterkey))
                    {
                        int cur = GetStoredUnderbarrelAmmo(weaponData, ubId);
                        string st = ubShots <= 0f ? (zh ? "已损坏" : "Broken") : $"{cur}/{MASTERKEY_MAX_AMMO}";
                        sb.Append(zh
                            ? $"\n  下挂 Masterkey 霰弹：{st}（{GetHotkeyLabel(ZedArsenalPlugin.CfgUnderbarrelPrimaryKey?.Value ?? KeyCode.Mouse4)} 发射 / 空膛逐发装填）"
                            : $"\n  Masterkey 12G: {st} ({GetHotkeyLabel(ZedArsenalPlugin.CfgUnderbarrelPrimaryKey?.Value ?? KeyCode.Mouse4)} fire/reload)");
                    }
                    else if (IsCustomId(ubId, Phase2PilotContent.IdPartUbM9Bayonet))
                    {
                        string st = ubShots <= 0f ? (zh ? "已卷刃损坏" : "Broken") : (zh ? "已挂枪口刺刀座（近战流血突刺）" : "Mounted on muzzle lug");
                        sb.Append(zh
                            ? $"\n  M9 战术刺刀：{st}（{GetHotkeyLabel(ZedArsenalPlugin.CfgUnderbarrelPrimaryKey?.Value ?? KeyCode.Mouse4)} 突刺）"
                            : $"\n  M9 Bayonet: {st} ({GetHotkeyLabel(ZedArsenalPlugin.CfgUnderbarrelPrimaryKey?.Value ?? KeyCode.Mouse4)} thrust)");
                    }
                }

                int aimId = GetVanillaSlotPartId(weaponData, GunPartType.Aimer, out float aimShots);
                if (aimId > 0 && aimShots > 0f && TryGetZoomStages(aimId, out var stages))
                {
                    int idx = GetStoredScopeZoomIndex(weaponData, stages.Length);
                    sb.Append(zh
                        ? $"\n  光学变倍档位：{stages[idx].Label}（按 [{GetHotkeyLabel(ZedArsenalPlugin.CfgScopeZoomCycleKey?.Value ?? KeyCode.V)}] 切倍）"
                        : $"\n  Optic Magnification: {stages[idx].Label} ([{GetHotkeyLabel(ZedArsenalPlugin.CfgScopeZoomCycleKey?.Value ?? KeyCode.V)}] cycle)");
                }
                else if (IsCustomId(aimId, Phase2PilotContent.IdPartOpticRangefinderDot) && aimShots > 0f)
                {
                    sb.Append(zh
                        ? "\n  智能激光测距红点：实时测距射线 + 射程毁伤分区提示"
                        : "\n  Rangefinder Dot: Live distance laser + effective range indicator");
                }

                if (IsWeaponStockFoldable(weaponData))
                {
                    bool folded = IsWeaponStockFolded(weaponData);
                    sb.Append(zh
                        ? $"\n  折叠枪托状态：{(folded ? "已折叠（+8% 移速 / 轻便贴墙，后坐散布微升）" : "已展开（满额精准与后坐控制）")}（按 [{GetHotkeyLabel(ZedArsenalPlugin.CfgStockFoldToggleKey?.Value ?? KeyCode.X)}] 切换）"
                        : $"\n  Folding Stock: {(folded ? "FOLDED (+8% move / CQB wall clearance)" : "EXTENDED (full stability)")} ([{GetHotkeyLabel(ZedArsenalPlugin.CfgStockFoldToggleKey?.Value ?? KeyCode.X)}] toggle)");
                }

                int wid = weaponData.itemId;
                if (IsCustomId(wid, Phase2PilotContent.IdGunIndGaussRail) || IsCustomId(wid, Phase2PilotContent.IdGunIndPlasmaPlx9))
                {
                    bool isUnsafe = ArsenalDynamicWeaponsV2Controller.IsWeaponUnsafeMode(weaponData);
                    try
                    {
                        var gc = GameController.instance;
                        var rwActive = gc?.playerCharacter?.rangedWeapon;
                        if (rwActive != null && rwActive.weaponData != null && rwActive.weaponData.Pointer == weaponData.Pointer &&
                            ArsenalDynamicWeaponsV2Controller.TryGetChargeHudSnapshot(rwActive, out var snap))
                        {
                            isUnsafe = snap.IsUnsafeMode;
                        }
                    }
                    catch { }
                    sb.Append(zh
                        ? $"\n  蓄力过载模式：{(isUnsafe ? "【UNSAFE 解禁】可充至 100% 毁灭强击，满蓄超过 0.80 秒必炸膛" : "【SAFE 锁定】安全封顶 75% 永不炸膛")}（点击右下角快慢机切换，按紧左键蓄力松手发射）"
                        : $"\n  Helldiver Charge Mode: {(isUnsafe ? "UNSAFE (100% overcharge unlocked — blows up after 0.80s at max)" : "SAFE (capped at 75%, zero overload risk)")} (Click HUD selector to toggle, hold LMB & release)");
                }
                else if (IsCustomId(wid, Phase2PilotContent.IdGunIndArcCannon))
                {
                    sb.Append(zh
                        ? "\n  磁暴链弧特性：命中后自动跃迁 3~4 个邻近目标并施加高压感电麻痹减速"
                        : "\n  Arc Chain System: Arcs across up to 4 nearby hostiles with lingering electrification");
                }
                else if (IsCustomId(wid, Phase2PilotContent.IdGunIndThermiteFlamer))
                {
                    sb.Append(zh
                        ? "\n  铝热熔岩特性：高温焰流持续灼烧并铺设暴雨不灭铝热火池（附带烈焰灼烧）"
                        : "\n  Thermite Projector: Ignites targets and leaves rain-proof thermite pools on impact");
                }
                else if (IsCustomId(wid, Phase2PilotContent.IdGunRpg7))
                {
                    sb.Append(zh
                        ? "\n  单发高爆破甲：装填/空筒实时切图；火箭击中引发 5 级穿透高爆破障并伴随猛烈背喷尾焰"
                        : "\n  PG-7V HEAT Rocket: Live loaded/empty tube visual; heavy backblast + armor-piercing blast");
                }
                else if (IsCustomId(wid, Phase2PilotContent.IdGunNtw20))
                {
                    sb.Append(zh
                        ? "\n  20mm 反器材高爆：5 级极限穿甲并带微型破片溅射（栓动拉栓节奏）"
                        : "\n  20x82mm Anti-Materiel: Level-5 armor penetration with high-explosive fragmentation burst");
                }
                else if (IsCustomId(wid, Phase2PilotContent.IdGunQbz191))
                {
                    sb.Append(zh
                        ? "\n  5.8×42mm 制式步枪：单发低散布与高效中距穿透；持续连射护木呈现真实渐进灼红发烫"
                        : "\n  5.8x42mm Assault Rifle: Crisp ballistics with dynamic progressive handguard heat glow");
                }
                else if (IsCustomId(wid, Phase2PilotContent.IdGunUmp45))
                {
                    sb.Append(zh
                        ? "\n  .45 ACP 重弹冲锋：支援单发 / 2连发点射 / 全自动快慢机切换（近中战低后坐高停止力）"
                        : "\n  .45 ACP Tactical SMG: Supports Semi / 2-Round Burst / Full-Auto selector");
                }
                else if (IsCustomId(wid, Phase2PilotContent.IdGunKsg12))
                {
                    sb.Append(zh
                        ? "\n  双管 14 发泵动：超高容弹量近战清场并完整吃满二代副手撸护木泵动机械音"
                        : "\n  Dual-Tube 14-Shell Pump: High-capacity 12G CQB sweeper with synchronized pump-action audio");
                }
                else if (IsCustomId(wid, Phase2PilotContent.IdGunKar98k))
                {
                    sb.Append(zh
                        ? "\n  经典 5 发内置弹仓栓动：每发后呈现完整副手抬栓拉机抛壳动效"
                        : "\n  5-Round Internal Bolt-Action: Classic precision rifle with full cycling bolt audio/anim");
                }

                if (sb.Length > 0)
                {
                    detail = (detail ?? "") + sb.ToString();
                }
            }
            catch { }
        }

        // ======================================================================
        // 2. 右键背包菜单【折叠 / 展开枪托】注入与清理
        // ======================================================================

        internal static void CleanupStockFoldMenuButton()
        {
            if (_foldMenuBtnGo != null)
            {
                try
                {
                    _foldMenuBtnGo.SetActive(false);
                    _foldMenuBtnGo.transform.SetParent(null, false);
                }
                catch { }
                UnityEngine.Object.Destroy(_foldMenuBtnGo);
                _foldMenuBtnGo = null;
            }
        }

        internal static void InjectStockFoldMenuButton(RectTransform targetRect, Il2CppSystem.Collections.Generic.List<Button> buttonList)
        {
            CleanupStockFoldMenuButton();
            try
            {
                var ui = ArsenalArmorModifyUI.ActiveOptionItemUI;
                var item = ui != null ? ui.itemdata : null;
                if (item == null || buttonList == null || buttonList.Count == 0) return;
                if (!IsWeaponStockFoldable(item)) return;

                var panel = ui.inventoryPanel;
                InventoryData srcInv = panel != null ? panel.inventoryData : null;
                if (srcInv != null && srcInv.isLocked) return;

                Button templateBtn = null;
                bool dangerous = false;
                for (int i = 0; i < buttonList.Count; i++)
                {
                    var b = buttonList[i];
                    if (b == null || !b.interactable) continue;
                    var t = b.GetComponentInChildren<Text>(true);
                    string txt = t != null ? (t.text ?? "").Trim() : "";
                    if (txt.Length == 0 || txt.Contains("---") || txt.Contains("丢弃") || txt.Contains("丟棄") || txt.Contains("Drop") || txt.Contains("拆") || txt.Contains("Disassemble"))
                        continue;
                    templateBtn = b;
                    break;
                }
                if (templateBtn == null)
                {
                    templateBtn = buttonList[0];
                    dangerous = true;
                }
                if (templateBtn == null) return;

                var btnGo = UnityEngine.Object.Instantiate(templateBtn.gameObject, templateBtn.transform.parent);
                btnGo.name = "ZA_FoldStockMenuBtn";
                btnGo.hideFlags = HideFlags.HideAndDontSave;
                btnGo.SetActive(true);
                _foldMenuBtnGo = btnGo;

                var cloneBtn = btnGo.GetComponent<Button>();
                if (cloneBtn == null)
                {
                    CleanupStockFoldMenuButton();
                    return;
                }
                cloneBtn.interactable = true;

                if (dangerous)
                {
                    var bgImg = cloneBtn.GetComponent<Image>();
                    if (bgImg != null) bgImg.color = Color.white;
                    var cb = cloneBtn.colors;
                    cb.normalColor = Color.white;
                    cb.highlightedColor = new Color(1.0f, 0.86f, 0.58f, 1.0f);
                    cb.pressedColor = new Color(0.86f, 0.65f, 0.30f, 1.0f);
                    cb.selectedColor = Color.white;
                    cb.colorMultiplier = 1f;
                    cloneBtn.colors = cb;
                }

                bool zh = LanguageRegistry.IsCurrentChinese();
                bool currentlyFolded = IsWeaponStockFolded(item);
                var labelComp = btnGo.GetComponentInChildren<Text>(true);
                if (labelComp != null)
                {
                    labelComp.text = currentlyFolded
                        ? (zh ? "展开枪托" : "Unfold Stock")
                        : (zh ? "折叠枪托" : "Fold Stock");
                    labelComp.color = new Color(0.98f, 0.82f, 0.38f, 1.00f);
                }

                ItemData capturedWeapon = item;
                cloneBtn.onClick = new Button.ButtonClickedEvent();
                cloneBtn.onClick.AddListener(DelegateSupport.ConvertDelegate<UnityEngine.Events.UnityAction>(new Action(() =>
                {
                    try { ButtonsPanel._instance?.ClosePanel(); } catch { }
                    ToggleWeaponStockFold(capturedWeapon, GameController.instance?.playerCharacter);
                })));

                int insertIdx = buttonList.Count;
                for (int i = 0; i < buttonList.Count; i++)
                {
                    var b = buttonList[i];
                    if (b == null) continue;
                    var t = b.GetComponentInChildren<Text>(true);
                    string txt = t != null ? (t.text ?? "") : "";
                    if (txt.Contains("改造") || txt.Contains("Modify") || txt.Contains("卸") || txt.Contains("Unload"))
                    {
                        insertIdx = i + 1;
                        break;
                    }
                }
                if (insertIdx == buttonList.Count)
                {
                    for (int i = 0; i < buttonList.Count; i++)
                    {
                        var b = buttonList[i];
                        if (b == null) continue;
                        var t = b.GetComponentInChildren<Text>(true);
                        string txt = t != null ? (t.text ?? "") : "";
                        if (txt.Contains("锁定") || txt.Contains("Lock") || txt.Contains("丢弃") || txt.Contains("丟棄") || txt.Contains("Drop"))
                        {
                            insertIdx = i;
                            break;
                        }
                    }
                }

                if (insertIdx < buttonList.Count)
                {
                    var anchor = buttonList[insertIdx];
                    int sibling = anchor != null ? anchor.transform.GetSiblingIndex() : -1;
                    buttonList.Insert(insertIdx, cloneBtn);
                    if (sibling >= 0) btnGo.transform.SetSiblingIndex(sibling);
                    else btnGo.transform.SetSiblingIndex(insertIdx);
                }
                else
                {
                    buttonList.Add(cloneBtn);
                    btnGo.transform.SetAsLastSibling();
                }
            }
            catch { CleanupStockFoldMenuButton(); }
        }

        // ======================================================================
        // 3. 武器属性聚合与属性初始化挂钩（光学变倍 / 折叠枪托 / 收束喉管 / 消焰压火）
        // ======================================================================

        internal static void OnAfterGunPartAggregate(ItemData weaponData, ref ItemAttr_GunPart.GunPartAggregate agg)
        {
            if (weaponData == null) return;
            try
            {
                int aimId = GetVanillaSlotPartId(weaponData, GunPartType.Aimer, out float aimShots);
                if (aimId > 0 && aimShots > 0f && TryGetZoomStages(aimId, out var stages))
                {
                    int idx = GetStoredScopeZoomIndex(weaponData, stages.Length);
                    var st = stages[idx];
                    agg.sniperScopeEffect = st.SniperView;
                    agg.sniperScopeMagnification = st.Magnification;
                    agg.sightRangeFloat = Mathf.Max(0.75f, agg.sightRangeFloat * st.SightRangeMul);
                    agg.sightAngleFloat = Mathf.Max(0.55f, agg.sightAngleFloat * st.SightAngleMul);
                }

                int stockId = GetVanillaSlotPartId(weaponData, GunPartType.Gunstock, out float stockShots);
                if (stockId > 0 && stockShots > 0f && IsWeaponStockFolded(weaponData))
                {
                    agg.accuracyFloat *= 1.18f;
                    agg.recoilIntensityFloat *= 1.15f;
                }
            }
            catch { }
        }

        internal static void OnAfterInitWeaponAttrs(BasicRangedWeapon weapon)
        {
            if (weapon == null || weapon.weaponData == null) return;
            try
            {
                var wd = weapon.weaponData;

                // 1) 变倍光学镜实景视图视野半径 & 倍率覆盖
                int aimId = GetVanillaSlotPartId(wd, GunPartType.Aimer, out float aimShots);
                if (aimId > 0 && aimShots > 0f && TryGetZoomStages(aimId, out var stages))
                {
                    int idx = GetStoredScopeZoomIndex(wd, stages.Length);
                    var st = stages[idx];
                    weapon.sniperScopeView = st.SniperView;
                    weapon.sniperScopeMagnification = st.Magnification;
                    weapon.sniperScopeViewSize = st.ViewSize;
                }

                // 2) 折叠枪托持枪移速加成
                if (IsWeaponStockFolded(wd))
                {
                    weapon.moveSpeedFloat = (weapon.moveSpeedFloat > 0.05f ? weapon.moveSpeedFloat : 1f) * 1.08f;
                }

                // 3) 刷新两脚架基线记录
                if (weapon.Pointer == _bipodWeaponPtr)
                {
                    _bipodDeployed = false;
                    _bipodStillTime = 0f;
                    _bipodBaseRecoil = weapon.recoilIntensityFloat;
                    _bipodBaseAccuracy = weapon.accuracyFloat;
                }

                // 4) Perst-4 增强下挂激光指示点质感
                if (weapon.laserGO != null)
                {
                    var lpe = weapon.laserGO.GetComponent<LaserPointerEffect>();
                    if (lpe != null && lpe.endPointSpriteRenderer != null)
                    {
                        lpe.endPointSpriteRenderer.transform.localScale = new Vector3(1.25f, 1.25f, 1f);
                    }
                }
            }
            catch { }
        }

        // ======================================================================
        // 4. 开火前后 & 子弹生成挂钩（主枪不耗下挂武器耐久 + 32 老配件视效神技）
        // ======================================================================

        internal static void OnBeforeFire(BasicRangedWeapon weapon)
        {
            if (weapon == null || weapon.weaponData == null)
            {
                _fireStack.Add(null);
                return;
            }
            var wd = weapon.weaponData;
            int ubId = UnderbarrelSystem.GetInstalledUnderbarrelId(wd);
            float ubShots = ubId > 0 ? UnderbarrelSystem.GetInstalledUnderbarrelShots(wd, ubId) : 0f;
            float preTemp = 0f;
            try { preTemp = BasicRangedWeapon.GetGunTemperature(wd); } catch { }

            int aimId = GetVanillaSlotPartId(wd, GunPartType.Aimer, out float aimShots);
            int barrelId = GetVanillaSlotPartId(wd, GunPartType.Barrel, out float barrelShots);
            int stockId = GetVanillaSlotPartId(wd, GunPartType.Gunstock, out float stockShots);

            _fireStack.Add(new FirePreSnapshot
            {
                Weapon = weapon,
                WeaponPtr = weapon.Pointer,
                PreGunTemp = preTemp,
                PreDurability = wd.durability,
                UbPartId = ubId,
                PreUbShots = ubShots,
                BarrelPartId = barrelShots > 0f ? barrelId : 0,
                AimerPartId = aimShots > 0f ? aimId : 0,
                StockPartId = stockShots > 0f ? stockId : 0,
                GripOrUbId = ubShots > 0f ? ubId : 0,
                PreFrame = weapon.fireFrameFlag
            });

            // PRS 首两发超稳机制：距上一发停火 >= 1.1s 复位连射计数，前 2 发微幅收紧散布
            if (IsCustomId(stockShots > 0f ? stockId : 0, Phase2PilotContent.IdPartStockPrs))
            {
                float now = Time.unscaledTime;
                if (weapon.Pointer != _burstTrackWeaponPtr || now - _lastShotUnscaledTime >= 1.10f)
                {
                    _burstTrackWeaponPtr = weapon.Pointer;
                    _consecShotCount = 0;
                }
                if (_consecShotCount < 2)
                {
                    weapon.accuracyFloat *= 0.78f;
                }
            }
        }

        internal static void OnAfterFire(BasicRangedWeapon weapon)
        {
            if (_fireStack.Count == 0) return;
            int lastIdx = _fireStack.Count - 1;
            var snap = _fireStack[lastIdx];
            _fireStack.RemoveAt(lastIdx);

            if (snap == null || weapon == null || weapon.weaponData == null) return;
            var wd = weapon.weaponData;

            bool fired = weapon.fireFrameFlag != snap.PreFrame;
            if (!fired)
            {
                // PRS 临时散布还原（防空枪卡缩小）
                if (IsCustomId(snap.StockPartId, Phase2PilotContent.IdPartStockPrs) && _consecShotCount < 2)
                {
                    weapon.accuracyFloat /= 0.78f;
                }
                return;
            }

            // 更新连射计数器（供 PRS / 液压缓冲托 / 伺服陀螺使用）
            float now = Time.unscaledTime;
            if (weapon.Pointer != _burstTrackWeaponPtr || now - _lastShotUnscaledTime >= 1.10f)
            {
                _burstTrackWeaponPtr = weapon.Pointer;
                _consecShotCount = 1;
            }
            else
            {
                _consecShotCount++;
            }
            _lastShotUnscaledTime = now;

            if (IsCustomId(snap.StockPartId, Phase2PilotContent.IdPartStockPrs) && _consecShotCount <= 2)
            {
                // 还原单发临时缩放，保持后续逻辑干净
                weapon.accuracyFloat /= 0.78f;
            }

            // 1) 防误扣下挂武器耐久：M203 / Masterkey / M9 刺刀仅在通过侧键自己发射或出刀时耗耐
            if (IsIndependentUnderbarrelWeapon(snap.UbPartId) && snap.PreUbShots > 0f)
            {
                float afterShots = UnderbarrelSystem.GetInstalledUnderbarrelShots(wd, snap.UbPartId);
                if (afterShots < snap.PreUbShots - 0.001f)
                {
                    string paint = UnderbarrelSystem.GetInstalledUnderbarrelPaint(wd);
                    UnderbarrelSystem.SetUnderbarrelState(wd, snap.UbPartId, snap.PreUbShots, paint);
                    if (afterShots <= 0f)
                    {
                        try { weapon.InitWepaonAttrs(); } catch { }
                    }
                }
            }

            // 2) QDL 防烫包布重型消音器：返还 38% 枪管温升并刷新温度条
            if (IsCustomId(snap.BarrelPartId, Phase2PilotContent.IdPartSuppHeavyWrap))
            {
                try
                {
                    float postTemp = BasicRangedWeapon.GetGunTemperature(wd);
                    float gain = postTemp - snap.PreGunTemp;
                    if (gain > 0.001f)
                    {
                        float adjusted = Mathf.Clamp(snap.PreGunTemp + gain * 0.62f, 0f, 100f);
                        wd.SetProperty("GunTemperature", adjusted.ToString("0.###", CultureInfo.InvariantCulture));
                        RangedWeaponInfoPanel._instance?.RefreshGunTemperatureBar();
                    }
                }
                catch { }
            }

            // 3) UBR 重型枪托：开火 30% 概率返还该枪单发耐久消耗
            if (IsCustomId(snap.StockPartId, Phase2PilotContent.IdPartStockUbrHeavy))
            {
                float lost = snap.PreDurability - wd.durability;
                if (lost > 0.0001f && UnityEngine.Random.value < 0.30f)
                {
                    wd.durability = Mathf.Clamp(wd.durability + lost, 0f, 100f);
                    try { RangedWeaponInfoPanel._instance?.RefreshWeaponDurability(); } catch { }
                }
            }

            // 4) 枪口与握把/枪托视觉反馈
            ResolveMuzzleTransform(weapon, out Vector2 muzzlePos, out Vector2 fwd, out float wz, out int layer, out int sortId, out int order);

            // 消音器 & SureFire 3-Prong 消焰器：彻底压灭明火闪焰与炫光
            bool isSuppressor = IsCustomId(snap.BarrelPartId, Phase2PilotContent.IdPartSuppSocomRc2)
                || IsCustomId(snap.BarrelPartId, Phase2PilotContent.IdPartSuppHeavyWrap)
                || IsCustomId(snap.BarrelPartId, Phase2PilotContent.IdPartSuppOspreySmg)
                || IsCustomId(snap.BarrelPartId, Phase2PilotContent.IdPartSuppSalvo12)
                || IsCustomId(snap.BarrelPartId, Phase2PilotContent.IdPartSuppDtk4Zenit);
            bool isFlashHider = IsCustomId(snap.BarrelPartId, Phase2PilotContent.IdPartMuzzle3ProngFlash);

            if (isSuppressor || isFlashHider)
            {
                try
                {
                    if (weapon.fireFlameParticle != null)
                    {
                        weapon.fireFlameParticle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                        weapon.fireFlameParticle.Clear(true);
                    }
                    if (isSuppressor && weapon.fireSparkParticle != null)
                    {
                        weapon.fireSparkParticle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                        weapon.fireSparkParticle.Clear(true);
                    }
                    weapon.gunLightCurrentPeak = isSuppressor ? 0f : weapon.gunLightCurrentPeak * 0.15f;
                    if (weapon.gunLight_character != null)
                        weapon.gunLight_character.intensity = isSuppressor ? 0f : weapon.gunLight_character.intensity * 0.15f;
                    if (weapon.gunLight_ground != null)
                        weapon.gunLight_ground.intensity = isSuppressor ? 0f : weapon.gunLight_ground.intensity * 0.15f;
                }
                catch { }
            }

            // DTK-4 消音器：细长缓飘灰白余烟
            if (IsCustomId(snap.BarrelPartId, Phase2PilotContent.IdPartSuppDtk4Zenit))
            {
                ArsenalCrossoverVfx.EmitSharedSmokeBurst(muzzlePos + fwd * 0.08f, wz, fwd, 2, 12f, 0.9f, 1.8f,
                    new Color32(198, 206, 212, 82), 0.14f, 0.24f, 0.65f, layer, sortId, order + 2);
            }

            // Noveske KX3 火焰猪：前向橘金锥形火舌 + 亮火花簇 + 炽橘微光环
            if (IsCustomId(snap.BarrelPartId, Phase2PilotContent.IdPartMuzzleNoveskeKx3))
            {
                ArsenalCrossoverVfx.EmitSharedSparkBurst(muzzlePos, wz, fwd, 9, 14f, 5.5f, 11.0f,
                    new Color32(255, 168, 48, 255), 0.07f, 0.14f, 0.16f, layer, sortId, order + 4);
                ArsenalCrossoverVfx.EmitSharedSmokeBurst(muzzlePos + fwd * 0.25f, wz, fwd, 2, 18f, 2.2f, 4.0f,
                    new Color32(255, 190, 105, 86), 0.18f, 0.30f, 0.24f, layer, sortId, order + 3);
                ArsenalCrossoverVfx.SpawnRingPulse(muzzlePos + fwd * 0.12f, wz, new Color(1.0f, 0.62f, 0.18f, 0.72f),
                    0.12f, 0.55f, 0.12f, layer, sortId, order + 3);
            }

            // .50 双室箭头重制退器 & 战术补偿器：左右 ±135° V 字形气浪侧排烟
            if (IsCustomId(snap.BarrelPartId, Phase2PilotContent.IdPartBrake50Heavy)
                || IsCustomId(snap.BarrelPartId, Phase2PilotContent.IdPartCompTactical))
            {
                bool heavyBrake = IsCustomId(snap.BarrelPartId, Phase2PilotContent.IdPartBrake50Heavy);
                int sideCnt = heavyBrake ? 4 : 2;
                float sideSpd = heavyBrake ? 5.2f : 3.2f;
                Vector2 dirLeftV = Rotate2D(fwd, 132f);
                Vector2 dirRightV = Rotate2D(fwd, -132f);
                Color32 ventCol = heavyBrake ? new Color32(215, 212, 205, 112) : new Color32(195, 195, 190, 82);
                ArsenalCrossoverVfx.EmitSharedSmokeBurst(muzzlePos - fwd * 0.05f, wz, dirLeftV, sideCnt, 10f, sideSpd * 0.7f, sideSpd,
                    ventCol, 0.14f, heavyBrake ? 0.28f : 0.20f, 0.28f, layer, sortId, order + 3);
                ArsenalCrossoverVfx.EmitSharedSmokeBurst(muzzlePos - fwd * 0.05f, wz, dirRightV, sideCnt, 10f, sideSpd * 0.7f, sideSpd,
                    ventCol, 0.14f, heavyBrake ? 0.28f : 0.20f, 0.28f, layer, sortId, order + 3);
                if (heavyBrake)
                {
                    ArsenalCrossoverVfx.EmitSharedSparkBurst(muzzlePos, wz, dirLeftV, 3, 12f, 3.5f, 6.2f,
                        new Color32(255, 210, 125, 255), 0.05f, 0.09f, 0.12f, layer, sortId, order + 4);
                    ArsenalCrossoverVfx.EmitSharedSparkBurst(muzzlePos, wz, dirRightV, 3, 12f, 3.5f, 6.2f,
                        new Color32(255, 210, 125, 255), 0.05f, 0.09f, 0.12f, layer, sortId, order + 4);
                }
            }

            // 磁轨助推加速线圈：枪口青蓝电弧收敛环与微火花
            if (IsCustomId(snap.BarrelPartId, Phase2PilotContent.IdPartIndMuzzleMagCoil))
            {
                ArsenalCrossoverVfx.SpawnRingPulse(muzzlePos, wz, new Color(0.32f, 0.90f, 1.00f, 0.85f),
                    0.34f, 0.08f, 0.13f, layer, sortId, order + 5);
                ArsenalCrossoverVfx.EmitSharedSparkBurst(muzzlePos, wz, fwd, 4, 24f, 3.0f, 5.8f,
                    new Color32(130, 238, 255, 255), 0.05f, 0.09f, 0.14f, layer, sortId, order + 5);
            }

            // 伺服陀螺稳定握把：连射期间极轻机械青微光火星提示陀螺锁角
            if (IsCustomId(snap.GripOrUbId, Phase2PilotContent.IdPartIndGripServoGyro) && (_consecShotCount % 3) == 1)
            {
                ArsenalCrossoverVfx.EmitSharedSparkBurst(muzzlePos - fwd * 0.28f, wz, Rotate2D(fwd, 90f), 2, 40f, 0.6f, 1.4f,
                    new Color32(118, 224, 255, 190), 0.04f, 0.06f, 0.14f, layer, sortId, order + 4);
            }

            // 液压缓冲减震托：连射第 3 发起衰减 20% 后坐累加并在托尾泄出一缕轻白气雾
            if (IsCustomId(snap.StockPartId, Phase2PilotContent.IdPartStockMcxFold) == false
                && IsCustomId(snap.StockPartId, Phase2PilotContent.IdPartIndStockHydraulic)
                && _consecShotCount >= 3)
            {
                weapon.recoilFloat *= 0.80f;
                Vector2 stockPos = muzzlePos - fwd * 0.65f;
                ArsenalCrossoverVfx.EmitSharedSmokeBurst(stockPos, wz, -fwd, 2, 30f, 0.7f, 1.5f,
                    new Color32(226, 236, 244, 72), 0.12f, 0.20f, 0.24f, layer, sortId, order + 2);
            }
        }

        internal static void OnBulletInit(BasicBullet bullet)
        {
            if (bullet == null || bullet.fireWeapon == null || bullet.fireWeapon.weaponData == null) return;
            try
            {
                var wd = bullet.fireWeapon.weaponData;
                int barrelId = GetVanillaSlotPartId(wd, GunPartType.Barrel, out float barrelShots);
                if (barrelShots <= 0f) return;

                if (IsCustomId(barrelId, Phase2PilotContent.IdPartMuzzleFullChoke))
                {
                    bullet.bulletSpeed *= 1.12f;
                    bullet.penetrateTime = Math.Max(bullet.penetrateTime, 1);
                }
                else if (IsCustomId(barrelId, Phase2PilotContent.IdPartIndMuzzleMagCoil))
                {
                    bullet.bulletSpeed *= 1.10f;
                    bullet.penetrateTime = Math.Max(bullet.penetrateTime, 2);
                }
                else if (IsCustomId(barrelId, Phase2PilotContent.IdPartSuppDtk4Zenit))
                {
                    bullet.penetrateTime = Math.Max(bullet.penetrateTime, 1);
                }
            }
            catch { }
        }

        internal static void OnWeaponInterrupted(BasicRangedWeapon weapon)
        {
            if (weapon == null) return;
            if (_ubReload != null && _ubReload.WeaponPtr == weapon.Pointer)
            {
                _ubReload = null;
            }
            if (weapon.Pointer == _bipodWeaponPtr && _bipodDeployed)
            {
                RestoreBipodStats(weapon);
            }
        }

        // ======================================================================
        // 5. 每帧主循环 Tick / TickLate / ResetSession
        // ======================================================================

        internal static void Tick()
        {
            var gc = GameController.instance;
            var player = gc != null && GameController.initFinishFlag ? gc.playerCharacter : null;
            float dt = Mathf.Clamp(Time.deltaTime, 0.0005f, 0.05f);

            UpdateActiveGrenades(dt);

            if (player == null || player.deadFlag || player.isDriving)
            {
                _ubReload = null;
                ResetBipodState(null);
                HideRangefinderLaser();
                HideHud();
                return;
            }

            var rw = player.rangedWeapon;
            bool weaponReady = rw != null && rw.weaponData != null && !player.holsterWeapon && rw.gameObject.activeInHierarchy;

            if (!weaponReady)
            {
                if (_ubReload != null) _ubReload = null;
                ResetBipodState(rw);
            }
            else
            {
                HandleHotkeys(player, rw);
                TickUnderbarrelReload(player, rw, dt);
                TickHarrisBipod(player, rw, dt);
                TickPerst4Blind(player, rw);
                TickUnderbarrelLaserSync(rw);
            }

            TickRangefinderAndSmartHudHelper(player, rw, weaponReady);
            UpdateTacticalHud(player, rw, weaponReady);
        }

        internal static void TickLate()
        {
            try
            {
                var gc = GameController.instance;
                var player = gc != null && GameController.initFinishFlag ? gc.playerCharacter : null;
                if (player == null || player.deadFlag || player.isDriving || player.holsterWeapon) return;
                var rw = player.rangedWeapon;
                if (rw == null || rw.weaponData == null) return;

                // 可见折叠枪托收折态：显著减轻近墙压枪卡枪程度
                if (IsWeaponStockFolded(rw.weaponData))
                {
                    player.wallMuzzleLowerBlend *= 0.45f;
                }
            }
            catch { }
        }

        internal static void ResetSession()
        {
            _ubReload = null;
            _fireStack.Clear();
            _perstBlindCooldowns.Clear();
            _masterkeyLastFireTime = -10f;
            _bayonetLastSwingTime = -10f;
            _burstTrackWeaponPtr = IntPtr.Zero;
            _consecShotCount = 0;
            _bipodWeaponPtr = IntPtr.Zero;
            _bipodStillTime = 0f;
            _bipodDeployed = false;
            _rfLastDist = -1f;
            _rfLastZone = 0;
            _smartFcNearEnemyDist = -1f;

            for (int i = 0; i < _activeGrenades.Count; i++)
            {
                if (_activeGrenades[i].Go != null) UnityEngine.Object.Destroy(_activeGrenades[i].Go);
            }
            _activeGrenades.Clear();

            CleanupStockFoldMenuButton();
            HideRangefinderLaser();
            HideHud();
        }

        // ======================================================================
        // 6. 热键读取与下挂发射 / 填装 / 变倍 / 折叠枪托
        // ======================================================================

        private static bool IsMouseKey(KeyCode k) => k >= KeyCode.Mouse0 && k <= KeyCode.Mouse6;

        private static bool IsGameplayHotkeyBlocked(HumanCharacterController player, bool isMouseKey)
        {
            if (player == null || player.deadFlag || player.isDriving) return true;
            if (Time.timeScale <= 0.01f) return true;
            if (ArsenalArmorModifyUI.IsOpen || ArsenalDevSupplyUI.IsOpen) return true;
            if (ArsenalArmorModifyUI.IsTextInputFocused() || ArsenalDevSupplyUI.IsTextInputFocused()) return true;

            try { if (PlayerPanel._instance != null && PlayerPanel._instance.gameObject != null && PlayerPanel._instance.gameObject.activeInHierarchy) return true; } catch { }
            try { if (ButtonsPanel._instance != null && ButtonsPanel._instance.gameObject.activeInHierarchy) return true; } catch { }
            try { if (LootInventoryPanel._instance != null && LootInventoryPanel._instance.gameObject.activeInHierarchy) return true; } catch { }
            try { if (CraftPanel._instance != null && CraftPanel._instance.gameObject.activeInHierarchy) return true; } catch { }

            try
            {
                var es = EventSystem.current;
                if (es != null)
                {
                    if (es.currentSelectedGameObject != null && es.currentSelectedGameObject.GetComponent<InputField>() != null)
                        return true;
                    if (isMouseKey && es.IsPointerOverGameObject())
                        return true;
                }
            }
            catch { }
            return false;
        }

        private static void HandleHotkeys(HumanCharacterController player, BasicRangedWeapon rw)
        {
            KeyCode priKey = ZedArsenalPlugin.CfgUnderbarrelPrimaryKey != null ? ZedArsenalPlugin.CfgUnderbarrelPrimaryKey.Value : KeyCode.Mouse4;
            KeyCode secKey = ZedArsenalPlugin.CfgUnderbarrelSecondaryKey != null ? ZedArsenalPlugin.CfgUnderbarrelSecondaryKey.Value : KeyCode.T;
            KeyCode manReloadKey = ZedArsenalPlugin.CfgUnderbarrelManualReloadKey != null ? ZedArsenalPlugin.CfgUnderbarrelManualReloadKey.Value : KeyCode.None;
            KeyCode zoomKey = ZedArsenalPlugin.CfgScopeZoomCycleKey != null ? ZedArsenalPlugin.CfgScopeZoomCycleKey.Value : KeyCode.V;
            KeyCode foldKey = ZedArsenalPlugin.CfgStockFoldToggleKey != null ? ZedArsenalPlugin.CfgStockFoldToggleKey.Value : KeyCode.X;

            bool fireOrTogglePressed = false;
            bool isMouseTrigger = false;
            if (priKey != KeyCode.None && Input.GetKeyDown(priKey))
            {
                fireOrTogglePressed = true;
                isMouseTrigger = IsMouseKey(priKey);
            }
            else if (secKey != KeyCode.None && Input.GetKeyDown(secKey))
            {
                fireOrTogglePressed = true;
                isMouseTrigger = IsMouseKey(secKey);
            }

            if (fireOrTogglePressed && !IsGameplayHotkeyBlocked(player, isMouseTrigger))
            {
                TryTriggerOrReloadUnderbarrel(player, rw);
            }

            if (manReloadKey != KeyCode.None && Input.GetKeyDown(manReloadKey) && !IsGameplayHotkeyBlocked(player, IsMouseKey(manReloadKey)))
            {
                TryStartManualUnderbarrelReload(player, rw, forceManual: true);
            }

            if (zoomKey != KeyCode.None && Input.GetKeyDown(zoomKey) && !IsGameplayHotkeyBlocked(player, IsMouseKey(zoomKey)))
            {
                if (Time.unscaledTime - _lastScopeSwitchTime >= 0.14f)
                {
                    _lastScopeSwitchTime = Time.unscaledTime;
                    TryCycleScopeMagnification(player, rw);
                }
            }

            if (foldKey != KeyCode.None && Input.GetKeyDown(foldKey) && !IsGameplayHotkeyBlocked(player, IsMouseKey(foldKey)))
            {
                if (Time.unscaledTime - _lastStockToggleTime >= 0.18f)
                {
                    _lastStockToggleTime = Time.unscaledTime;
                    if (IsWeaponStockFoldable(rw.weaponData))
                    {
                        ToggleWeaponStockFold(rw.weaponData, player);
                    }
                }
            }
        }

        private static void TryTriggerOrReloadUnderbarrel(HumanCharacterController player, BasicRangedWeapon rw)
        {
            if (rw == null || rw.weaponData == null) return;
            if (rw.isReloading) return;

            var wd = rw.weaponData;
            int ubId = UnderbarrelSystem.GetInstalledUnderbarrelId(wd);
            if (ubId <= 0) return;

            float ubShots = UnderbarrelSystem.GetInstalledUnderbarrelShots(wd, ubId);
            bool zh = LanguageRegistry.IsCurrentChinese();
            if (ubShots <= 0f)
            {
                PlayUiClipSafe(AudioController.instance?.noAmmoClip, (Vector2)player.transform.position, 0.7f);
                SystemNotificationPanel.ShowNotificationSafe(
                    zh ? "【下挂配件已损坏】需修理后再使用。" : "[Underbarrel Broken] Repair required.", true);
                return;
            }

            if (IsCustomId(ubId, Phase2PilotContent.IdPartUbM203Gl))
            {
                int curAmmo = GetStoredUnderbarrelAmmo(wd, ubId);
                if (curAmmo > 0)
                {
                    if (_ubReload != null && _ubReload.WeaponPtr == rw.Pointer) _ubReload = null;
                    FireM203Grenade(player, rw, ubShots);
                }
                else
                {
                    TryStartManualUnderbarrelReload(player, rw, forceManual: false);
                }
            }
            else if (IsCustomId(ubId, Phase2PilotContent.IdPartUbMasterkey))
            {
                int curAmmo = GetStoredUnderbarrelAmmo(wd, ubId);
                if (curAmmo > 0)
                {
                    if (_ubReload != null && _ubReload.WeaponPtr == rw.Pointer)
                    {
                        _ubReload = null; // 装填期间已有弹时按侧键立刻打断续装、开火急救
                    }
                    FireMasterkeyShotgun(player, rw, curAmmo, ubShots);
                }
                else
                {
                    TryStartManualUnderbarrelReload(player, rw, forceManual: false);
                }
            }
            else if (IsCustomId(ubId, Phase2PilotContent.IdPartUbM9Bayonet))
            {
                TryStrikeM9Bayonet(player, rw, ubShots);
            }
        }

        private static void TryStartManualUnderbarrelReload(HumanCharacterController player, BasicRangedWeapon rw, bool forceManual)
        {
            if (rw == null || rw.weaponData == null || rw.isReloading) return;
            var wd = rw.weaponData;
            int ubId = UnderbarrelSystem.GetInstalledUnderbarrelId(wd);
            if (ubId <= 0) return;

            float ubShots = UnderbarrelSystem.GetInstalledUnderbarrelShots(wd, ubId);
            if (ubShots <= 0f) return;

            bool zh = LanguageRegistry.IsCurrentChinese();
            int curAmmo = GetStoredUnderbarrelAmmo(wd, ubId);

            if (IsCustomId(ubId, Phase2PilotContent.IdPartUbM203Gl))
            {
                if (curAmmo >= M203_MAX_AMMO) return;
                if (_ubReload != null && _ubReload.WeaponPtr == rw.Pointer && _ubReload.Kind == UbReloadKind.M203Single) return;

                if (!HasAmmoInPlayerOrBag(player, VANILLA_AMMO_40MM_ID, 1))
                {
                    PlayUiClipSafe(AudioController.instance?.noAmmoClip, (Vector2)player.transform.position, 0.75f);
                    SystemNotificationPanel.ShowNotificationSafe(
                        zh ? "【M203 空膛】背包无 40mm 榴弹可填装。" : "[M203 Empty] No 40mm grenade in inventory.", true);
                    return;
                }

                _ubReload = new UbReloadState
                {
                    WeaponPtr = rw.Pointer,
                    WeaponData = wd,
                    PartId = ubId,
                    Kind = UbReloadKind.M203Single,
                    Elapsed = 0f,
                    Duration = M203_RELOAD_SECS
                };
                EnsureAudioAssetsLoaded();
                PlayWorldClipSafe(_cachedM203ReloadClip ?? AudioController.instance?.loadWeaponClip, (Vector2)player.transform.position, 0.85f, AudioSpatial.Small);
            }
            else if (IsCustomId(ubId, Phase2PilotContent.IdPartUbMasterkey))
            {
                if (curAmmo >= MASTERKEY_MAX_AMMO) return;
                if (!forceManual && curAmmo > 0) return;
                if (_ubReload != null && _ubReload.WeaponPtr == rw.Pointer && _ubReload.Kind == UbReloadKind.MasterkeyShell) return;

                if (!HasAmmoInPlayerOrBag(player, VANILLA_AMMO_12G_ID, 1))
                {
                    PlayUiClipSafe(AudioController.instance?.noAmmoClip, (Vector2)player.transform.position, 0.75f);
                    SystemNotificationPanel.ShowNotificationSafe(
                        zh ? "【Masterkey 空管】背包无 12 号霰弹可填装。" : "[Masterkey Empty] No 12G shells in inventory.", true);
                    return;
                }

                _ubReload = new UbReloadState
                {
                    WeaponPtr = rw.Pointer,
                    WeaponData = wd,
                    PartId = ubId,
                    Kind = UbReloadKind.MasterkeyShell,
                    Elapsed = 0f,
                    Duration = MASTERKEY_SHELL_RELOAD_SECS
                };
                PlayWorldClipSafe(AudioController.instance?.switchClickClip ?? AudioController.instance?.loadWeaponClip, (Vector2)player.transform.position, 0.72f, AudioSpatial.Small);
            }
        }

        private static void TickUnderbarrelReload(HumanCharacterController player, BasicRangedWeapon rw, float dt)
        {
            if (_ubReload == null) return;
            if (rw == null || rw.weaponData == null || rw.Pointer != _ubReload.WeaponPtr || rw.isReloading)
            {
                _ubReload = null;
                return;
            }
            var wd = rw.weaponData;
            int ubId = UnderbarrelSystem.GetInstalledUnderbarrelId(wd);
            if (ubId != _ubReload.PartId || UnderbarrelSystem.GetInstalledUnderbarrelShots(wd, ubId) <= 0f)
            {
                _ubReload = null;
                return;
            }

            _ubReload.Elapsed += dt;
            if (_ubReload.Elapsed < _ubReload.Duration) return;

            if (_ubReload.Kind == UbReloadKind.M203Single)
            {
                if (ConsumeAmmoFromPlayerOrBag(player, VANILLA_AMMO_40MM_ID, 1))
                {
                    SetStoredUnderbarrelAmmo(wd, M203_MAX_AMMO);
                    EnsureAudioAssetsLoaded();
                    PlayWorldClipSafe(_cachedM203FinishClip ?? AudioController.instance?.loadWeaponClip, (Vector2)player.transform.position, 0.85f, AudioSpatial.Small);
                }
                _ubReload = null;
            }
            else if (_ubReload.Kind == UbReloadKind.MasterkeyShell)
            {
                int cur = GetStoredUnderbarrelAmmo(wd, ubId);
                if (cur < MASTERKEY_MAX_AMMO && ConsumeAmmoFromPlayerOrBag(player, VANILLA_AMMO_12G_ID, 1))
                {
                    cur++;
                    SetStoredUnderbarrelAmmo(wd, cur);
                    PlayWorldClipSafe(AudioController.instance?.loadWeaponClip ?? AudioController.instance?.switchClickClip, (Vector2)player.transform.position, 0.80f, AudioSpatial.Small);
                    if (cur < MASTERKEY_MAX_AMMO && HasAmmoInPlayerOrBag(player, VANILLA_AMMO_12G_ID, 1))
                    {
                        _ubReload.Elapsed = 0f;
                        return;
                    }
                }
                _ubReload = null;
            }
            else
            {
                _ubReload = null;
            }
        }

        // ======================================================================
        // 7. M203 榴弹发射 / 抛物线推进 / 爆炸波及
        // ======================================================================

        private static void FireM203Grenade(HumanCharacterController player, BasicRangedWeapon rw, float curUbShots)
        {
            var wd = rw.weaponData;
            SetStoredUnderbarrelAmmo(wd, 0);
            DeductUnderbarrelDurability(rw, Phase2PilotContent.IdPartUbM203Gl, curUbShots, M203_SHOT_DUR_COST);

            ResolveMuzzleTransform(rw, out Vector2 spawnPos, out Vector2 gunFwd, out float wz, out int layer, out int sortId, out int order);
            Vector2 aimDir = ResolveSmartAimDirection(player, spawnPos, gunFwd, out float targetDist);
            targetDist = Mathf.Clamp(targetDist, 3.2f, 24.0f);

            LaunchM203GrenadeInternal(
                spawnPos, aimDir, targetDist, wz, layer, sortId, order,
                player, player.standVz, ZedZone.Net.NetZLayers.LocalZLevel(), visualOnly: false);

            try { GameController.instance?.PlayerNoise(new Vector3(spawnPos.x, spawnPos.y, 0f), 26f, false, true, ZedZone.Net.NetZLayers.LocalZLevel(), player); } catch { }
            ArsenalNetSync.BroadcastUnderbarrelAction(ArsenalNetSync.UB_ACTION_M203, spawnPos, aimDir, targetDist);
        }

        private static void LaunchM203GrenadeInternal(
            Vector2 spawnPos, Vector2 aimDir, float targetDist, float wz, int layer, int sortId, int order,
            BasicCharacterController shooter, int shooterStandVz, sbyte shooterZLevel, bool visualOnly)
        {
            Vector2 normDir = aimDir.sqrMagnitude > 0.001f ? aimDir.normalized : Vector2.right;
            targetDist = Mathf.Clamp(targetDist, 3.2f, 24.0f);
            float speed = 22.0f;
            float maxFlightTime = targetDist / speed;

            var projGo = new GameObject("ZA_M203GrenadeProj");
            projGo.hideFlags = HideFlags.HideAndDontSave;
            projGo.layer = layer;
            projGo.transform.position = new Vector3(spawnPos.x, spawnPos.y, wz);
            float angDeg = Mathf.Atan2(normDir.y, normDir.x) * Mathf.Rad2Deg;
            projGo.transform.rotation = Quaternion.Euler(0f, 0f, angDeg);
            var sr = projGo.AddComponent<SpriteRenderer>();
            sr.sprite = EnsureGrenadeProjSprite();
            sr.sortingLayerID = sortId;
            sr.sortingOrder = order + 8;

            _activeGrenades.Add(new ActiveUbGrenade
            {
                Go = projGo,
                GroundPos = spawnPos,
                PrevGroundPos = spawnPos,
                Vel = normDir * speed,
                DistanceTravelled = 0f,
                TargetDist = targetDist,
                MaxArcHeight = Mathf.Clamp(targetDist * 0.085f, 0.28f, 1.85f),
                Elapsed = 0f,
                MaxTime = maxFlightTime,
                SmokeAccum = 0f,
                BaseWz = wz,
                Layer = layer,
                SortLayerId = sortId,
                Order = order,
                Shooter = shooter,
                ShooterStandVz = shooterStandVz,
                ShooterZLevel = shooterZLevel,
                VisualOnly = visualOnly
            });

            EnsureAudioAssetsLoaded();
            PlayWorldClipSafe(_cachedM203FireClip ?? AudioController.instance?.weaponBlastClip, spawnPos, 0.96f, AudioSpatial.Large);
            ArsenalCrossoverVfx.EmitSharedSmokeBurst(spawnPos, wz, normDir, 4, 24f, 1.5f, 3.6f, new Color32(215, 215, 210, 128), 0.16f, 0.28f, 0.35f, layer, sortId, order + 4);
            ArsenalCrossoverVfx.EmitSharedSparkBurst(spawnPos, wz, normDir, 4, 18f, 3.0f, 6.0f, new Color32(255, 195, 110, 255), 0.05f, 0.09f, 0.14f, layer, sortId, order + 5);
        }

        private static void UpdateActiveGrenades(float dt)
        {
            for (int i = _activeGrenades.Count - 1; i >= 0; i--)
            {
                var g = _activeGrenades[i];
                if (g.Go == null)
                {
                    _activeGrenades.RemoveAt(i);
                    continue;
                }

                g.Elapsed += dt;
                g.PrevGroundPos = g.GroundPos;
                Vector2 step = g.Vel * dt;
                float stepLen = step.magnitude;
                Vector2 nextPos = g.GroundPos + step;

                bool hitSomething = false;
                IntPtr directHitCharPtr = IntPtr.Zero;
                Vector2 hitPos = nextPos;
                if (stepLen > 0.001f)
                {
                    Vector2 dir = step / stepLen;
                    var hits = Physics2D.RaycastAll(g.PrevGroundPos, dir, stepLen + 0.12f);
                    if (hits != null && hits.Length > 0)
                    {
                        float bestD = float.MaxValue;
                        for (int hIdx = 0; hIdx < hits.Length; hIdx++)
                        {
                            var col = hits[hIdx].collider;
                            if (col == null || col.isTrigger) continue;

                            var ch = col.GetComponentInParent<BasicCharacterController>();
                            if (ch != null)
                            {
                                if (g.Shooter != null && ch.Pointer == g.Shooter.Pointer) continue;
                                if (!IsValidGrenadeEnemy(g.Shooter, ch, g.ShooterStandVz)) continue;
                                if (hits[hIdx].distance < bestD)
                                {
                                    bestD = hits[hIdx].distance;
                                    hitPos = hits[hIdx].point;
                                    hitSomething = true;
                                    directHitCharPtr = ch.Pointer;
                                }
                                continue;
                            }

                            if (IsBlockingEnvironmentCollider(col))
                            {
                                if (hits[hIdx].distance < bestD)
                                {
                                    bestD = hits[hIdx].distance;
                                    hitPos = hits[hIdx].point;
                                    hitSomething = true;
                                    directHitCharPtr = IntPtr.Zero;
                                }
                            }
                        }
                    }
                }

                g.GroundPos = nextPos;
                g.DistanceTravelled += stepLen;
                float u = Mathf.Clamp01(g.Elapsed / Mathf.Max(0.05f, g.MaxTime));
                float arcY = 4f * g.MaxArcHeight * u * (1f - u);
                g.Go.transform.position = new Vector3(g.GroundPos.x, g.GroundPos.y + arcY, g.BaseWz);

                g.SmokeAccum += dt;
                if (g.SmokeAccum >= 0.035f)
                {
                    g.SmokeAccum = 0f;
                    ArsenalCrossoverVfx.EmitSharedSmokeBurst(
                        new Vector2(g.GroundPos.x, g.GroundPos.y + arcY),
                        g.BaseWz, -g.Vel.normalized, 1, 14f, 0.25f, 0.65f,
                        new Color32(210, 212, 216, 108), 0.11f, 0.16f, 0.36f, g.Layer, g.SortLayerId, g.Order + 3);
                }

                if (hitSomething || g.DistanceTravelled >= g.TargetDist || g.Elapsed >= g.MaxTime)
                {
                    if (!hitSomething) hitPos = g.GroundPos;
                    g.DirectHitCharPtr = hitSomething ? directHitCharPtr : IntPtr.Zero;
                    DetonateM203Grenade(g, hitPos);
                    UnityEngine.Object.Destroy(g.Go);
                    _activeGrenades.RemoveAt(i);
                }
            }
        }

        private static float ResolveSkillDamageMultiplier(float raw, float minVal, float maxVal)
        {
            if (raw >= 0.5f) return Mathf.Clamp(raw, minVal, maxVal);
            if (raw > 0.001f) return Mathf.Clamp(1f + raw, minVal, maxVal);
            return 1.0f;
        }

        private static void DetonateM203Grenade(ActiveUbGrenade g, Vector2 hitPos)
        {
            if (!g.VisualOnly)
            {
                var expPref = ResolveExplodePrefab();
                if (expPref != null)
                {
                    try
                    {
                        FactoryMechEffects.Explosion(expPref, hitPos, g.Shooter, 0.92f, g.ShooterZLevel, true, true, 0f, 0.1f, false);
                    }
                    catch { }
                }
            }

            ArsenalCrossoverVfx.SpawnRingPulse(hitPos, g.BaseWz, new Color(1.0f, 0.72f, 0.24f, 0.90f),
                0.35f, 5.0f, 0.28f, g.Layer, g.SortLayerId, g.Order + 6);
            ArsenalCrossoverVfx.EmitSharedSparkBurst(hitPos, g.BaseWz, Vector2.right, 16, 180f, 4.0f, 11.5f,
                new Color32(255, 198, 92, 255), 0.07f, 0.14f, 0.28f, g.Layer, g.SortLayerId, g.Order + 7);
            ArsenalCrossoverVfx.EmitSharedSmokeBurst(hitPos, g.BaseWz, Vector2.up, 7, 180f, 0.8f, 2.8f,
                new Color32(88, 86, 82, 142), 0.36f, 0.62f, 0.65f, g.Layer, g.SortLayerId, g.Order + 5);

            if (g.VisualOnly)
            {
                PlayWorldClipSafe(AudioController.instance?.weaponBlastClip, hitPos, 0.96f, AudioSpatial.Large);
                return;
            }

            try
            {
                const float radius = 4.8f;
                const float coreRadius = 1.35f;
                var cd = g.Shooter != null ? g.Shooter.characterData : null;
                float perkGun = cd != null ? ResolveSkillDamageMultiplier(cd.perk_gunDamageGain, 0.5f, 3.5f) : 1.0f;
                float rifleMul = cd != null ? ResolveSkillDamageMultiplier(cd.skillProperty_RifleDamageFloat, 0.5f, 3.5f) : 1.0f;
                float cfgDmgScale = ZedArsenalPlugin.CfgGlobalGunDamageScale != null
                    ? Mathf.Clamp(ZedArsenalPlugin.CfgGlobalGunDamageScale.Value, 0.1f, 10.0f)
                    : 1.0f;
                float critRate = cd != null ? Mathf.Clamp(0.08f + Mathf.Max(0f, cd.skillProperty_RangedWeaponCritFloat), 0f, 0.85f) : 0.08f;

                var cols = Physics2D.OverlapCircleAll(hitPos, radius);
                if (cols != null && cols.Length > 0)
                {
                    var hitChars = new HashSet<IntPtr>();
                    var hitTerrains = new HashSet<IntPtr>();
                    if (g.Shooter != null) hitChars.Add(g.Shooter.Pointer);

                    for (int i = 0; i < cols.Length; i++)
                    {
                        var col = cols[i];
                        if (col == null) continue;

                        var ch = col.GetComponentInParent<BasicCharacterController>();
                        if (ch != null && hitChars.Add(ch.Pointer))
                        {
                            if (!IsValidGrenadeEnemy(g.Shooter, ch, g.ShooterStandVz)) continue;
                            Vector2 tPos = (Vector2)ch.transform.position;
                            float d = Vector2.Distance(hitPos, tPos);
                            if (d > radius + 0.35f) continue;

                            float t = d <= coreRadius ? 1.0f : Mathf.Clamp01(1f - (d - coreRadius) / (radius - coreRadius));
                            float baseDmg = Mathf.Lerp(620f, 1650f, t);
                            float directMul = (g.DirectHitCharPtr != IntPtr.Zero && ch.Pointer == g.DirectHitCharPtr) ? 1.30f : 1.0f;
                            float traitScale = 1.0f;
                            try { if (g.Shooter != null) traitScale = Mathf.Clamp(PlayerTraits.OutgoingDamageScale(g.Shooter, ch), 0.25f, 4.0f); } catch { }
                            float critMul = (critRate > 0f && UnityEngine.Random.value < critRate) ? 1.50f : 1.0f;
                            float dmg = Mathf.Clamp(baseDmg * directMul * perkGun * rifleMul * traitScale * critMul * cfgDmgScale, 120f, 12000f);

                            Vector2 dir = (tPos - hitPos).sqrMagnitude > 0.001f ? (tPos - hitPos).normalized : Vector2.right;
                            var bp = ch.characterBodyParts != null && ch.characterBodyParts.Length > 0 ? ch.characterBodyParts[0] : null;
                            try
                            {
                                ch.OnDirectedHit(dmg, tPos, dir * Mathf.Lerp(260f, 560f, t), bp, 1.45f, true, false, true, true, 5);
                            }
                            catch { }
                            continue;
                        }

                        var to = col.GetComponentInParent<TerrainObject>();
                        if (to != null && hitTerrains.Add(to.Pointer) && to.objectData != null && to.isInUse)
                        {
                            float d = Vector2.Distance(hitPos, (Vector2)to.transform.position);
                            if (d <= radius)
                            {
                                float t = d <= coreRadius ? 1.0f : Mathf.Clamp01(1f - (d - coreRadius) / (radius - coreRadius));
                                float objDmg = Mathf.Lerp(420f, 1180f, t) * cfgDmgScale;
                                Vector2 dir = (Vector2)to.transform.position - hitPos;
                                Vector2 nDir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector2.right;
                                try
                                {
                                    to.OnHit(objDmg, nDir * 16f, new Vector3(hitPos.x, hitPos.y, 0f), 1.5f, 2);
                                }
                                catch { }
                            }
                        }
                    }
                }
            }
            catch { }

            try
            {
                GameController.instance?.PlayerNoise(new Vector3(hitPos.x, hitPos.y, 0f), 32f, false, true, g.ShooterZLevel, g.Shooter);
            }
            catch { }
        }

        // ======================================================================
        // 8. Masterkey 3 发实弹霰弹与 M9 刺刀突刺
        // ======================================================================

        private static void FireMasterkeyShotgun(HumanCharacterController player, BasicRangedWeapon rw, int curAmmo, float curUbShots)
        {
            if (Time.unscaledTime - _masterkeyLastFireTime < MASTERKEY_FIRE_INTERVAL) return;
            _masterkeyLastFireTime = Time.unscaledTime;

            var wd = rw.weaponData;
            SetStoredUnderbarrelAmmo(wd, Mathf.Max(0, curAmmo - 1));
            DeductUnderbarrelDurability(rw, Phase2PilotContent.IdPartUbMasterkey, curUbShots, MASTERKEY_SHOT_DUR_COST);

            ResolveMuzzleTransform(rw, out Vector2 spawnPos, out Vector2 gunFwd, out float wz, out int layer, out int sortId, out int order);
            Vector2 aimDir = ResolveSmartAimDirection(player, spawnPos, gunFwd, out _);
            float baseDeg = Mathf.Atan2(aimDir.y, aimDir.x) * Mathf.Rad2Deg;

            var cd = player != null ? player.characterData : null;
            float perkGun = cd != null ? ResolveSkillDamageMultiplier(cd.perk_gunDamageGain, 0.5f, 3.5f) : 1.0f;
            float sgSpec = (cd != null && cd.HasCustomPerk(6110)) ? 1.25f : 1.0f;
            float sgMul = cd != null ? ResolveSkillDamageMultiplier(cd.skillProperty_ShotgunDamageFloat, 0.5f, 3.5f) : 1.0f;
            float cfgDmgScale = ZedArsenalPlugin.CfgGlobalGunDamageScale != null
                ? Mathf.Clamp(ZedArsenalPlugin.CfgGlobalGunDamageScale.Value, 0.1f, 10.0f)
                : 1.0f;
            float pelletDmg = Mathf.Clamp(62f * perkGun * sgSpec * sgMul * cfgDmgScale, 20f, 950f);

            float accPerkMul = cd != null ? ResolveSkillDamageMultiplier(cd.perk_gunAccuracyGain, 0.5f, 2.5f) : 1.0f;
            float accSkillMul = cd != null ? ResolveSkillDamageMultiplier(cd.skillProperty_RangedWeaponAccuracyFloat, 0.5f, 2.5f) : 1.0f;
            float halfSpread = Mathf.Clamp(6.0f / Mathf.Clamp(accPerkMul * accSkillMul, 0.6f, 3.0f), 3.2f, 7.5f);
            float critRate = cd != null ? Mathf.Clamp(0.05f + Mathf.Max(0f, cd.skillProperty_RangedWeaponCritFloat), 0f, 0.85f) : 0.05f;

            GameObject prefab = null;
            try { prefab = DeployableItem_Turret.LoadBulletPrefab("ShotgunBullet"); } catch { prefab = null; }
            if (prefab != null)
            {
                for (int i = 0; i < 12; i++)
                {
                    float spread = UnityEngine.Random.Range(-halfSpread, halfSpread);
                    bool isCrit = critRate > 0f && UnityEngine.Random.value < critRate;
                    var go = UnityEngine.Object.Instantiate(prefab, new Vector3(spawnPos.x, spawnPos.y, wz), Quaternion.Euler(0f, 0f, baseDeg + spread));
                    if (go == null) continue;
                    var b = go.GetComponent<BasicBullet>();
                    if (b != null)
                    {
                        b.fireCharacter = player;
                        b.fireWeapon = null;
                        b.playerSideDeviceSource = true;
                        b.bulletDamage = pelletDmg;
                        b.critHitFlag = isCrit;
                        b.bulletSpeed = 230f;
                        b.bulletRange = 14.5f;
                        b.bulletForce = 310f;
                        b.penetrateTime = 2;
                        b.hitCharacterHitEffect = true;
                        b.trailStyle = BulletTrailStyle.Shotgun;
                        try { b.Init(); } catch { }
                        b.bulletDamage = pelletDmg;
                        b.critHitFlag = isCrit;
                        b.penetrateTime = 2;
                    }
                }
            }

            EmitMasterkeyMuzzleFxAndAudio(spawnPos, aimDir, wz, layer, sortId, order);
            try { GameController.instance?.PlayerNoise(new Vector3(spawnPos.x, spawnPos.y, 0f), 26f, false, true, ZedZone.Net.NetZLayers.LocalZLevel(), player); } catch { }
            ArsenalNetSync.BroadcastUnderbarrelAction(ArsenalNetSync.UB_ACTION_MASTERKEY, spawnPos, aimDir, 0f);
        }

        private static void EmitMasterkeyMuzzleFxAndAudio(Vector2 spawnPos, Vector2 aimDir, float wz, int layer, int sortId, int order)
        {
            AudioClip shotClip = null;
            try
            {
                shotClip = ModAudioRegistry.TryGet(Phase2PilotContent.IdGunBenelliM4, "fireClip")
                    ?? ModAudioRegistry.TryGet(Phase2PilotContent.IdGunAa12, "fireClip")
                    ?? AudioController.instance?.weaponBlastClip;
            }
            catch { shotClip = AudioController.instance?.weaponBlastClip; }
            PlayWorldClipSafe(shotClip, spawnPos, 0.94f, AudioSpatial.Large);

            ArsenalCrossoverVfx.EmitSharedSparkBurst(spawnPos, wz, aimDir, 8, 22f, 4.5f, 9.0f,
                new Color32(255, 200, 108, 255), 0.06f, 0.11f, 0.15f, layer, sortId, order + 4);
            ArsenalCrossoverVfx.EmitSharedSmokeBurst(spawnPos + aimDir * 0.12f, wz, aimDir, 4, 24f, 1.8f, 3.8f,
                new Color32(204, 200, 194, 118), 0.16f, 0.28f, 0.36f, layer, sortId, order + 3);
        }

        private static void TryStrikeM9Bayonet(HumanCharacterController player, BasicRangedWeapon rw, float curUbShots)
        {
            if (Time.unscaledTime - _bayonetLastSwingTime < BAYONET_COOLDOWN) return;
            bool zh = LanguageRegistry.IsCurrentChinese();
            try
            {
                if (!player.HasEnergy(BAYONET_ENERGY_COST))
                {
                    SystemNotificationPanel.ShowNotificationSafe(zh ? "【体力不足】无法发动刺刀突刺。" : "[Low Stamina] Cannot bayonet thrust.", true);
                    return;
                }
                player.CostEnergy(BAYONET_ENERGY_COST);
            }
            catch { }

            _bayonetLastSwingTime = Time.unscaledTime;
            DeductUnderbarrelDurability(rw, Phase2PilotContent.IdPartUbM9Bayonet, curUbShots, BAYONET_DUR_COST);

            ResolveMuzzleTransform(rw, out Vector2 muzzlePos, out Vector2 gunFwd, out float wz, out int layer, out int sortId, out int order);
            Vector2 pPos = (Vector2)player.transform.position;
            Vector2 dir = ResolveSmartAimDirection(player, pPos, gunFwd, out _);

            // 短促前探位移手感（安全限幅 0.16m，不穿墙）
            try
            {
                var hitsWall = Physics2D.RaycastAll(pPos + new Vector2(0f, 0.2f), dir, 0.35f);
                bool wallBlocked = false;
                if (hitsWall != null)
                {
                    for (int i = 0; i < hitsWall.Length; i++)
                    {
                        if (IsBlockingEnvironmentCollider(hitsWall[i].collider)) { wallBlocked = true; break; }
                    }
                }
                if (!wallBlocked && rw.transform != null)
                {
                    // 仅轻推角色外力并触发武器视觉火花线
                    player.extraVelocity += dir * 3.8f;
                }
            }
            catch { }

            EmitBayonetThrustFxAndAudio(muzzlePos, dir, wz, layer, sortId, order);

            try
            {
                var cd = player != null ? player.characterData : null;
                float meleeAttrMul = cd != null ? ResolveSkillDamageMultiplier(cd.meleeAttackDamageGain, 0.5f, 4.0f) : 1.0f;
                float meleePerkMul = cd != null ? ResolveSkillDamageMultiplier(cd.perk_meleeWeaponDamageGain, 0.5f, 4.0f) : 1.0f;
                float meleeSkillMul = cd != null ? ResolveSkillDamageMultiplier(cd.skillProperty_meleeDamageFloat, 0.5f, 4.0f) : 1.0f;
                float cfgDmgScale = ZedArsenalPlugin.CfgGlobalGunDamageScale != null
                    ? Mathf.Clamp(ZedArsenalPlugin.CfgGlobalGunDamageScale.Value, 0.1f, 10.0f)
                    : 1.0f;
                float meleeCritRate = cd != null ? Mathf.Clamp(0.10f + Mathf.Max(0f, cd.skillProperty_MeleeCritFloat), 0f, 0.85f) : 0.10f;

                var cols = Physics2D.OverlapCircleAll(pPos + dir * 1.15f, BAYONET_RANGE);
                if (cols != null && cols.Length > 0)
                {
                    var hitSet = new HashSet<IntPtr>();
                    hitSet.Add(player.Pointer);
                    int struckCount = 0;
                    for (int i = 0; i < cols.Length && struckCount < 3; i++)
                    {
                        var col = cols[i];
                        if (col == null) continue;
                        var ch = col.GetComponentInParent<BasicCharacterController>();
                        if (ch == null || !hitSet.Add(ch.Pointer)) continue;
                        if (!IsValidGrenadeEnemy(player, ch, player.standVz)) continue;

                        Vector2 tPos = (Vector2)ch.transform.position;
                        Vector2 delta = tPos - pPos;
                        float dist = delta.magnitude;
                        if (dist > BAYONET_RANGE + 0.3f) continue;
                        if (dist > 0.25f && Vector2.Angle(dir, delta / dist) > BAYONET_HALF_ANGLE_DEG) continue;

                        struckCount++;
                        var bp = ch.characterBodyParts != null && ch.characterBodyParts.Length > 0 ? ch.characterBodyParts[0] : null;
                        float traitScale = 1.0f;
                        try { if (player != null) traitScale = Mathf.Clamp(PlayerTraits.OutgoingDamageScale(player, ch), 0.25f, 4.0f); } catch { }
                        float critMul = (meleeCritRate > 0f && UnityEngine.Random.value < meleeCritRate) ? 1.60f : 1.0f;
                        float hitDmg = Mathf.Clamp(BAYONET_DAMAGE * meleeAttrMul * meleePerkMul * meleeSkillMul * traitScale * critMul * cfgDmgScale, 80f, 3600f);
                        try
                        {
                            ch.TryInterruptMeleeWindup();
                            ch.OnDirectedHit(hitDmg, tPos, dir * 280f, bp, 1.50f, true, false, true, true, 3);
                            ch.KnifeAudioAndBlood();
                            // 按 AddBuff_Overlay 实证时间单位（游戏天数 1.0f = 1天；约1游戏小时流血 + 36游戏分钟重击迟缓）
                            ch.AddBuff_Overlay(BUFF_BLEED_ID, 0.0417f);
                            ch.AddBuff_Overlay(BUFF_INJURED_SLOW_ID, 0.0250f);
                        }
                        catch { }
                    }
                }
            }
            catch { }

            try { GameController.instance?.PlayerNoise(new Vector3(muzzlePos.x, muzzlePos.y, 0f), 4f, false, true, ZedZone.Net.NetZLayers.LocalZLevel(), player); } catch { }
            ArsenalNetSync.BroadcastUnderbarrelAction(ArsenalNetSync.UB_ACTION_BAYONET, muzzlePos, dir, 0f);
        }

        private static void EmitBayonetThrustFxAndAudio(Vector2 muzzlePos, Vector2 dir, float wz, int layer, int sortId, int order)
        {
            Vector2 normDir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector2.right;
            ArsenalCrossoverVfx.EmitSharedSparkBurst(muzzlePos + normDir * 0.28f, wz, normDir, 9, 26f, 3.8f, 7.2f,
                new Color32(236, 248, 255, 255), 0.05f, 0.09f, 0.14f, layer, sortId, order + 6);
            ArsenalCrossoverVfx.SpawnRingPulse(muzzlePos + normDir * 0.45f, wz, new Color(0.92f, 0.96f, 1.0f, 0.65f),
                0.15f, 0.85f, 0.16f, layer, sortId, order + 5);
            PlayWorldClipSafe(AudioController.instance?.knifeClip, muzzlePos, 0.90f, AudioSpatial.Small);
        }

        // ======================================================================
        // 9. 光学真切倍 & 可见折叠枪托切换
        // ======================================================================

        private static bool TryGetZoomStages(int aimerPartId, out ZoomStage[] stages)
        {
            if (IsCustomId(aimerPartId, Phase2PilotContent.IdPartOpticVudu1_10x))
            {
                stages = VuduZoomStages;
                return true;
            }
            if (IsCustomId(aimerPartId, Phase2PilotContent.IdPartLpvo1_6x))
            {
                stages = RazorZoomStages;
                return true;
            }
            if (IsCustomId(aimerPartId, Phase2PilotContent.IdPartHoloG33))
            {
                stages = ExpsG33ZoomStages;
                return true;
            }
            stages = null;
            return false;
        }

        private static int GetStoredScopeZoomIndex(ItemData wd, int stageCount)
        {
            if (wd == null || stageCount <= 1) return 0;
            try
            {
                string raw = wd.GetProperty(PROP_SCOPE_ZOOM_IDX);
                if (!string.IsNullOrEmpty(raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
                {
                    return Mathf.Clamp(v, 0, stageCount - 1);
                }
            }
            catch { }
            return stageCount - 1; // 默认满倍开镜习惯（如 10X / 6X / 3X），按 V 循环降 1X 再升
        }

        private static void TryCycleScopeMagnification(HumanCharacterController player, BasicRangedWeapon rw)
        {
            if (rw == null || rw.weaponData == null) return;
            var wd = rw.weaponData;
            int aimId = GetVanillaSlotPartId(wd, GunPartType.Aimer, out float aimShots);
            if (aimId <= 0 || aimShots <= 0f || !TryGetZoomStages(aimId, out var stages)) return;

            int curIdx = GetStoredScopeZoomIndex(wd, stages.Length);
            int nextIdx = (curIdx + 1) % stages.Length;
            wd.SetProperty(PROP_SCOPE_ZOOM_IDX, nextIdx.ToString(CultureInfo.InvariantCulture));

            var st = stages[nextIdx];
            rw.RefreshWeaponAttrs();
            rw.sniperScopeView = st.SniperView;
            rw.sniperScopeMagnification = st.Magnification;
            rw.sniperScopeViewSize = st.ViewSize;

            try
            {
                var cc = CameraControl.instance;
                if (cc != null && cc.IsSniperScopeActive)
                {
                    if (st.SniperView)
                    {
                        cc.OpenSniperScope(st.Magnification, st.ViewSize);
                        cc.UpdateScopeZoomScale();
                    }
                    else if (cc.sniperScopeEffect != null)
                    {
                        cc.sniperScopeEffect.SetActive(false);
                    }
                }
            }
            catch { }

            PlayUiClipSafe(AudioController.instance?.aimingScopeClip ?? AudioController.instance?.switchClickClip, (Vector2)player.transform.position, 0.72f);
            bool zh = LanguageRegistry.IsCurrentChinese();
            SystemNotificationPanel.ShowNotificationSafe(
                zh ? $"【光学变倍切换】当前倍率：{st.Label}" : $"[Optic Zoom] {st.Label}", true);
        }

        private static void ToggleWeaponStockFold(ItemData wd, HumanCharacterController player)
        {
            if (wd == null || !IsWeaponStockFoldable(wd)) return;
            bool nextFolded = !IsWeaponStockFolded(wd);
            try { wd.SetProperty(PROP_STOCK_FOLDED, nextFolded ? "1" : "0"); } catch { }

            try { ItemManager.ClearItemDataSpriteCache(); } catch { }
            try
            {
                if (player != null && player.rangedWeapon != null && player.rangedWeapon.weaponData != null && player.rangedWeapon.weaponData.Pointer == wd.Pointer)
                {
                    player.rangedWeapon.RefreshWeaponSprite();
                    player.rangedWeapon.RefreshWeaponAttrs();
                    player.RefreshEquippedItemVisuals(wd);
                }
                else if (player != null)
                {
                    player.RefreshEquippedItemVisuals(wd);
                }
            }
            catch { }

            PlayUiClipSafe(AudioController.instance?.changeWeaponPartClip ?? AudioController.instance?.switchClickClip,
                player != null ? (Vector2)player.transform.position : Vector2.zero, 0.78f);

            bool zh = LanguageRegistry.IsCurrentChinese();
            SystemNotificationPanel.ShowNotificationSafe(
                zh ? $"【折叠枪托】{(nextFolded ? "已折叠（+8% 移速 / 近墙不压枪）" : "已展开（恢复满额精准稳定）")}"
                   : $"[Folding Stock] {(nextFolded ? "FOLDED (+8% move / CQB wall clearance)" : "EXTENDED (full stability)")}",
                true);
            ArsenalNetSync.MarkLocalStateDirty();
        }

        // ======================================================================
        // 远端 4 号专线纯视觉下挂与折叠托同步入口（VisualOnly = true）
        // ======================================================================

        private static void ResolveLocalRenderContextForRemote(out int layer, out int sortId, out int order, out float wz)
        {
            layer = 0;
            sortId = 0;
            order = 18;
            wz = 0f;
            try
            {
                var p = GameController.instance?.playerCharacter;
                if (p == null) return;
                wz = p.transform.position.z;
                layer = p.gameObject.layer;
                var rw = p.rangedWeapon;
                var sr = rw != null ? rw.weaponSpriteRenderer : p.GetComponentInChildren<SpriteRenderer>();
                if (sr != null)
                {
                    layer = sr.gameObject.layer;
                    sortId = sr.sortingLayerID;
                    order = sr.sortingOrder + 2;
                    wz = sr.transform.position.z;
                }
            }
            catch { }
        }

        internal static void SpawnRemoteM203Grenade(Vector2 spawnPos, Vector2 aimDir, float targetDist, sbyte zLevel)
        {
            ResolveLocalRenderContextForRemote(out int layer, out int sortId, out int order, out float wz);
            LaunchM203GrenadeInternal(spawnPos, aimDir, targetDist, wz, layer, sortId, order, null, 0, zLevel, visualOnly: true);
        }

        internal static void SpawnRemoteMasterkeyVisual(Vector2 spawnPos, Vector2 aimDir, sbyte zLevel)
        {
            ResolveLocalRenderContextForRemote(out int layer, out int sortId, out int order, out float wz);
            Vector2 normDir = aimDir.sqrMagnitude > 0.001f ? aimDir.normalized : Vector2.right;
            EmitMasterkeyMuzzleFxAndAudio(spawnPos, normDir, wz, layer, sortId, order);
        }

        internal static void PlayRemoteBayonetVisual(Vector2 muzzlePos, Vector2 dir, sbyte zLevel)
        {
            ResolveLocalRenderContextForRemote(out int layer, out int sortId, out int order, out float wz);
            EmitBayonetThrustFxAndAudio(muzzlePos, dir, wz, layer, sortId, order);
        }

        internal static void ApplyRemoteStockFoldState(HumanCharacterController remoteHc, bool stockFolded)
        {
            if (remoteHc == null) return;
            var rw = remoteHc.rangedWeapon;
            var wd = rw != null ? rw.weaponData : null;
            if (rw == null || wd == null || !IsWeaponStockFoldable(wd)) return;
            if (IsWeaponStockFolded(wd) == stockFolded) return;
            try
            {
                wd.SetProperty(PROP_STOCK_FOLDED, stockFolded ? "1" : "0");
                rw.RefreshWeaponSprite();
            }
            catch { }
        }

        // ======================================================================
        // 10. Harris 两脚架 / Perst-4 致盲 / 测距激光与智能火控扫描
        // ======================================================================

        private static void TickHarrisBipod(HumanCharacterController player, BasicRangedWeapon rw, float dt)
        {
            int ubId = UnderbarrelSystem.GetInstalledUnderbarrelId(rw.weaponData);
            float ubShots = ubId > 0 ? UnderbarrelSystem.GetInstalledUnderbarrelShots(rw.weaponData, ubId) : 0f;
            bool hasBipod = ubShots > 0f && IsCustomId(ubId, Phase2PilotContent.IdPartBipodHeavy);
            if (!hasBipod)
            {
                ResetBipodState(rw);
                return;
            }

            if (rw.Pointer != _bipodWeaponPtr)
            {
                ResetBipodState(rw);
                _bipodWeaponPtr = rw.Pointer;
                _bipodBaseRecoil = rw.recoilIntensityFloat;
                _bipodBaseAccuracy = rw.accuracyFloat;
            }

            float spdSq = player.realVelocity.sqrMagnitude;
            if (spdSq < 0.04f)
            {
                _bipodStillTime += dt;
                if (!_bipodDeployed && _bipodStillTime >= 0.40f)
                {
                    _bipodDeployed = true;
                    _bipodBaseRecoil = rw.recoilIntensityFloat;
                    _bipodBaseAccuracy = rw.accuracyFloat;
                    rw.recoilIntensityFloat = _bipodBaseRecoil * 0.65f;
                    rw.accuracyFloat = _bipodBaseAccuracy * 0.72f;
                }
            }
            else if (spdSq > 0.1225f)
            {
                if (_bipodDeployed)
                {
                    RestoreBipodStats(rw);
                }
                _bipodStillTime = 0f;
            }
        }

        private static void RestoreBipodStats(BasicRangedWeapon rw)
        {
            if (_bipodDeployed && rw != null && rw.Pointer == _bipodWeaponPtr)
            {
                rw.recoilIntensityFloat = _bipodBaseRecoil;
                rw.accuracyFloat = _bipodBaseAccuracy;
            }
            _bipodDeployed = false;
            _bipodStillTime = 0f;
        }

        private static void ResetBipodState(BasicRangedWeapon rw)
        {
            if (_bipodDeployed && rw != null) RestoreBipodStats(rw);
            _bipodDeployed = false;
            _bipodStillTime = 0f;
            _bipodWeaponPtr = IntPtr.Zero;
        }

        private static void TickPerst4Blind(HumanCharacterController player, BasicRangedWeapon rw)
        {
            int ubId = UnderbarrelSystem.GetInstalledUnderbarrelId(rw.weaponData);
            if (!IsCustomId(ubId, Phase2PilotContent.IdPartLightPerst4Green)) return;
            if (UnderbarrelSystem.GetInstalledUnderbarrelShots(rw.weaponData, ubId) <= 0f) return;
            bool lightOn = false;
            try
            {
                string lRaw = rw.weaponData.GetProperty("za_ub_light");
                if (lRaw == "1") lightOn = true;
                else
                {
                    var lTf = rw.transform.Find("ZedArsenal_X400Light");
                    lightOn = lTf != null && lTf.gameObject.activeInHierarchy;
                }
            }
            catch { }
            if (!lightOn) return;

            float now = Time.unscaledTime;
            if (_perstBlindCooldowns.Count > 64)
            {
                _tempPurgeKeys.Clear();
                foreach (var kv in _perstBlindCooldowns)
                {
                    if (now >= kv.Value) _tempPurgeKeys.Add(kv.Key);
                }
                for (int i = 0; i < _tempPurgeKeys.Count; i++) _perstBlindCooldowns.Remove(_tempPurgeKeys[i]);
            }

            ResolveMuzzleTransform(rw, out Vector2 muzzlePos, out Vector2 fwd, out float wz, out int layer, out int sortId, out int order);
            try
            {
                var cols = Physics2D.OverlapCircleAll(muzzlePos + fwd * 3.6f, 4.2f);
                if (cols == null || cols.Length == 0) return;

                for (int i = 0; i < cols.Length; i++)
                {
                    var col = cols[i];
                    if (col == null) continue;
                    var ch = col.GetComponentInParent<BasicCharacterController>();
                    if (ch == null || !IsValidGrenadeEnemy(player, ch, player.standVz)) continue;

                    if (_perstBlindCooldowns.TryGetValue(ch.Pointer, out float readyAt) && now < readyAt) continue;

                    Vector2 delta = (Vector2)ch.transform.position - muzzlePos;
                    float dist = delta.magnitude;
                    if (dist < 0.35f || dist > 7.5f) continue;
                    if (Vector2.Angle(fwd, delta / dist) > 18f) continue;

                    _perstBlindCooldowns[ch.Pointer] = now + 6.0f;
                    try
                    {
                        ch.TryInterruptMeleeWindup();
                        ch.AddBuff_Overlay(BUFF_INJURED_SLOW_ID, 0.0045f);
                        ArsenalCrossoverVfx.SpawnRingPulse((Vector2)ch.transform.position, wz, new Color(0.55f, 1.0f, 0.68f, 0.65f),
                            0.12f, 0.60f, 0.16f, layer, sortId, order + 4);
                    }
                    catch { }
                }
            }
            catch { }
        }

        private static void TickUnderbarrelLaserSync(BasicRangedWeapon rw)
        {
            if (rw == null || rw.laserGO == null) return;
            try
            {
                var lpe = rw.laserGO.GetComponent<LaserPointerEffect>();
                if (lpe != null && lpe.endPointSpriteRenderer != null)
                {
                    float pulse = 1.15f + 0.12f * Mathf.Sin(Time.unscaledTime * 8f);
                    lpe.endPointSpriteRenderer.transform.localScale = new Vector3(pulse, pulse, 1f);
                }
            }
            catch { }
        }

        private static void TickRangefinderAndSmartHudHelper(HumanCharacterController player, BasicRangedWeapon rw, bool weaponReady)
        {
            _rfLastDist = -1f;
            _rfLastZone = 0;
            _smartFcNearEnemyDist = -1f;

            if (!weaponReady || rw == null || rw.weaponData == null)
            {
                HideRangefinderLaser();
                return;
            }

            int aimId = GetVanillaSlotPartId(rw.weaponData, GunPartType.Aimer, out float aimShots);
            bool hasRangefinder = aimShots > 0f && IsCustomId(aimId, Phase2PilotContent.IdPartOpticRangefinderDot);
            bool hasSmartFc = aimShots > 0f && IsCustomId(aimId, Phase2PilotContent.IdPartIndOpticSmartFc);

            if (!hasRangefinder && !hasSmartFc)
            {
                HideRangefinderLaser();
                return;
            }

            ResolveMuzzleTransform(rw, out Vector2 startPos, out Vector2 fwd, out float wz, out int layer, out int sortId, out int order);
            float effRange = Mathf.Max(6f, rw.fireRange * (rw.fireRangeFloat > 0.05f ? rw.fireRangeFloat : 1f));
            float scanMax = Mathf.Clamp(effRange * 1.4f, 22f, 45f);

            float hitDist = scanMax;
            var hits = Physics2D.RaycastAll(startPos, fwd, scanMax);
            if (hits != null && hits.Length > 0)
            {
                for (int i = 0; i < hits.Length; i++)
                {
                    var col = hits[i].collider;
                    if (col == null || col.isTrigger) continue;

                    var ch = col.GetComponentInParent<BasicCharacterController>();
                    if (ch != null)
                    {
                        if (ch.Pointer == player.Pointer) continue;
                        if (hits[i].distance < hitDist) hitDist = hits[i].distance;
                        continue;
                    }

                    if (IsBlockingEnvironmentCollider(col) && hits[i].distance < hitDist)
                    {
                        hitDist = hits[i].distance;
                    }
                }
            }

            if (hasRangefinder)
            {
                _rfLastDist = hitDist;
                _rfLastZone = hitDist <= effRange * 0.65f ? 1 : (hitDist <= effRange ? 2 : 3);
                EnsureRangefinderLine();
                if (_rangefinderGo != null && _rangefinderLr != null)
                {
                    if (!_rangefinderGo.activeSelf) _rangefinderGo.SetActive(true);
                    _rangefinderGo.layer = layer;
                    _rangefinderLr.sortingLayerID = sortId;
                    _rangefinderLr.sortingOrder = order + 2;
                    Vector2 endPos = startPos + fwd * hitDist;
                    _rangefinderLr.SetPosition(0, new Vector3(startPos.x, startPos.y, wz));
                    _rangefinderLr.SetPosition(1, new Vector3(endPos.x, endPos.y, wz));
                    Color lc = _rfLastZone == 1
                        ? new Color(0.28f, 0.98f, 0.45f, 0.52f)
                        : (_rfLastZone == 2 ? new Color(1.00f, 0.78f, 0.24f, 0.50f) : new Color(1.00f, 0.28f, 0.24f, 0.48f));
                    _rangefinderLr.startColor = lc;
                    _rangefinderLr.endColor = new Color(lc.r, lc.g, lc.b, 0.20f);
                }
            }
            else
            {
                HideRangefinderLaser();
            }

            if (hasSmartFc)
            {
                _smartFcNearEnemyDist = hitDist;
            }
        }

        private static void EnsureRangefinderLine()
        {
            if (_rangefinderGo != null && _rangefinderLr != null) return;
            try
            {
                _rangefinderGo = new GameObject("ZA_RangefinderLaser");
                _rangefinderGo.hideFlags = HideFlags.HideAndDontSave;
                UnityEngine.Object.DontDestroyOnLoad(_rangefinderGo);
                _rangefinderLr = _rangefinderGo.AddComponent<LineRenderer>();
                _rangefinderLr.useWorldSpace = true;
                _rangefinderLr.positionCount = 2;
                _rangefinderLr.startWidth = 0.025f;
                _rangefinderLr.endWidth = 0.015f;
                var sh = Shader.Find("Sprites/Default");
                if (sh != null)
                {
                    _rangefinderMat = new Material(sh);
                    _rangefinderMat.hideFlags = HideFlags.HideAndDontSave;
                    _rangefinderLr.sharedMaterial = _rangefinderMat;
                    _pinnedAssets.Add(_rangefinderMat);
                }
            }
            catch { }
        }

        private static void HideRangefinderLaser()
        {
            if (_rangefinderGo != null && _rangefinderGo.activeSelf)
            {
                _rangefinderGo.SetActive(false);
            }
        }

        // ======================================================================
        // 11. 无阻挡战术微 HUD（纯 Overlay 无 GraphicRaycaster）
        // ======================================================================

        private static void UpdateTacticalHud(HumanCharacterController player, BasicRangedWeapon rw, bool weaponReady)
        {
            bool enabledCfg = ZedArsenalPlugin.CfgShowTacticalHud == null || ZedArsenalPlugin.CfgShowTacticalHud.Value;
            if (!enabledCfg || !weaponReady || rw == null || rw.weaponData == null || IsAnyUiScreenBlockingHud())
            {
                HideHud();
                return;
            }

            var wd = rw.weaponData;
            bool zh = LanguageRegistry.IsCurrentChinese();
            int ubId = UnderbarrelSystem.GetInstalledUnderbarrelId(wd);
            float ubShots = ubId > 0 ? UnderbarrelSystem.GetInstalledUnderbarrelShots(wd, ubId) : 0f;
            int aimId = GetVanillaSlotPartId(wd, GunPartType.Aimer, out float aimShots);

            bool hasM203 = IsCustomId(ubId, Phase2PilotContent.IdPartUbM203Gl);
            bool hasMk = IsCustomId(ubId, Phase2PilotContent.IdPartUbMasterkey);
            bool hasBayo = IsCustomId(ubId, Phase2PilotContent.IdPartUbM9Bayonet);
            bool hasBipod = ubShots > 0f && IsCustomId(ubId, Phase2PilotContent.IdPartBipodHeavy);
            bool hasZoom = aimId > 0 && aimShots > 0f && TryGetZoomStages(aimId, out var zoomStages);
            bool hasRf = _rfLastDist > 0f;
            bool hasSmartFc = _smartFcNearEnemyDist > 0f;
            bool hasFold = IsWeaponStockFoldable(wd);
            bool hasAcogPso = aimId > 0 && aimShots > 0f && (IsCustomId(aimId, Phase2PilotContent.IdPartOpticAcog4x) || IsCustomId(aimId, Phase2PilotContent.IdPartOpticPso1_4x));
            bool hasChargeHud = ArsenalDynamicWeaponsV2Controller.TryGetChargeHudSnapshot(rw, out var chSnap) && chSnap.IsChargeWeapon;

            if (!hasChargeHud && !hasM203 && !hasMk && !hasBayo && !hasBipod && !hasZoom && !hasRf && !hasSmartFc && !hasFold && !hasAcogPso)
            {
                HideHud();
                return;
            }

            EnsureHudCreated(zh);
            if (_hudCanvasGo == null) return;
            if (!_hudCanvasGo.activeSelf) _hudCanvasGo.SetActive(true);
            if (_hudBoxGo != null && !_hudBoxGo.activeSelf) _hudBoxGo.SetActive(true);

            string title = "";
            string line1 = "";
            string line2 = "";
            float fillRatio = -1f;
            Color fillCol = new Color(0.95f, 0.72f, 0.22f, 1f);

            string ubKeyLbl = GetHotkeyLabel(ZedArsenalPlugin.CfgUnderbarrelPrimaryKey?.Value ?? KeyCode.Mouse4);

            if (hasChargeHud)
            {
                string wTag = chSnap.IsPlasma ? (zh ? "PLX-9 等离子炮" : "PLX-9 PLASMA") : (zh ? "M-99 电磁高斯" : "M-99 GAUSS");
                string mTag = chSnap.IsUnsafeMode ? (zh ? "过载 UNSAFE" : "UNSAFE") : (zh ? "安全 SAFE" : "SAFE");
                title = $"{wTag} · {mTag}";

                if (chSnap.InOverheatLock)
                {
                    line1 = zh ? $"过热散热锁定中 {chSnap.LockRemainingSec:0.0}s" : $"OVERHEAT LOCK {chSnap.LockRemainingSec:0.0}s";
                    fillRatio = Mathf.Clamp01(chSnap.LockRemainingSec / 2.4f);
                    fillCol = new Color(0.94f, 0.24f, 0.24f, 1f);
                }
                else if (chSnap.InCritWindow)
                {
                    bool blink = ((int)(Time.unscaledTime * 14f) % 2) == 0;
                    line1 = zh ? $"!! 临界红警 快松手 {chSnap.CritRemainingSec:0.00}s !!" : $"!! RELEASE NOW {chSnap.CritRemainingSec:0.00}s !!";
                    fillRatio = chSnap.CritTotalSec > 0.01f ? Mathf.Clamp01(chSnap.CritRemainingSec / chSnap.CritTotalSec) : 1f;
                    fillCol = blink ? new Color(1.0f, 0.16f, 0.22f, 1f) : new Color(1.0f, 0.76f, 0.22f, 1f);
                }
                else if (chSnap.IsCharging)
                {
                    int pct = Mathf.RoundToInt(chSnap.ChargeRatio * 100f);
                    line1 = chSnap.IsUnsafeMode
                        ? (zh ? $"蓄力 {pct}%  (松手发射 / 满100%警戒)" : $"CHARGING {pct}% (UNSAFE 100%)")
                        : (zh ? $"蓄力 {pct}%  (安全上限 75%)" : $"CHARGING {pct}% (SAFE CAP 75%)");
                    fillRatio = Mathf.Clamp01(chSnap.ChargeRatio);
                    fillCol = (chSnap.IsUnsafeMode && chSnap.ChargeRatio > 0.75f)
                        ? new Color(0.94f, 0.34f, 1.0f, 1f)
                        : new Color(0.28f, 0.90f, 1.0f, 1f);
                }
                else
                {
                    line1 = chSnap.IsUnsafeMode
                        ? (zh ? "按住左键蓄力松射 · 快慢机切回安全" : "HOLD LMB CHARGE · SELECTOR SAFE")
                        : (zh ? "按住左键蓄力松射 · 快慢机解除保险" : "HOLD LMB CHARGE · SELECTOR UNSAFE");
                    fillRatio = chSnap.IsUnsafeMode ? 1.0f : 0.75f;
                    fillCol = chSnap.IsUnsafeMode
                        ? new Color(0.84f, 0.36f, 0.96f, 0.78f)
                        : new Color(0.28f, 0.80f, 0.92f, 0.78f);
                }
            }
            else if (hasM203)
            {
                int cur = GetStoredUnderbarrelAmmo(wd, ubId);
                title = zh ? "下挂 M203 · 40mm榴弹" : "M203 · 40MM GL";
                if (ubShots <= 0f)
                {
                    line1 = zh ? "状态：已损坏" : "STATUS: BROKEN";
                    fillRatio = 0f;
                    fillCol = new Color(0.86f, 0.26f, 0.24f, 1f);
                }
                else if (_ubReload != null && _ubReload.WeaponPtr == rw.Pointer && _ubReload.Kind == UbReloadKind.M203Single)
                {
                    float pct = Mathf.Clamp01(_ubReload.Elapsed / _ubReload.Duration);
                    line1 = zh ? $"装填中... {Mathf.RoundToInt(pct * 100f)}%" : $"RELOADING {Mathf.RoundToInt(pct * 100f)}%";
                    fillRatio = pct;
                    fillCol = new Color(0.98f, 0.78f, 0.24f, 1f);
                }
                else
                {
                    line1 = cur > 0
                        ? (zh ? $"待发: 1/1  [{ubKeyLbl}] 发射" : $"READY: 1/1  [{ubKeyLbl}] FIRE")
                        : (zh ? $"空膛: 0/1  [{ubKeyLbl}] 手动装弹" : $"EMPTY: 0/1  [{ubKeyLbl}] RELOAD");
                    fillRatio = cur > 0 ? 1f : 0f;
                    fillCol = cur > 0 ? new Color(0.32f, 0.90f, 0.45f, 1f) : new Color(0.92f, 0.36f, 0.28f, 1f);
                }
            }
            else if (hasMk)
            {
                int cur = GetStoredUnderbarrelAmmo(wd, ubId);
                title = zh ? "下挂 Masterkey · 12G破门霰" : "MASTERKEY · 12G";
                if (ubShots <= 0f)
                {
                    line1 = zh ? "状态：已损坏" : "STATUS: BROKEN";
                    fillRatio = 0f;
                    fillCol = new Color(0.86f, 0.26f, 0.24f, 1f);
                }
                else if (_ubReload != null && _ubReload.WeaponPtr == rw.Pointer && _ubReload.Kind == UbReloadKind.MasterkeyShell)
                {
                    float pct = Mathf.Clamp01(_ubReload.Elapsed / _ubReload.Duration);
                    line1 = zh ? $"塞弹中 ({cur}/{MASTERKEY_MAX_AMMO})..." : $"LOADING ({cur}/{MASTERKEY_MAX_AMMO})...";
                    fillRatio = (cur + pct) / MASTERKEY_MAX_AMMO;
                    fillCol = new Color(0.98f, 0.78f, 0.24f, 1f);
                }
                else
                {
                    line1 = cur > 0
                        ? (zh ? $"余弹: {cur}/{MASTERKEY_MAX_AMMO}  [{ubKeyLbl}] 击发" : $"SHELLS: {cur}/{MASTERKEY_MAX_AMMO}  [{ubKeyLbl}] FIRE")
                        : (zh ? $"空管: 0/{MASTERKEY_MAX_AMMO}  [{ubKeyLbl}] 手动填装" : $"EMPTY: 0/{MASTERKEY_MAX_AMMO}  [{ubKeyLbl}] LOAD");
                    fillRatio = (float)cur / MASTERKEY_MAX_AMMO;
                    fillCol = cur > 0 ? new Color(0.34f, 0.90f, 0.46f, 1f) : new Color(0.92f, 0.36f, 0.28f, 1f);
                }
            }
            else if (hasBayo)
            {
                title = zh ? "枪口 M9 战术刺刀" : "M9 TACTICAL BAYONET";
                float remCd = Mathf.Max(0f, BAYONET_COOLDOWN - (Time.unscaledTime - _bayonetLastSwingTime));
                if (ubShots <= 0f)
                {
                    line1 = zh ? "状态：已损坏" : "BROKEN";
                    fillRatio = 0f;
                }
                else if (remCd > 0.02f)
                {
                    line1 = zh ? $"突刺冷却中 {remCd:F1}s" : $"COOLDOWN {remCd:F1}s";
                    fillRatio = 1f - Mathf.Clamp01(remCd / BAYONET_COOLDOWN);
                    fillCol = new Color(0.92f, 0.68f, 0.24f, 1f);
                }
                else
                {
                    line1 = zh ? $"就绪 [{ubKeyLbl}] 流血突刺" : $"READY [{ubKeyLbl}] THRUST";
                    fillRatio = 1f;
                    fillCol = new Color(0.45f, 0.94f, 0.85f, 1f);
                }
            }
            else if (hasBipod)
            {
                title = zh ? "Harris 重型两脚架" : "HARRIS BIPOD";
                if (_bipodDeployed)
                {
                    line1 = zh ? "架枪已展开 (稳度飙升)" : "BIPOD DEPLOYED";
                    fillRatio = 1f;
                    fillCol = new Color(0.36f, 0.94f, 0.50f, 1f);
                }
                else
                {
                    float w = Mathf.Clamp01(_bipodStillTime / 0.40f);
                    line1 = w > 0.05f ? (zh ? "静止贴地架枪中..." : "DEPLOYING...") : (zh ? "静止 0.4s 自动展开" : "HOLD STILL TO DEPLOY");
                    fillRatio = w;
                    fillCol = new Color(0.95f, 0.72f, 0.24f, 1f);
                }
            }

            // 副行拼装（光学倍率 / 测距 / 折叠托）
            var l2Parts = new List<string>(3);
            if (hasZoom && TryGetZoomStages(aimId, out var zs))
            {
                int zIdx = GetStoredScopeZoomIndex(wd, zs.Length);
                string zKeyLbl = GetHotkeyLabel(ZedArsenalPlugin.CfgScopeZoomCycleKey?.Value ?? KeyCode.V);
                l2Parts.Add($"[{zKeyLbl}] {zs[zIdx].Label}");
            }
            if (hasRf)
            {
                string zTag = _rfLastZone == 1 ? (zh ? "最佳" : "OPT") : (_rfLastZone == 2 ? (zh ? "衰减" : "FALL") : (zh ? "超距" : "OUT"));
                l2Parts.Add($"{_rfLastDist:F1}m ({zTag})");
            }
            else if (hasSmartFc)
            {
                int loaded = 0;
                try { loaded = BasicRangedWeapon.GetLoadedAmmo(wd); } catch { }
                int maxCap = rw.weaponAttr != null ? Mathf.Max(1, rw.weaponAttr.magazineSize) : 30;
                string ammoWarn = loaded <= Mathf.Max(2, maxCap / 5) ? (zh ? "低弹!" : "LOW!") : $"{loaded}";
                l2Parts.Add($"FC {_smartFcNearEnemyDist:F1}m · {ammoWarn}");
            }
            else if (hasAcogPso)
            {
                l2Parts.Add(IsCustomId(aimId, Phase2PilotContent.IdPartOpticAcog4x)
                    ? (zh ? "氚光 4X" : "TRITIUM 4X")
                    : (zh ? "PSO 测距 4X" : "PSO-1 4X"));
            }
            if (hasFold)
            {
                bool folded = IsWeaponStockFolded(wd);
                string fKeyLbl = GetHotkeyLabel(ZedArsenalPlugin.CfgStockFoldToggleKey?.Value ?? KeyCode.X);
                l2Parts.Add(zh ? $"[{fKeyLbl}] 托:{(folded ? "折" : "展")}" : $"[{fKeyLbl}] {(folded ? "FLD" : "EXT")}");
            }

            line2 = string.Join("  |  ", l2Parts);
            if (string.IsNullOrEmpty(title))
            {
                title = zh ? "战术配件状态" : "TACTICAL OPTIC / STOCK";
                line1 = line2;
                line2 = "";
            }

            if (_hudTitleText != null) _hudTitleText.text = title;
            if (_hudLine1Text != null) _hudLine1Text.text = line1;
            if (_hudLine2Text != null) _hudLine2Text.text = line2;

            if (_hudBarBgImg != null && _hudBarFillRt != null && _hudBarFillImg != null)
            {
                bool showBar = fillRatio >= 0f;
                if (_hudBarBgImg.gameObject.activeSelf != showBar) _hudBarBgImg.gameObject.SetActive(showBar);
                if (showBar)
                {
                    _hudBarFillRt.anchorMax = new Vector2(Mathf.Clamp01(fillRatio), 1f);
                    _hudBarFillImg.color = fillCol;
                }
            }
        }

        private static bool IsAnyUiScreenBlockingHud()
        {
            if (ArsenalArmorModifyUI.IsOpen || ArsenalDevSupplyUI.IsOpen) return true;
            try { if (PlayerPanel._instance != null && PlayerPanel._instance.gameObject != null && PlayerPanel._instance.gameObject.activeInHierarchy) return true; } catch { }
            return false;
        }

        private static void EnsureHudCreated(bool zh)
        {
            int langKey = zh ? 1 : 0;
            if (_hudCanvasGo != null && _hudLastBuildLang == langKey) return;
            if (_hudCanvasGo != null)
            {
                UnityEngine.Object.Destroy(_hudCanvasGo);
                _hudCanvasGo = null;
            }
            _hudLastBuildLang = langKey;

            Font font = ResolveUiFont();
            _hudCanvasGo = new GameObject("ZA_TacticalV2HudCanvas");
            _hudCanvasGo.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(_hudCanvasGo);

            var canvas = _hudCanvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 180;

            var scaler = _hudCanvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // 纯提示 HUD，严禁挂 GraphicRaycaster，所有子组件关闭 raycastTarget 防挡鼠标操作
            var boxGo = new GameObject("TacticalHudBox");
            _hudBoxGo = boxGo;
            var boxRt = boxGo.AddComponent<RectTransform>();
            boxRt.SetParent(_hudCanvasGo.transform, false);
            boxRt.anchorMin = new Vector2(1f, 0f);
            boxRt.anchorMax = new Vector2(1f, 0f);
            boxRt.pivot = new Vector2(1f, 0f);
            boxRt.anchoredPosition = new Vector2(-24f, 178f);
            boxRt.sizeDelta = new Vector2(268f, 68f);

            var bg = boxGo.AddComponent<Image>();
            bg.color = new Color(0.08f, 0.085f, 0.095f, 0.78f);
            bg.raycastTarget = false;
            var ol = boxGo.AddComponent<Outline>();
            ol.effectColor = new Color(0.76f, 0.56f, 0.22f, 0.75f);
            ol.effectDistance = new Vector2(1f, -1f);

            _hudTitleText = CreateHudText(boxRt, "Title", 10f, -6f, 248f, 18f, font, 12, new Color(0.98f, 0.80f, 0.34f, 1f));
            _hudLine1Text = CreateHudText(boxRt, "Line1", 10f, -24f, 248f, 17f, font, 12, new Color(0.92f, 0.94f, 0.96f, 1f));
            _hudLine2Text = CreateHudText(boxRt, "Line2", 10f, -49f, 248f, 16f, font, 11, new Color(0.72f, 0.84f, 0.92f, 1f));

            var barBgGo = new GameObject("BarBg");
            var barBgRt = barBgGo.AddComponent<RectTransform>();
            barBgRt.SetParent(boxRt, false);
            barBgRt.anchorMin = new Vector2(0f, 1f);
            barBgRt.anchorMax = new Vector2(0f, 1f);
            barBgRt.pivot = new Vector2(0f, 1f);
            barBgRt.anchoredPosition = new Vector2(10f, -43f);
            barBgRt.sizeDelta = new Vector2(248f, 4f);
            _hudBarBgImg = barBgGo.AddComponent<Image>();
            _hudBarBgImg.color = new Color(0.18f, 0.20f, 0.22f, 0.90f);
            _hudBarBgImg.raycastTarget = false;

            var barFillGo = new GameObject("BarFill");
            _hudBarFillRt = barFillGo.AddComponent<RectTransform>();
            _hudBarFillRt.SetParent(barBgRt, false);
            _hudBarFillRt.anchorMin = new Vector2(0f, 0f);
            _hudBarFillRt.anchorMax = new Vector2(1f, 1f);
            _hudBarFillRt.offsetMin = Vector2.zero;
            _hudBarFillRt.offsetMax = Vector2.zero;
            _hudBarFillImg = barFillGo.AddComponent<Image>();
            _hudBarFillImg.color = new Color(0.95f, 0.72f, 0.22f, 1f);
            _hudBarFillImg.raycastTarget = false;
        }

        private static Text CreateHudText(RectTransform parent, string name, float x, float yFromTop, float w, float h, Font font, int size, Color color)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, yFromTop);
            rt.sizeDelta = new Vector2(w, h);

            var txt = go.AddComponent<Text>();
            if (font != null) txt.font = font;
            txt.fontSize = size;
            txt.alignment = TextAnchor.MiddleLeft;
            txt.color = color;
            txt.supportRichText = false;
            txt.raycastTarget = false;
            return txt;
        }

        private static void HideHud()
        {
            if (_hudCanvasGo != null && _hudCanvasGo.activeSelf)
            {
                _hudCanvasGo.SetActive(false);
            }
        }

        // ======================================================================
        // 12. 内部工具函数（耐久/背包弹药/音效/精灵/碰撞体）
        // ======================================================================

        private static bool IsCustomId(int id, int targetRuntimeId) => targetRuntimeId >= 10000 && id == targetRuntimeId;

        private static bool IsIndependentUnderbarrelWeapon(int ubPartId)
        {
            if (ubPartId <= 0) return false;
            return IsCustomId(ubPartId, Phase2PilotContent.IdPartUbM203Gl)
                || IsCustomId(ubPartId, Phase2PilotContent.IdPartUbMasterkey)
                || IsCustomId(ubPartId, Phase2PilotContent.IdPartUbM9Bayonet);
        }

        private static int GetVanillaSlotPartId(ItemData wd, GunPartType slot, out float shotsRemaining)
        {
            shotsRemaining = 0f;
            if (wd == null || wd.properties == null) return 0;
            try
            {
                var p = wd.properties;
                switch (slot)
                {
                    case GunPartType.Barrel:
                        if (p.Length <= 8) return 0;
                        int bid = Mathf.RoundToInt(p[8]);
                        shotsRemaining = p.Length > 9 ? p[9] : DEFAULT_PART_MAX_SHOTS;
                        return bid > 0 ? bid : 0;
                    case GunPartType.Aimer:
                        if (p.Length <= 10) return 0;
                        int aid = Mathf.RoundToInt(p[10]);
                        shotsRemaining = p.Length > 11 ? p[11] : DEFAULT_PART_MAX_SHOTS;
                        return aid > 0 ? aid : 0;
                    case GunPartType.Gunstock:
                        if (p.Length <= 12) return 0;
                        int sid = Mathf.RoundToInt(p[12]);
                        shotsRemaining = p.Length > 13 ? p[13] : DEFAULT_PART_MAX_SHOTS;
                        return sid > 0 ? sid : 0;
                    default:
                        return 0;
                }
            }
            catch { return 0; }
        }

        private static int ResolveUnderbarrelAmmoItemId(int ubPartId)
        {
            if (IsCustomId(ubPartId, Phase2PilotContent.IdPartUbM203Gl)) return VANILLA_AMMO_40MM_ID;
            if (IsCustomId(ubPartId, Phase2PilotContent.IdPartUbMasterkey)) return VANILLA_AMMO_12G_ID;
            return -1;
        }

        private static int GetStoredUnderbarrelAmmo(ItemData wd, int ubPartId)
        {
            if (wd == null || ubPartId <= 0) return 0;
            int maxCap = IsCustomId(ubPartId, Phase2PilotContent.IdPartUbM203Gl)
                ? M203_MAX_AMMO
                : (IsCustomId(ubPartId, Phase2PilotContent.IdPartUbMasterkey) ? MASTERKEY_MAX_AMMO : 0);
            if (maxCap <= 0) return 0;
            try
            {
                string raw = wd.GetProperty(PROP_UB_AMMO);
                if (!string.IsNullOrEmpty(raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
                    return Mathf.Clamp(v, 0, maxCap);
            }
            catch { }
            return 0;
        }

        private static void SetStoredUnderbarrelAmmo(ItemData wd, int ammoCount)
        {
            if (wd == null) return;
            try { wd.SetProperty(PROP_UB_AMMO, Mathf.Max(0, ammoCount).ToString(CultureInfo.InvariantCulture)); } catch { }
        }

        private static void DeductUnderbarrelDurability(BasicRangedWeapon rw, int ubPartId, float curShots, float cost)
        {
            if (rw == null || rw.weaponData == null) return;
            float nextShots = Mathf.Max(0f, curShots - cost);
            string paint = UnderbarrelSystem.GetInstalledUnderbarrelPaint(rw.weaponData);
            UnderbarrelSystem.SetUnderbarrelState(rw.weaponData, ubPartId, nextShots, paint);
            if (nextShots <= 0f)
            {
                try { rw.InitWepaonAttrs(); } catch { }
            }
        }

        private static bool HasAmmoInPlayerOrBag(HumanCharacterController player, int ammoId, int need)
        {
            if (player == null || ammoId <= 0 || need <= 0) return false;
            try { if (player.HasItem(ammoId, need)) return true; } catch { }
            try
            {
                int found = 0;
                var invMain = player.characterData?.inventoryData;
                if (invMain != null) found += Mathf.FloorToInt(invMain.GetTotalItemNumberByID(ammoId));
                var invBag = player.characterData?.characterEquipmentData?.backpackItemData?.inventoryData;
                if (invBag != null && !invBag.isLocked) found += Mathf.FloorToInt(invBag.GetTotalItemNumberByID(ammoId));
                return found >= need;
            }
            catch { return false; }
        }

        private static bool ConsumeAmmoFromPlayerOrBag(HumanCharacterController player, int ammoId, int count)
        {
            if (player == null || ammoId <= 0 || count <= 0) return false;
            try
            {
                if (player.HasItem(ammoId, count))
                {
                    player.RemoveItemsFromCharacter(ammoId, count);
                    return true;
                }
            }
            catch { }
            try
            {
                var invList = new Il2CppSystem.Collections.Generic.List<InventoryData>();
                var invMain = player.characterData?.inventoryData;
                if (invMain != null) invList.Add(invMain);
                var invBag = player.characterData?.characterEquipmentData?.backpackItemData?.inventoryData;
                if (invBag != null && !invBag.isLocked) invList.Add(invBag);

                float total = 0f;
                for (int i = 0; i < invList.Count; i++) total += invList[i].GetTotalItemNumberByID(ammoId);
                if (total + 0.001f < count) return false;

                var removed = new Il2CppSystem.Collections.Generic.List<ItemData>();
                InventoryData.RemoveItemsByNumber(ammoId, count, invList, removed);
                return removed.Count > 0;
            }
            catch { return false; }
        }

        private static bool TryGiveItemToPlayerOrDrop(HumanCharacterController player, ItemData item)
        {
            if (player == null || item == null) return false;
            try
            {
                var bag = player.characterData?.characterEquipmentData?.backpackItemData?.inventoryData;
                if (bag != null && !bag.isLocked && bag.TryAddItem(item, true, true)) return true;
                var mainInv = player.characterData?.inventoryData;
                if (mainInv != null && mainInv.TryAddItem(item, true, true)) return true;
            }
            catch { }
            return false;
        }

        private static void ResolveMuzzleTransform(BasicRangedWeapon rw, out Vector2 pos, out Vector2 fwd, out float wz, out int layer, out int sortId, out int order)
        {
            pos = rw != null && rw.gunPoint != null
                ? (Vector2)rw.gunPoint.position
                : (rw != null ? (Vector2)rw.transform.position : Vector2.zero);
            fwd = Vector2.right;
            if (rw != null && rw.gunPoint != null)
            {
                Vector3 rawFwd = rw.gunPoint.TransformVector(Vector3.right);
                if (rw.gunPoint.lossyScale.x > 0f && rw.weaponSpriteRenderer != null && rw.weaponSpriteRenderer.flipX)
                {
                    rawFwd = -rawFwd;
                }
                Vector2 v = new Vector2(rawFwd.x, rawFwd.y);
                if (v.sqrMagnitude > 0.0001f) fwd = v.normalized;
            }
            else if (rw != null)
            {
                Vector3 rawFwd = rw.transform.TransformVector(Vector3.right);
                if (rw.transform.lossyScale.x > 0f && rw.weaponSpriteRenderer != null && rw.weaponSpriteRenderer.flipX)
                {
                    rawFwd = -rawFwd;
                }
                Vector2 v = new Vector2(rawFwd.x, rawFwd.y);
                if (v.sqrMagnitude > 0.0001f) fwd = v.normalized;
            }
            wz = rw != null ? rw.transform.position.z : 0f;
            layer = rw != null ? rw.gameObject.layer : 0;
            sortId = rw != null && rw.weaponSpriteRenderer != null ? rw.weaponSpriteRenderer.sortingLayerID : 0;
            order = rw != null && rw.weaponSpriteRenderer != null ? rw.weaponSpriteRenderer.sortingOrder : 12;
        }

        private static Vector2 ResolveSmartAimDirection(HumanCharacterController player, Vector2 origin, Vector2 fallbackFwd, out float mouseDist)
        {
            mouseDist = 14f;
            try
            {
                var cam = CameraControl.mainCam ?? Camera.main;
                if (cam != null)
                {
                    Vector3 mp = Input.mousePosition;
                    mp.z = Mathf.Abs(cam.transform.position.z - (player != null ? player.transform.position.z : 0f));
                    Vector3 wp = cam.ScreenToWorldPoint(mp);
                    Vector2 delta = (Vector2)wp - origin;
                    float dist = delta.magnitude;
                    if (dist >= 0.35f)
                    {
                        mouseDist = dist;
                        // 近墙压枪时优先对齐玩家鼠标准星，非近墙亦尊重精准点击目标方向
                        if (player == null || player.wallMuzzleLowerBlend > 0.15f || Vector2.Angle(fallbackFwd, delta / dist) <= 55f)
                            return delta / dist;
                    }
                }
            }
            catch { }
            return fallbackFwd.sqrMagnitude > 0.001f ? fallbackFwd.normalized : Vector2.right;
        }

        private static bool IsValidGrenadeEnemy(BasicCharacterController shooter, BasicCharacterController target, int shooterStandVz)
        {
            if (target == null || target.deadFlag) return false;
            if (shooter != null && target.Pointer == shooter.Pointer) return false;
            if (target.isPlayer) return false;
            if (Mathf.Abs(target.standVz - shooterStandVz) > 1) return false;
            try
            {
                if (shooter != null && BasicCharacterController.IsSameSideForDamage(shooter, target)) return false;
            }
            catch { }
            try
            {
                if (target.characterData != null && BasicCharacterController.IsHostileCamp(target.characterData)) return true;
            }
            catch { }
            return target.TryCast<ZombieController>() != null || target.TryCast<HordeZombieController>() != null;
        }

        private static bool IsBlockingEnvironmentCollider(Collider2D col)
        {
            if (col == null || col.isTrigger) return false;
            if (col.GetComponentInParent<BasicCharacterController>() != null) return false;
            if (col.GetComponent<TilemapCollider2D>() != null) return true;
            if (col.GetComponentInParent<TerrainObject>() != null) return true;
            int layer = col.gameObject.layer;
            int bLayer = LayerMask.NameToLayer("Building");
            int dLayer = LayerMask.NameToLayer("Doors");
            int oLayer = LayerMask.NameToLayer("BuildingOcclusion");
            int wLayer = LayerMask.NameToLayer("Wall");
            return (bLayer >= 0 && layer == bLayer)
                || (dLayer >= 0 && layer == dLayer)
                || (oLayer >= 0 && layer == oLayer)
                || (wLayer >= 0 && layer == wLayer);
        }

        private static Sprite EnsureGrenadeProjSprite()
        {
            if (_grenadeProjSprite != null) return _grenadeProjSprite;
            try
            {
                const int w = 10, h = 6;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.filterMode = FilterMode.Point;
                var cols = new Color[w * h];
                Color body = new Color(0.28f, 0.36f, 0.22f, 1f);
                Color brass = new Color(0.84f, 0.68f, 0.26f, 1f);
                Color tip = new Color(0.95f, 0.80f, 0.30f, 1f);
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        bool inside = (y >= 1 && y <= 4) && !(x >= 8 && (y == 1 || y == 4));
                        if (!inside) cols[y * w + x] = Color.clear;
                        else if (x <= 2) cols[y * w + x] = brass;
                        else if (x >= 7) cols[y * w + x] = tip;
                        else cols[y * w + x] = body;
                    }
                }
                tex.SetPixels((Il2CppStructArray<Color>)cols);
                tex.Apply(false, false);
                _pinnedAssets.Add(tex);

                var sp = Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), 24f);
                sp.hideFlags = HideFlags.HideAndDontSave;
                _pinnedAssets.Add(sp);
                _grenadeProjSprite = sp;
            }
            catch { }
            return _grenadeProjSprite;
        }

        private static GameObject ResolveExplodePrefab()
        {
            if (_cachedExplodePrefab != null) return _cachedExplodePrefab;
            try
            {
                var gc = GameController.instance;
                if (gc != null && gc.explosionBrickEffectPrefab != null)
                {
                    _cachedExplodePrefab = gc.explosionBrickEffectPrefab;
                    return _cachedExplodePrefab;
                }
                var g600 = Resources.Load<GameObject>("Item/Throwable/" + VANILLA_GRENADE_ID);
                if (g600 != null)
                {
                    var bg = g600.GetComponent<BasicGrenade>();
                    if (bg != null && bg.explodePref != null) _cachedExplodePrefab = bg.explodePref;
                }
            }
            catch { }
            return _cachedExplodePrefab;
        }

        private static void EnsureAudioAssetsLoaded()
        {
            if (_audioSearched) return;
            _audioSearched = true;
            try
            {
                var im = ItemManager.instance;
                var ac = AudioController.instance;
                if (im != null && im.itemAttrDic != null && ac != null && im.itemAttrDic.ContainsKey(VANILLA_CHINALAKEMK_ID))
                {
                    var rw485 = im.itemAttrDic[VANILLA_CHINALAKEMK_ID]?.TryCast<ItemAttr_RangedWeapon>();
                    if (rw485 != null)
                    {
                        if (!string.IsNullOrEmpty(rw485.fireClip))
                            _cachedM203FireClip = ac.LoadRangedWeaponClip(rw485, "fireClip", rw485.fireClip);
                        if (!string.IsNullOrEmpty(rw485.reloadClip))
                            _cachedM203ReloadClip = ac.LoadRangedWeaponClip(rw485, "reloadClip", rw485.reloadClip);
                        if (!string.IsNullOrEmpty(rw485.reloadFinishedClip))
                            _cachedM203FinishClip = ac.LoadRangedWeaponClip(rw485, "reloadFinishedClip", rw485.reloadFinishedClip);
                    }
                }
            }
            catch { }
        }

        private static void PlayWorldClipSafe(AudioClip clip, Vector2 pos, float vol, AudioSpatial spatial)
        {
            if (clip == null) return;
            try
            {
                var ac = AudioController.instance;
                if (ac != null) ac.PlayAt(clip, new Vector3(pos.x, pos.y, 0f), vol, spatial, 0f, AudioCategory.Sfx);
            }
            catch { }
        }

        private static void PlayUiClipSafe(AudioClip clip, Vector2 pos, float vol)
        {
            if (clip == null) return;
            try
            {
                var ac = AudioController.instance;
                if (ac != null) ac.PlayAt(clip, new Vector3(pos.x, pos.y, 0f), vol, AudioSpatial.UI2D, 0f, AudioCategory.UI);
            }
            catch { }
        }

        private static Font ResolveUiFont()
        {
            if (_cachedHudFont != null) return _cachedHudFont;
            try
            {
                var cep = UnityEngine.Object.FindObjectOfType<CharacterEquipmentPanel>();
                if (cep != null && cep.defaultTextFont != null)
                {
                    _cachedHudFont = cep.defaultTextFont;
                    return _cachedHudFont;
                }
            }
            catch { }
            try
            {
                var rp = RangedWeaponInfoPanel._instance;
                if (rp != null && rp.gunAmmoText != null && rp.gunAmmoText.font != null)
                {
                    _cachedHudFont = rp.gunAmmoText.font;
                    return _cachedHudFont;
                }
            }
            catch { }
            try
            {
                var fonts = Resources.FindObjectsOfTypeAll<Font>();
                if (fonts != null && fonts.Length > 0)
                {
                    for (int i = 0; i < fonts.Length; i++)
                    {
                        if (fonts[i] != null && !string.Equals(fonts[i].name, "Arial", StringComparison.OrdinalIgnoreCase))
                        {
                            _cachedHudFont = fonts[i];
                            return _cachedHudFont;
                        }
                    }
                    _cachedHudFont = fonts[0];
                    return _cachedHudFont;
                }
            }
            catch { }
            try { _cachedHudFont = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
            return _cachedHudFont;
        }

        private static string GetHotkeyLabel(KeyCode k)
        {
            if (k == KeyCode.Mouse4) return "Mouse4";
            if (k == KeyCode.Mouse3) return "Mouse3";
            return k.ToString();
        }

        private static Vector2 Rotate2D(Vector2 v, float deg)
        {
            float rad = deg * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad);
            float s = Mathf.Sin(rad);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }
    }
}
