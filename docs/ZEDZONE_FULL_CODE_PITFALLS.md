# 《隔离区-丧尸末日生存》(ZED ZONE) 全源码底层暗坑与避坑百科全书

> **文档性质**：《隔离区》游戏本体全程序集静态扫描 + `GameAssembly.dll` 原生汇编反编译 + `ZedZoneSerializer.dll` 序列化审计 + 四大现役模组（`AETerminal`、`ZedArsenal`、`ZedTitanMech`、`ZedNemesis`）实机血泪踩坑全汇总。  
> **覆盖底盘**：Unity `2023.1.18f1`（IL2CPP x64） / `BepInEx 6.0.0-be.793 (IL2CPP)` / `Assembly-CSharp.dll`（2,693 个顶层类型）/ `ZedZoneSerializer.dll`（213 个预编译序列化方法）。  
> **最后更新**：2026-11-25（新增 `15.72` Unity 2023 IL2CPP 音频滤镜/`AudioSource.get_time` 裁剪边界与二阶 Biquad 缓存解法、原版 `LightOnAndOff`/`NightVision.Request` 直控实证） | **适用范围**：后续所有《隔离区》新模组开发、旧模组升级及故障定位。

---

## 目录索引

- [第一章：IL2CPP 运行时、HarmonyX 补丁与 Boehm GC 八大死穴](#第一章il2cpp-运行时harmonyx-补丁与-boehm-gc-八大死穴)
- [第二章：官方模组加载器 (`ModLoader` / `BaseModData` / `ModAudioRegistry`) 暗坑](#第二章官方模组加载器-modloader--basemoddata--modaudioregistry-暗坑)
- [第三章：物品属性与分类 (`ItemManager` / `ItemAttr` / `ItemData`) 暗坑](#第三章物品属性与分类-itemmanager--itemattr--itemdata-暗坑)
- [第四章：背包、套娃容器、锁包、快捷栏与地面拾取暗坑](#第四章背包套娃容器锁包快捷栏与地面拾取暗坑)
- [第五章：制作配方、熔炉冶炼、粉碎台与建造扣料暗坑](#第五章制作配方熔炉冶炼粉碎台与建造扣料暗坑)
- [第六章：地形实体、采矿伐木、建筑搬运与电力网 (`TerrainObject` / `ProductionManager`) 暗坑](#第六章地形实体采矿伐木建筑搬运与电力网-terrainobject--productionmanager-暗坑)
- [第七章：远程武器、弹匣、配件拼装与改装台 (`WeaponModifyPanel`) 暗坑](#第七章远程武器弹匣配件拼装与改装台-weaponmodifypanel-暗坑)
- [第八章：载具系统与 3D/2D 混合渲染 (`BasicVehicle`) 暗坑](#第八章载具系统与-3d2d-混合渲染-basicvehicle-暗坑)
- [第九章：角色、丧尸、分部位受伤与 AI 战斗 (`HumanCharacterController` / `ZombieController`) 暗坑](#第九章角色丧尸分部位受伤与-ai-战斗-humancharactercontroller--zombiecontroller-暗坑)
- [第十章：UI 体系、136 个懒加载单例、防穿透与多语言暗坑](#第十章ui-体系136-个懒加载单例防穿透与多语言暗坑)
- [第十一章：预编译存档序列化 (`ZedZoneSerializer.dll`) 与卸载防坏档规范](#第十一章预编译存档序列化-zedzoneserializerdll-与卸载防坏档规范)
- [第十二章：性能红线与多人联机 (`ZedZone.Net`) 同步暗坑](#第十二章性能红线与多人联机-zedzonenet-同步暗坑)

---

## 第一章：IL2CPP 运行时、HarmonyX 补丁与 Boehm GC 八大死穴

### 1.1 【绝对红线】严禁向任何含 `Il2CppSystem.Nullable<T>` 参数的方法打 Harmony 补丁
- **表象**：游戏在执行到被补丁方法时瞬间原生闪退（`0xC0000005` 空指针访问冲突 / `Buffer.MemoryCopy` 崩溃）。
- **底层根因**：在 `Il2CppInterop` 生成的托管桩程序集中，`Il2CppSystem.Nullable<T>` 被错误标记为 `IsValueType == false`（引用类型表象），但 `GameAssembly.dll` 原生 ABI 按值传递结构体。HarmonyX 生成跳板时把标量寄存器当作指针执行 `Buffer.MemoryCopy`，100% 闪退！
- **全库静态扫描清点的高危禁挂雷区**（全游戏共 89 处带 `Nullable<T>` 参数的方法，以下为模组极易误踩的高频目标）：
  - `WeaponModifyPanel.RefreshStats(Nullable<int> previewCandidateId)`
  - `SystemNotificationPanel.ShowNotification(..., Nullable<Color> textColor)` & `SystemNotificationUI.Init(..., Nullable<Color> customTextColor)`
  - `GiantZombieController.DamageArea(..., Nullable<Vector2> origin)`
  - `HumanCharacterController.JumpOverTerrainObject(..., Nullable<Vector2> m_moveDirection)`
  - `WorkSequenceManager.CancelSequence(..., Nullable<Vector2> m_dropPosition)`
  - `TerrainObject_Corpse.DetachAndFadeOut(..., Nullable<Color> rotTint)` / `RemoteRemoveAndFadeOut`
  - `CorpseBurnFadeOut.Begin(..., Nullable<Color> rotTint)`
  - `PlayfabAvatarGate.SanitizeCharacterData(..., Nullable<Single> cashCap)`
  - `NPCCollectItemSelect.OpenDelayed` / `NPCGiveItemSelect.OpenDelayed`（含 `Nullable<ItemType>`）
  - `PaintCanvasPanel.OpenPanelAndImport`（含 `Nullable<ImageFitMode>`）
  - `VehicleAutopilot.set_destination` / `BicycleController.set_SurfaceOverride`
- **正确解法**：绝对不要直接 `[HarmonyPatch]` 任何签名中出现 `Il2CppSystem.Nullable` 的方法（建议在构建后用 `Mono.Cecil` 或静态脚本扫描全程序集零命中）；改挂无 `Nullable` 参数的上层调用者或相邻方法（例如改挂 `WeaponModifyPanel.OnCandidateHoverEnter` + `ComputeStats`，或 `SystemNotificationPanel.ShowNotification` 的无 `Color` 重载）。

### 1.2 实例控制器上的 `static` 伪实例方法陷阱
- **表象**：写了 `Prefix/Postfix(..., BasicCharacterController __instance)` 后，BepInEx 启动加载补丁当场报错或运行期传参错位崩溃。
- **底层根因**：《隔离区》大量核心工具方法虽然定义在 `BasicCharacterController`、`HumanCharacterController`、`BasicItemUI` 等实例类上，但实际上是 `public static` 静态方法！
- **高危常见静态方法清单**（`Mono.Cecil` 实扫确认）：
  - **`BasicCharacterController`**：`RemoveCarriedItemFromCharacter(CharacterData, ItemData, bool)`、`RemoveItemFromCharacter`、`ConsumeOneItemFromCharacter`、`FindCarriedOwnerInventoryData`、`FindOwnerInventoryData`、`GetAllCarriedItemListById / ByType / ByFeature`、`GetAllItemListById / ByType / ByItemFeature`、`IsCharacterOwnedInventory`、`IsPlayerSideCharacter`、`IsSameSideForDamage`、`IsHostileCamp`、`GetEnemyDamageFloat`、`IsMeleeOccluded`、`GetCharacterFromCollider`、`CanConsumeOneForDeploy`、`ConsumeOneForDeploy`。
  - **`HumanCharacterController`**：`RunEquipmentVisualRefresh`、`GetDurabilityFactor`、`GetRecoveryBuffId`、`IsDeployContinueCandidate`。
  - **`BasicItemUI`**：`RepairRangedWeaponWithParts`、`RepairAllGunPartsOf`、`BuildDisassembleProducts`、`BuildGunPartsRepairPlan`。
- **正确解法**：声明静态方法补丁时**严禁写 `__instance`**，参数必须使用 Harmony 位置占位符 **`__0, __1, __2...`**（不要仅靠原版参数名，因为原版存在 `m_itemID` vs `itemId` 大小写不一致）。

### 1.3 `out` / `ref` 参数重载匹配陷阱
- **表象**：`HarmonyPatch` 在运行期抛出 `AmbiguousMatchException` 或找不到目标方法。
- **底层根因**：`Assembly-CSharp.dll` 中诸如 `InventoryData.TryAddItem`、`InventoryData.PassesFeatureLimit`、`ItemManager.DetectModItemDataAnomalies`、`TerrainObject.GetPlaceCheckBox` 等存在多重载且含 `out`/`ref` 参数。使用常规 `typeof(bool).MakeByRefType()` 有时受 IL2CPP/MonoMod 反射解析差异影响匹配失败。
- **正确解法**：在 `[HarmonyPatch]` 特性上同时传入参数类型数组与 **`ArgumentType[]`**（使用 `ArgumentType.Out` / `ArgumentType.Ref` / `ArgumentType.Normal` 精确指定），例如 `[HarmonyPatch(typeof(InventoryData), nameof(InventoryData.PassesFeatureLimit), new[] { typeof(ItemData), typeof(string) }, new[] { ArgumentType.Normal, ArgumentType.Out })]`。

### 1.4 HarmonyX `Prefix` 返回 `false` 后仍可能执行同一目标的 `Postfix`
- **表象**：在 `Prefix` 里自己算完结果并 `return false;` 跳过原版和第三方补丁，结果同类的 `Postfix` 依然运行把数值又加了一遍（双倍扣料或双倍计数）。
- **底层根因**：HarmonyX 的执行语义默认会让 `Postfix`（除非显式判断跳过）在 `Prefix` 返回 `false` 后继续执行，甚至出现 `ref __result` 再次被改动。
- **正确解法**：在接管返回值的 `Prefix` 与配套 `Postfix` 之间维护 `[ThreadStatic] private static bool _prefixHandled`（或深度计数器），`Postfix` 首行检测到已由 `Prefix` 接管时立即复位并 `return`。

### 1.5 Boehm GC `s_Roots` `4,096` 全局根表硬上限与挂机崩溃
- **表象**：玩家开着多模组在基地挂机几分钟或几十秒后，游戏突然弹出 `Fatal error in GC: Unexpected mark stack overflow` 崩溃退出。
- **底层根因**：
  1. `GameAssembly.dll` 内置 Boehm GC 的动态根表 `s_Roots` 硬上限仅 **4,096 槽位**，且 `GC_push_roots` 扫描期间无法扩容；
  2. 多模组环境下其他模组会占去大量槽位，而 `Il2CppInterop` 每次把原生对象包装返回给托管 `Il2CppObjectBase` 都会调用 `il2cpp_gchandle_new`，每累积 `992` 个未及时 Finalize 的包装器就会永久新增 `1` 个不可收缩的 `HandleData` 根区间；
  3. **四大挂机句柄黑洞**：(a) 快捷栏查询连带全基地扫箱；(b) 每帧无条件在 `OnGUI` / `IsPointerOverGameObject` 中读取 `Mouse.current`、`.position`、`Event.current`、`GetWorldCorners`、`UIManager.IsWindowShowing`；(c) 周期性创建委托 `(Action<Il2CppSystem.Object>)(_ => ...)`（`ConvertDelegate` 泄漏非托管委托与 `GCHandle`）；(d) 每帧对全图 `BasicItem.activeObjects` 先调 `gameObject` / `GetComponent` 再算距离。
- **正确解法**：
  1. 无任何可见模组面板时，所有 `OnGUI` 与输入/射线补丁第一行用**纯 C# `bool` 标志短路返回**（0 次跨层调用）；
  2. 缓存 `Mouse.current`、`Mouse.current.position` 等输入控件包装器；静态/复用单一 `Il2CppStructArray` 与 `Il2CppSystem.Collections.Generic.List`；
  3. 严禁高频调用 `CharacterData.GetCarriedInventoryList()`（每次都新建 IL2CPP `List` 并全量递归容器）；
  4. 托管回调委托按目标方法或对象 `IntPtr` 缓存复用；地面扫描先用纯值坐标算距离平方裁剪后再取组件；
  5. 后台驻留管理器温和定期执行 `GC.Collect(0/1, GCCollectionMode.Optimized)` + `GC.WaitForPendingFinalizers()`（例如每 8s/40s）及时归还 `il2cpp_gchandle` 槽位。

### 1.6 自定义 `MonoBehaviour` 四大硬规则
- **表象**：挂到场景里的自定义组件脚本报空、方法被引擎跳过、切存档被销毁或触发 IL2CPP 封送崩溃。
- **正确解法**：
  1. 必须提供公共单参构造函数 `public MyComp(IntPtr ptr) : base(ptr) { }`；
  2. 插件 `Load()` 阶段必须先执行 `ClassInjector.RegisterTypeInIl2Cpp<MyComp>()`；
  3. 类中**所有非 Unity 消息方法**（`Awake`/`Start`/`Update`/`FixedUpdate`/`LateUpdate`/`OnGUI`/`OnDestroy` 之外的一切辅助函数、属性等）必须标注 **`[HideFromIl2Cpp]`**；
  4. 严禁在注入 IL2CPP 的 `MonoBehaviour` 中暴露非原生兼容类型的公有属性或复杂字段；常驻总控在 `Awake()` 中调用 `DontDestroyOnLoad(gameObject)` 防止切图/读档丢失。

### 1.7 IMGUI `GUI.DrawTexture` 写屏障闪退与 `new RectOffset` 悬空指针
- **表象**：在 `OnGUI` 里画了一张自定义背景图或按钮图标，运行瞬间在 `UnityEngine.CoreModule.dll` 触发 `0xC0000005` 闪退；或者开久了 UI 边距突然崩坏闪退。
- **底层根因**：Unity 2023 IL2CPP 下 `GUI.DrawTexture` / `GUI.DrawTextureWithTexCoords` 在栈上构造值类型 `Internal_DrawTextureArguments` 并调用 `set_texture`，栈上结构体无 `Il2CppObject` 对象头，导致 `il2cpp_gc_wbarrier_set_field` 空指针崩溃。同理，在 `InitStyles()` 里随手 `new RectOffset(...)` 若托管包装器被 GC 回收，底层原生指针会悬空失效。
- **正确解法**：
  1. **100% 封禁 `GUI.DrawTexture` 和 `GUI.DrawTextureWithTexCoords`**！所有背景、边框、进度条、动态图标全部通过 **`GUI.Box(rect, "", style)`**（在 `InitStyles()` 中将程序化 `Texture2D` 赋给 `style.normal.background`）绘制；
  2. 严禁在 `InitStyles()` 中使用未保存强引用的 `new RectOffset(...)`，改用 `64×28` 像素底图配合 `new GUIStyle(GUI.skin.box)` / `GUI.skin.button` 默认 9 宫格，或从 `GUI.skin.label` 克隆无边距样式；
  3. 动态创建的 `Texture2D` / `Sprite` / `GameObject` 一律设 `hideFlags = HideFlags.HideAndDontSave`。

### 1.8 【血泪备忘】原版源码官方拼写错误对照表（反射 / Hook / 读 JSON 必查！）
游戏原版代码中存在多处永久保留的拼写误差，手写反射字符串或读原版 JSON 时**绝对不要“顺手拼对”**，必须严格照原样写：

| 类别 | 原版真实拼写（必用） | 常见误拼（会找不到/报空） |
| :--- | :--- | :--- |
| 地形/建筑字段 | `TerrainObjectData.terrainObejctGUID` | `terrainObjectGUID` |
| 导演/建筑回调 | `DirectorController.OnBuildTerrainObejct` | `OnBuildTerrainObject` |
| 主菜单与紧急灯 | `MainMenuController.languageObejct_CN/EN` / `lightGameObejct` | `...Object...` |
| 抓钩与取消按钮 | `GrappleHook.hitGameObejct` / `CharacterActionPanel.cancelGameObejct` | `...Object` |
| 液体类型与容器 | `ItemType.Liqiud` / `InventoryData.canHoldLiqiud` | `Liquid` / `canHoldLiquid` |
| 生产建筑枚举 | `ProductionObjectType.LightingDeviece` | `LightingDevice` |
| 武器初始化与改装 | `BasicRangedWeapon.InitWepaonAttrs` / `BasicItemUI.ModifyRangedWepaon` | `...Weapon...` |
| 机甲/蜘蛛开火数组 | `MechAI.wepaonFireFlagAry` / `SpiderRobotAI.wepaonFireFlagAry` | `weapon...` |
| 配方门槛字段 | `RecipeData.iqReqiared` / `RecipeData.craftReqiared` | `...Required` |
| 食物体温与圣诞树 | `ItemAttr_Food.bodyTemperture` / `TerrainObject_Tree.charistmasGO` | `...Temperature` / `christmasGO` |
| 抛壳模式枚举与力 | `ExinjectShellMode` / `exinjectShellMode` / `shellExinjectionForceFloat` | `Eject...` |
| 欧拉角与旋转 | `VehicleData.eularAngleZ` / `BasicVehicle.SetVehicleEularZ` / `FixedRotation.eularAngle` | `...Euler...` |
| 提示面板与气压表 | `InformationMassagePanel.ShowMassage` / `CommonInfomationPanel` / `PressureGagueUI` | `...Message...` / `...Information...` / `...Gauge...` |
| 采矿产出参数 | `TerrainObject_Ore.ProduceOre(Int32 procuceNumber, Vector3 hitPosition)` | `produceNumber` |
| 原版铜矿贴图资产 | `resources.assets` 中的 `Ore_Cooper_0` | `Ore_Copper_0` |
| 电线杆连线协程 | `TerrainObject_Production_ElectricPole.RefreshElectricConnectioinWhenLoadingFinishCoroutine` | `...Connection...` |
| 打印机遮罩着色器 | `TerrainObject_Production_Printer.spriteMuskShader` | `spriteMaskShader` |
| 电池充电器槽位数 | `TerrainObject_Production_BatteryCharger.totalBatterySoltNumber` | `...Slot...` |
| 地图区块类型枚举 | `ChunkType.MilitoryFactory (19)` | `MilitaryFactory` |
| 熔炉/斯特林燃料耗时 | `ProductionManager.furnaceFuelBuringTime` / `stirlingFuelBuringTime` | `...BurningTime` |
| 灯泡地形实体类名 | `TerrainObject_LightBlub` | `TerrainObject_LightBulb` |
| 藤蔓层级与贴图方法 | `TerrainObject_Vine.SetTerrainObjectSorintgLayer` / `InitRoadVineSPrite` | `...SortingLayer` / `...Sprite` |
| 水印/NPC刷新字段 | `WatermarkPanel.positioinTimeFlag` / `TerrainObject_TaskNPC.generationLoopTIme` | `position...` / `...Time` |
| 制作台面板工作台初始化 | `CraftPanel.InitInventory_WorkBeanch` | `...Workbench` |
| 建筑庭院与遮阳棚生成率 | `BuildingAttr.generateYartRate` / `BuildingAttr.sunshadGenerateFloat` | `generateYardRate` / `sunshadeGenerateFloat` |

---

## 第二章：官方模组加载器 (`ModLoader` / `BaseModData` / `ModAudioRegistry`) 暗坑

### 2.1 动态 `runtimeId` 哈希规则与合法区间
- **实测原生汇编验证（`BaseModData.ComputeRuntimeId` `RVA=0x14F7FC0` / `IsModRuntimeId` `RVA=0x14F8920`）**：
  - 官方算法严格为：`100000 + (Math.Abs(guid.GetHashCode()) % 900000)`；
  - `IsModRuntimeId(int itemId)` 判定条件为：`itemId` 落在 **`[100000, 999999]`** 闭区间，**或等于历史预览泄漏兼容 ID `99999`**（`0x1869F`）。
- **暗坑**：
  1. 不同模组或同模组内部不同 `guid` 存在极小概率对 `900000` 取模碰撞，批量定义大量物品 GUID 时应在离线校验阶段检查任意两项 `ComputeRuntimeId` 无碰撞且不与已加载其他模组冲突；
  2. 兄弟模组间做**零硬依赖联动**时（如 `ZedNemesis` 掉落 `ZedArsenal` / `ZedIndustry` 物品），直接调用 `BaseModData.ComputeRuntimeId(targetGuid)` 再用 `ItemManager.FindItemAttrById(id) != null` 判断即可，无需引用对方 DLL！

### 2.2 官方磁盘 JSON 数据包的硬类型上限
- **实测源码/结构确认**：`ModLoader.EnsureHandlersRegistered` (`RVA=0x1573780`) 仅向磁盘 JSON 注册了 `Ammo`、`Arrow`、`Container`、`FaceMask`、`Food`、`GunPart`、`HeadDecoration`、`Magazine`、`MeleeWeapon`、`RangedWeapon` 等子类处理器（`BaseModData` 子类）；**官方磁盘数据包不支持纯 `Material`、液体、`Deployable`、`TerrainObjectAttr` 和 `BuildingAttr`**！
- **正确解法**：纯工业材料（矿石/矿粉/合金/电路板/生化组织）、液体容器类新物品以及一切新矿脉、新树、新生产建筑/家具，**必须通过代码在 `ModLoader.LoadAll` / `ModLoader.SyncRuntimeMods` / `ItemManager.Init` 后置补丁直接构造 `ItemAttr` / `TerrainObjectAttr` / `BuildingAttr` 并注入全局字典**；若需与官方磁盘包机制混用（如 `ZedArsenal`），应在 `ModLoader.LoadAll` **Prefix** 先注册前置材料（如弹壳），再放行 `ModLoader.LoadAll` 加载枪械与配方，最后在 **Postfix** 补齐联动与数值校准。

### 2.3 【隐形报警炸弹】物品重量异常红线 (`IsItemWeightAnomalous`)
- **实测原生汇编验证（`ItemManager.IsItemWeightAnomalous` `RVA=0x1474600`）**：
  游戏在存档校验（`DetectModItemDataAnomalies`）中内建了极其严格的硬阈值：
  1. 任何物品 `weight` 为 `NaN` 或 `Infinity` ➔ **直接判异常！**
  2. **若物品 `itemType == ItemType.Ammo (6)`，单发重量 `weight > 0.5f` ➔ 判异常！**
  3. **任何物品（无论什么类型），单个重量 `weight > 50.0f` ➔ 判异常！**
- **暗坑后果**：制作重型弹药补给箱（例如 100 发重炮弹箱若标为 `Ammo` 且重 12kg）、重型泰坦机甲躯干/装甲板（如果按现实吨位设重 80kg~300kg）或重型反应堆设备物品，一旦超过 `0.5f`（弹药类）或 `50.0f`（任意物品），就会触发游戏本体存档异常提示！
- **正确解法**：重型弹药补给箱设为 `ItemType.Material` / `Container`（不当作单发 `Ammo`）且重量严格 `<= 50f`；哪怕是重机甲模块化部件，游戏物品重量也必须压在 **`<= 50.0f`** 以内（例如 `12f ~ 45f`）。

### 2.4 贴图缓存脏读与像素四大规范
- **暗坑**：游戏首次生成自定义物品或枪械合图后，会在 `%USERPROFILE%\AppData\LocalLow\LevenLiu\ZEDZONE\` 缓存纹理；修改模组 PNG 后若未清理缓存或重调 `ItemManager.ClearItemDataSpriteCache()`，进游戏看到的依然是旧贴图。
- **像素规范铁律**：
  1. **二值 Alpha**：透明度仅允许 `0` 或 `255`（禁止半透明锯齿灰边，防止武器或零件合图出现脏灰描边）；
  2. **左上角 `2×2` 像素全透明清空**：防 Unity 图集边框/空白采样污染；
  3. **纹理可读 (`isReadable = true`)**：`Sprite` 创建与像素拼接必须保证底图可读（不要开启不可读压缩），PPU 统一按原版标准（常见 `64` / `48` / `128`，弹药枪械需严格对齐组件锚点）。

### 2.5 自定义音频内存上限与格式化要求
- **实测确认（`ModAudioRegistry.LoadClipFromFile` `RVA=0x1502EA0`）**：游戏对 Mod 音频设定了全局总 PCM 字节上限 `MAX_TOTAL_PCM_BYTES`，且调音倍率 `volume` 钳制在 `4.0f` 上限；所有模组自定义音效须统一转码为 **`44,100 Hz`、16-bit PCM、单声道（Mono）**、单文件 `< 2 MB`，既省内存又防止超限被静默丢弃。

---

## 第三章：物品属性与分类 (`ItemManager` / `ItemAttr` / `ItemData`) 暗坑

### 3.1 【头号铁律】「木材 `itemId == 0`」陷阱
- **真相**：在原版物品表中，**「木材 (Wood Log)」的 `itemId == 0`**！
- **踩坑表现**：一旦代码习惯性写 `if (itemId <= 0) continue;`、`if (id <= 0) return;` 或用 `0` 作为未赋值哨兵，会出现「铜丝/铁块/合金/电子元件全正常，偏偏木材永远识别不到、扣不掉、存不进、造不了」的灵异 Bug。
- **铁律**：无效物品 ID 哨兵一律使用 **`-1`**，判无效必须严格写 **`itemId < 0`**！

### 3.2 `ItemAttr.GetItemFeatureByFeatureType` 永远非空假阳性
- **真相**：`attr.GetItemFeatureByFeatureType(featureType)` 内部逻辑是：若 `itemFeatureDataDic.ContainsKey(featureType)` 为 `false`，会自动回退调用 `ItemManager.instance.GetItemFeatureByFeatureType(featureType)` **返回一个全局默认模板对象，永远不会返回 `null`**！
- **踩坑后果**：用 `attr.GetItemFeatureByFeatureType(ItemFeatureType.PortableFridge) != null` 判断物品是不是冰箱/绷带/烤肉，结果会导致全游戏所有物品都被当成便携冰箱或医疗品！
- **正确解法**：必须严格检查 **`attr.itemFeatures != null && attr.itemFeatures.Contains(featureType)`**！

### 3.3 `ItemAttr.hiddenItem == true` 生肉/鲜鱼/熟食陷阱
- **真相**：`attr.hiddenItem == true` 在《隔离区》里**仅代表“不进入房屋/野外随机搜刮池”**，并不是内部废品！打猎产出的生肉/腐肉（`204/205`）、猎物尸骸（`260~266`）、全部钓鱼鲜鱼（`279~285`）以及烧烤肉排/鱼料理（`240/241/248/286~296`）全都标了 `hiddenItem == true`；同时动物脂肪（`36`）在原版划归 `ItemType.Material`。
- **正确解法**：遍历物品表做筛选、图鉴或仓库分类时，**严禁一刀切写 `if (attr.hiddenItem) continue;`**；只过滤既 `hiddenItem` 又无重量无价格无图标的内部空手/怪物爪击虚拟道具。

### 3.4 `ItemType.Food` 混入 15+ 种医疗品陷阱
- **真相**：原版把绷带、止血带、缝合工具、急救包、止痛药、抗生素、血清（ID：`221, 222, 223, 224, 234, 249, 250, 251, 252, 276, 277, 1930~1933` 等）全归在 `ItemType.Food` 枚举下！
- **正确解法**：制作冰箱保鲜白名单、自动吃药/分类筛选时，必须先把医疗 ID 集合与医疗特征项从 `ItemType.Food` 中独立拆出，避免把绷带急救包当食物锁进冰箱或把肉排当医疗品。

### 3.5 运行时修改属性后详情气泡不刷新
- **真相**：`ItemAttr` 会把拼接好的富文本简介缓存在 `runtimeItemDescription` 和 `cachedDescLang` 中。运行时修改了武器伤害、配件加成、重量或新增配方后，如果不清空缓存，玩家鼠标悬停看到的仍是改之前的旧文本。
- **正确解法**：每次动态改动 `ItemAttr` 字段或配方后，务必同时置空 `attr.runtimeItemDescription = null; attr.cachedDescLang = null;`。

### 3.6 `RecipeSearch.Keys` 跨运行时泄漏与第三方坏 Mod 容错
- **真相**：原生 `RecipeSearch.BuildKeys` 返回的 `RecipeSearch.Keys` 是 IL2CPP 引用对象；若用托管 `Dictionary<int, RecipeSearch.Keys>` 长久缓存成千上万件多模组物品，既会永久钉死上千个 `GCHandle` 逼近 4,096 根表上限，又容易因某些第三方坏 Mod 的 `itemName == null` 当场空指针崩溃。
- **正确解法**：搜索索引（如拼音/首字母）采用 100% 纯 C# 托管算法，零保存跨层 `RecipeSearch.Keys`；遍历 `ItemManager.instance.itemAttrDic` 时必须对每一项包裹 `try/catch` 隔离损坏数据。

---

## 第四章：背包、套娃容器、锁包、快捷栏与地面拾取暗坑

### 4.1 套娃容器 (`bagInventoryData`) 与右上角小红点刷新
- **真相**：衣物、裤子、战术背心、背包、医疗包、白色保温箱内部装着的物品存放在 `itemData.inventoryData.itemList`（即容器内嵌套库存），而格子右上角表示“包内非空”的小红点并不实时查 `itemList.Count`，而是读取布尔标记 **`itemData.hasItemInBag`**（同时父容器需收到变更通知）。
- **正确解法**：代码掏空套娃容器内全部物品后，必须显式清除 `hasItemInBag` 状态并调用 `parentInv.NotifyDataChanged(true, containerItem, false)` 及 `grid.ShowItem(itemData)` 刷新格子，否则小红点永远残留！

### 4.2 套娃容器自吞复制与循环引用防护
- **真相**：若代码在实现“一键存入 / 拆分 / 整理”时把带有 `inventoryData` 的母包直接塞进它自己的子包（或深度嵌套超过原版预期），会造成物品凭空被吞或复制，并在下次递归计数时因 `InventoryData <-> ItemData` 循环引用引发无限递归或栈溢出。
- **正确解法**：任何转移包类物品进容器前，必须先递归判断 `DoesInventoryContainTarget(item.inventoryData, dstInv)`；一切遍历背包树逻辑必须加 **`HashSet<IntPtr>` 去重 + 有界深度（如 `<= 2`）** 熔断循环引用。

### 4.3 `InventoryData.isLocked` 在「世界锁箱」与「玩家随身锁包」上的双重语义
- **真相**：
  - 在地图世界箱子/车辆上：`inv.isLocked == true` 表示尚未撬开的密码箱/上锁箱，**绝不可读取、计数或远程扣料**；
  - 在玩家随身主背包、口袋、子包上：玩家点击右下角小锁只是开启了**“防一键批量存入保护锁”**——原版吃药、建造扣料、快捷栏绑物品（`ShortcutUI.SetShortcut`）均**完全无视**随身 `isLocked`！
  - 但是！`ShortcutUI.<SetIconImage>d__10.MoveNext` 会在帧末反查 `ShortcutManager.GetItemNumberByIdAndCookState`，一旦模组误把随身锁包跳过并返回 `0`，快捷栏就会当场把刚拖上去的图标清空！
- **正确解法**：严格区分 `skipLocked` 参数——**批量转移/自动拆包**传 `skipLocked = true` 保护玩家锁住的备战包；**随身计数、快捷栏查询、建造/制作扣料、自动拾取空间预检**对玩家自身背包必须传 **`skipLocked = false`**（只对世界箱/载具传 `true`）。

### 4.4 `InventoryData.PassesFeatureLimit` 作用域拦截（别拦坏读档修复！）
- **真相**：不仅玩家鼠标拖拽和 `Shift+左键` 放入物品会调用 `PassesFeatureLimit`，游戏读档时的 **`RepairInvalidItemPlacement`** 也会调用它！
- **正确解法**：如果要拦截特定物品放进特定容器（如禁止非食物放进冰箱），只应在 `BasicItemUI.DropOn` 与 `TryQuickTransferToOpenContainer` 调用栈作用域内开启，且同一容器内部挪格子（`sourceInv == targetInv`）一律放行。

### 4.5 快捷栏数量被远程箱子污染陷阱
- **真相**：`WeaponQuickBarSlot.UpdateItemCount()` 刷新底部快捷栏数字时会调用 `Character.GetTotalItemNumberByID`。若模组为了让建造/制作联网而直接往 `GetTotalItemNumberByID` 返回值里加上基地箱子库存，就会出现“东西存进箱子了，底部快捷栏图标和数字却还不消失”的假库存现象。
- **正确解法**：物理隔离「快捷栏纯随身计数」与「基地联合汇总计数」——在 `ShortcutManager` / `WeaponQuickBarSlot` 查询期间严格只查随身背包，且在物品入箱后同步刷新清空归零的快捷栏槽位。

### 4.6 地面物品掉落 (`BasicItem.activeObjects`) 与单机 `zLevel = -128` 三大暗坑
- **暗坑 A（动态掉落总入口误杀）**：不仅玩家手动丢弃会调 `GameController.DropItemByPlayer`，砍树挖矿破拆（`TerrainObject.GenerateDestroyedItems`）、打怪（`CorpseLootDropQueue.DropBatch`）、按 `Y` 拆建筑返料（`DropDismantleItem`）全都会走 `DropItem -> NetItemSync.ClientInterceptDrop`（**哪怕单机离线也会调 `ClientInterceptDrop`！**）。用 `ClientInterceptDrop` 判玩家手动丢弃会把所有打怪挖矿掉落全拉黑！
  - *解法*：仅在真正的手动丢弃入口（`BasicItemUI.DropItem`、`NearbyItemInventoryPanel.OnAddItemData`、`HumanCharacterController.DropHoldingItem`）作用域内打标。
- **暗坑 B（单机离线 `zLevel == -128` 漏捡一切采集物）**：`NetZLayers.DropLayerOf` 在单机离线时固定返回 `sbyte.MinValue`（`-128`），而玩家 `zLevel == 0`；直接写 `itemData.zLevel != playerZ` 会漏掉 100% 的砍树/挖矿/破拆掉落！
  - *解法*：同楼层判定先查 `VoxelSurfaceAnchor.IsSameLevel(player.standVz, bi.standVz)`，且仅当 `NetworkManager.isOnline && itemData.zLevel != sbyte.MinValue && playerZ != sbyte.MinValue` 时才比对 `zLevel`。
- **暗坑 C（宠物喂食/逗狗误捡）**：原版喂狗与扔玩具都会生成地面 `BasicItem`；自动拾取必须排除 `PetSystem.groundItemClaims`、`PetSystem.activePets` 认领目标、已部署陷阱（`deployedFlag`）、插在怪身上的箭（`stuckHost`）、集装箱隔墙物品以及仍在弹跳的 `DropEffect`。

---

## 第五章：制作配方、熔炉冶炼、粉碎台与建造扣料暗坑

### 5.1 `RecipeData.craftTime` 的真实单位是「游戏天」
- **真相**：在原版 `RecipeData` 中，`craftTime` 的单位既不是秒也不是游戏分钟，而是 **「游戏天」（`1.0f` = 24 游戏小时 = `1440` 游戏分钟）**！
- **踩坑表现**：以为单位是秒写了个 `craftTime = 15f`，结果玩家点一下制作，角色要连续搓 15 天直接饿死。
- **正确解法**：按游戏分钟设计耗时时必须换算 **`craftTime = minutes / 1440f`**。

### 5.2 【极易踩空】石炉与电熔炉完全不读 `CraftPlatform.furnace` 配方！
- **实测原生汇编验证（`ProductionManager.MeltOneMaterial` `RVA=0x536B60` & `MeltOneMaterialFractional` `RVA=0x536300`）**：
  原版石头熔炉与电熔炉**根本不走 `RecipeData` 和 `CraftPanel` 系统**！它们的工作逻辑是：
  1. 从熔炉输入库存（`inventoryData1`）的**最后一个格子**（`itemList[Count - 1]`）抽取待炼物品；
  2. 直接读取该原料 **`ItemAttr.meltItems`**（`int[]` 产物 ID 数组）与 **`ItemAttr.meltYieldFloat`**（产出倍率，支持小数，余数记在 `ProductionData.meltCarryItemIds / meltCarryValues` 中跨次累积）；
  3. 当 `meltItems` 为空时，熔炉不会识别该矿石/废料！
- **正确解法**：给《隔离区》添加任何新矿石/新矿粉（如铝土矿、钛矿、铅锌矿）并希望它能放进原版石炉或电熔炉熔炼时，必须为原料 `ItemAttr` 正确赋值 `meltItems` 与 `meltYieldFloat`；若是多原料混合合金配方，则必须挂钩 `MeltOneMaterial` 或使用自定义合金炉设施。

### 5.3 配方解锁存档保存与全图 NPC 无效刷新
- **真相**：仅把 `attr.unlockByDefault = true` 改在 `ItemAttr` 上还不够，玩家读取旧档或切换地图时，制作面板依然看 `CharacterData.unlockedCraftItems` 列表；反之如果在 `CharacterData` 钩子里不筛选对象，全图每一个刷出来的丧尸/NPC 角色数据初始化时都会跑一遍全量解锁检查并疯狂刷日志。
- **正确解法**：同步把新物品 ID 写入本地玩家 `GameController.instance.playerCharacter.characterData.unlockedCraftItems`，并在钩子开头用 `cd.Pointer == playerCd.Pointer` 一票拦截所有非玩家 NPC。

### 5.4 原版「制作」与「建造」是三套完全割裂的扣料系统
- **真相**：
  1. **工作台/手搓制作 (`CraftingPanel`)**：只读 `character.nearInventoryDataList`（挂钩 `Character.FindNearInventory` 可把远程箱子接入）；
  2. **按 `B` 打开的建造菜单 (`ConstructionPanel`)**：**完全无视 `nearInventoryDataList`**！左侧绿点走 `CheckHaveEnoughMaterials`，右侧详情和红字走 `ShowBuildingInfo`，实际扣除走 `Character.GetTotalItemNumberByID` / `HasItem` / `RemoveItemsFromCharacter`；
  3. **地面蓝图按 `F` 投料 (`BuildInfoPanel.UpdateBuilding`)**：自己会调用 `playerCharacter.HasItem(id, 1f)` 与 `RemoveItemsFromCharacter(id, 1f)`。**严禁**在 `UpdateBuilding` 前先从仓库往玩家背包“预塞 1 个材料”，否则当背包里本就有该材料（或装有套包插件）时会发生**双倍扣料**！

### 5.5 垃圾粉碎台 (`Grinder`) 销毁区防误接入仓库网络
- **真相**：`TerrainObject_Furniture_Inventory_Grinder` 的格子划分了「待粉碎区」与「销毁区」，放进去的东西会被瞬间绞碎回收。如果做全图智能仓储时把它当普通箱子扫描接入，玩家一键存入会把家底全部送进粉碎机销毁！
- **正确解法**：识别储物容器时显式排除 `TerrainObject_Furniture_Inventory_Grinder`、`TerrainObject_Production_Furnace`、`ElectricFurnace` 等带有破坏性/专用槽位语义的物体。

---

## 第六章：地形实体、采矿伐木、建筑搬运与电力网 (`TerrainObject` / `ProductionManager`) 暗坑

### 6.1 【实机核心缺陷根因】为什么拿枪打矿/打树比镐子快，甚至能“越打掉越多”？
- **实测原生汇编验证（`TerrainObject_Ore.OnHit` `RVA=0x60F0A0` & `TerrainObject.OnHit` `RVA=0x5766F0`）**：
  1. **完全无视工具与伤害类型**：`TerrainObject_Ore.OnHit` 在调用基类 `TerrainObject.OnHit` 之前，直接提取当前 `objectData.hp` 与传入的原始 `m_damage`：
     `oldSteps = Floor(oldHp / generateHPInterval)`
     `newSteps = Floor((oldHp - m_damage) / generateHPInterval)`
     `dropCount = oldSteps - newSteps`
     这里**既没检查伤害是不是子弹 (`damageType`)，也没乘 `efficientTool` 工具倍率**！步枪射速极快、一秒上千伤，直接把矿石瞬间敲爆喷满地矿。
  2. **负血量溢出凭空刷矿漏洞**：`TerrainObject_Ore.OnHit` 对 `oldHp - m_damage` **没有截断到 `>= 0f`**！假如矿石只剩 `5` 滴血，一发重狙轰出 `1,500` 伤害，`oldHp - m_damage = -1495`，`Floor(-1495 / interval)` 算成巨大负数，相减后直接把那最后 5 滴血凭空变成几十块矿石喷出来！
- **正确解法**：开发采集大修或工业模组时，在 `TerrainObject_Ore.OnHit` 与 `TerrainObject.OnHit`（对树木）挂载 `Prefix`：先校验攻击来源与 `damageType`（对实弹射击矿石大幅衰减伤害、触发跳弹特效且置零完整矿产出；对树木同样屏蔽实弹完整圆木/树脂产出），并把有效扣血 `effectiveDamage` 钳制在 `Mathf.Min(effectiveDamage, objectData.hp)` 以彻底堵死负血刷矿漏洞。

### 6.2 玩家自建建筑默认有 `0.2x` 免伤保护 (`PLAYER_BUILT_DAMAGE_MULTIPLIER`)
- **实测确认（`TerrainObject.OnHit` 常量 `0x183AFDBCC = 0.2f`）**：`TerrainObject.OnHit` 会检查 `objectData.isPlayerBuilt`，若为玩家自己造的设施，传入伤害自动乘以 **`0.2f`**。制作新建筑或测试玩家建造物耐打度/拆毁阈值时须计入这 5 倍有效血量换算。

### 6.3 按 `Q` 抱起建筑 (`IsLifted`) 仍在场景激活的幽灵连线坑
- **真相**：玩家按 `Q` 抱起箱子、发电机或机器时，该 `TerrainObject` **既没有 `Destroy` 也没有禁用 `activeInHierarchy`**，仅仅是 `obj.IsLifted == true` 且 `player.liftingTerrainObject == obj`！（另注意：`TerrainObject.liftedObject` 在 IL2CPP 元数据中是实例属性而非静态属性）。放下后自建建筑 `terrainObejctGUID` 不变、只有世界坐标变了。
- **正确解法**：扫描基地建筑与电网设备时必须排除 `obj.IsLifted || player.liftingTerrainObject == obj`；状态缓存签名必须纳入 `WorldPos`，并挂钩 `LiftTerrainObject` / `PlaceTerrainObject` / `OnBuildFinish` / `DestroyTerrainObject` 实时刷新缓存。

### 6.4 建筑近身 `[F]` 交互改名误吞 `[Y]` 拆除项陷阱
- **真相**：靠近任何可拆除玩家建筑时，原版交互列表中默认自带按 `[Y]`（通过 `InputManager.instance.GetKeyName(GameController.instance.dismantleInteractKey)` 动态获取）拆除功能。若遍历交互选项改按钮名字时只找第 1 项而不排除关键词，容易把 `[Y] 拆除` 覆盖成定制按钮导致建筑无法拆除。
- **正确解法**：匹配交互项时先跳过含 `"拆除"` / `"Dismantle"` 的选项，再插入或置顶自定义交互条目。

### 6.5 【工业模组必踩】电网连接与自定义发电机硬编码陷阱 (`ProductionManager`)
- **实测原生汇编验证（`ProductionManager.IsElectricNode` `RVA=0x536010` & `IsGeneratorType` `RVA=0x536120`）**：
  1. 一个建筑想要接进原版电线杆电网，其 `TerrainObjectAttr` 必须同时满足 `isProductionObject == true` 且要么是 `electricConsuming == true`，要么 `productionObjectType` 属于 `StirlingGenerator(3)`、`ElectricPole(4)`、`LightingDeviece(5)`、`Printer(6)`、`BatteryCharger(7)`、`SolarPanel(8)`、`EnergyStorage(9)`。
  2. **致命硬编码**：`ProductionManager.IsGeneratorType(ProductionObjectType t)` 内部仅用两条指令判断 **`t == StirlingGenerator (3) || t == SolarPanel (8)`**！除此之外的任何自定义 `ProductionObjectType` 枚举值都不会被电网识别为发电机电源，且 `SolveElectricGrids` 只分流调度 `UpdateStirlingGenerator` 和 `UpdateSolarPanel`！
- **正确解法**：新增任何需要接入原版电网的新工业机器（破碎机、化工塔、生物培养舱），都要设 `isProductionObject = true`、`electricConsuming = true`、`electricWattage > 0` 并配好 `wireConnectPoint`；而新增任何发电设备（如小型核反应堆、生物质发电机），必须要么在注册 `TerrainObjectAttr` 时复用 `StirlingGenerator (3)` 并接管燃料消耗/热源逻辑，要么对 `IsGeneratorType`、`IsElectricNode` 与 `SolveElectricGrids` 成套打补丁。

### 6.6 读档偶发 `craftFinishFlag == false` 半透明蓝图错位
- **真相**：极少数多模组/联机读档场景下，已建成且带有库存或正在运行的自建建筑可能出现 `objectData.craftFinishFlag == false`，导致被误判成未完工蓝图而失效。
- **正确解法**：若检测到自定义建筑虽 `craftFinishFlag == false` 但已无未完成建造工序（`buildSequenceData == null` 且已拥有有效库存/非半透明预览态），自动执行一次完工状态自愈兜底。

### 6.7 【机器动效必踩】生产设备对象池 (`OnPushToPool`) 幽灵特效残留与原版零件分层机制
- **原版机制实测（`Assembly-CSharp.dll` & `resources.assets`）**：原版生产设备并不是笨重的整图序列帧，而是采用「静态机身底图 + 透明可动零件/发光叠层 + 代码实时驱动」的轻量架构：
  - **`TerrainObject_Production_StirlingGenerator`**：由机身 `StirlingGenerator_0` + 透明零件图 `StirlingGenerator_Parts`（活塞、绿灯、炉火）组成，运行时通过 `cylinderTransform` 在 `cylinderStartLocalPos` ↔ `cylinderEndLocalPos` 之间按 `cylinderLoopTime` 往复移动，并联动 `runningEffectObject`、`smokeParticle`、`runningAudioSource` 与 `heatSourceId`；
  - **`TerrainObject_Production_Furnace` / `ElectricFurnace`**：叠加 `Furnace_Stone_FireLight` / `ElectricFurnace_Glow` 发光栅格随启停状态变化；
  - **`TerrainObject_Production_Printer`**：进一步拆为 `Bottom / Top / PrintRail / PrintHead / GlassDoor` 五层结构，在 `UpdatePrinter` 中驱动 `printHead` 往复扫描与 `printerHeadLight`；
  - **`TerrainObject_Production_EnergyStorage`**：叠加 `EnergyStorage_Charge` 电量条，按 `storedRatio` 动态插值变色；
  - **`TerrainObject_Production_Furniture`**：通过静态字典 `s_layerSpriteCache` 与 `PickBySuffix` / `CollectFramesBySuffix` 统一管理分层与多朝向贴图。
- **致命暗坑（对象池幽灵特效残留）**：全程序集共有 **16 个** `TerrainObject_Production*` 类，其中包含 `StirlingGenerator`、`ElectricFurnace`、`Furnace`、`Heater`、`Stove`、`StreetLight`、`SolarPanel`、`EnergyStorage` 等生产设备均覆写了 **`OnPushToPool()`**（且 `TerrainObject_Production` 基类自身也实现 `OnPushToPool`）——这说明生产建筑在切区块、拆毁或重载时并不会被直接 `Destroy`，而是**整体回收到对象池里等待下次重新生成复用**！如果模组给工业设备挂了自定义活塞/冲头/电弧/气泡子物体（`SpriteRenderer`、`Light2D`、`ParticleSystem`、`AudioSource`）或注册了热源 `heatSourceId`，却只写在 `OnDestroy()` 里清理、漏掉了 **`OnPushToPool()`**、**`OnDisable()`** 以及按 `Q` 抱起时的 **`UpdateLifted()`**，下一次池子弹出复用实例时就会带着“前世”的幽灵蓝光、悬空零件或关不掉的电机声直接糊在别的建筑/坐标上！
- **正确解法**：所有自定义动效零件、光效、粒子与音效子物体一律挂在机器根节点下；必须在 **`OnPushToPool`**、**`OnDisable`** 与 **`OnDestroy`** 三处统一复位坐标并隐藏/停止全部动态组件、同步注销 `heatSourceId`；同时当 `IsLifted == true`（按 `Q` 抱起）或 `isPowerSwitchedOn == false`（断电/关闭电源开关）时立即冻结动效并归位零件。此外**三明治图层遮挡与停机实件保持铁律**：凡穿越机身横梁、炉壁前唇或气缸外壳的可动杆件（如液压冲头杆、电弧电极柱、气缸活塞），必须拆出独立 **`*_front_frame` 前景遮罩层**按「机身底图 → 内腔防重影背板 → 可动杆件 → 前景机身框 → 自发光叠层」夹心排序，防止机械杆件浮在顶梁外侧穿模；停机/未运行态仅关闭发光叠层与粒子，实体机械动件必须归位于原点（`dy = 0`）保持渲染，严禁整层隐藏导致设备外观“缺块消失”。

### 6.8 原版种植盆 (`TerrainObject_PlantingPot`)、部署炮台 (`DeployableItem_Turret`) 与区块属性 (`ChunkData.propertyPairs`) 自动化接入要点
- **原版机制实测（`Assembly-CSharp.dll` 静态扫描确认）**：
  1. **自动化农业底层接口 (`TerrainObject_PlantingPot` & `CropData`)**：
     - 玩家可造可管的花盆/农田全部走 **`TerrainObject_PlantingPot`**（区别于地图野生作物 `TerrainObject_Crop` 与野外采集植物 `TerrainObject_Plant`）；
     - 完整状态与堆肥均持久化在内置属性键 `PROP_SEED_ID` / `PROP_GROWTH` / `PROP_WATERED_UNTIL` / `PROP_HARVESTED` / `PROP_HARVEST_COUNT` / `PROP_FERTILIZED` / `PROP_FERTILIZER_MUL` / `PROP_FERTILIZER_BONUS` 中，单机核心逻辑为 `PlantCore` / `ApplyWatering` / `ApplyFertilizer` / `HarvestCore` / `UprootCore`，联机必须分流调用房主权威方法 **`NetHostPlant`** / **`NetHostWater`** / **`NetHostFertilize`** / **`NetHostHarvest`** / **`NetHostUproot`**；
     - `CropData` 内建多茬再生判定 `SupportsRegrow`（`regrowFromStage` / `maxHarvestCount`）及环境乘数 **`indoorGrowthRate`** / **`undergroundGrowthRate`** / **`coldGrowthRate`** 与单次耗水量 `waterCostMl`，室内全光谱水培设备可通过挂钩环境修正实现无视室内/低温减产。
  2. **炮台全自动装弹、充能与空弹壳回收 (`DeployableItem_Turret`)**：
     - 原版 4 类部署炮台（`DeployableItem_Turret_MachineGun` / `Crossbow` / `Laser` / `Tesla`）全部继承 `DeployableItem_Turret`，并统一注册进全局静态快照 **`DeployableItem.ActiveDeployableItems`**（无需全图 `FindObjectsOfType` 即可 $O(1)$ 遍历附近炮台）；
     - 每座炮台直接暴露 `IsAmmoItem`、`ammoCapacity`、`ammoCount`、`ammoItemId`、`batteryWh`（能量武器炮台）以及地面壳堆/存档字段 `PROP_AMMO` / `PROP_BATTERY_WH` / **`PROP_SHELLS`**，同时提供现成的联机权威接口 **`NetHostLoadAmmo`**、**`NetHostInsertBattery`** 与 **`NetHostTakeShells`**！做自动装弹器时严禁直接硬改私有字段，应走上述权威同步方法并在单机与房主间保持一致。
  3. **区块有限矿床与原版物流底子 (`ChunkData` & `ProductionData`)**：
     - `ChunkData` 原生拥有 **`ChunkType`**（共 `43` 种官方区域枚举：`Field` / `Farm` / `MiningField` / `BioLab` / `NuclearPlant` 等）、`chunkLevel`、`oreDensity` 与可随区块自动序列化保存的 **`propertyPairs`**（通过 `SetProperty` / `GetProperty` 读写）——最适合直接存储沉浸工程风格的“区块有限地下矿床储量”；
     - `ProductionData` 原生自带 `ProductionObjectType.TransportBelt (1)`、`UpdateTransportBelt` 以及 `inputProductionObjectList` / `outputProductionObjectList` 路由列表，自研点对点物流管道与电网连线展示可完美复刻 `ElectricWireDisplay` / `TerrainObject_Ventilation` 的轻量化思路。

### 6.9 `CraftPlatform` 枚举固定 (`0..13`) 与跨模组「零剧透隐藏联动工作台」架构要点
- **原版源码核查（`Assembly-CSharp.dll` 实证）**：
  - `CraftPlatform` 为固定 `enum`，共计 `14` 项整数槽位：`byhand = 0`, `simpleWorkbench = 1`, `workbench = 2`, `reloader = 3`, `furnace = 4`, `simpleLathe = 5`, `advancedLathe = 6`, `injectionMold = 7`, `Cooking = 8`, `ChemicalBench = 9`, `MedicineBench = 10`, `CanWrapper = 11`, `Printer_Plastic = 12`, `Printer_Metal = 13`。
  - 工作台与打印机分别继承 **`TerrainObject_Furniture_Workbench`**（字段 `craftPlatform`，入口 `OpenCraftPanel(Object)`）与 **`TerrainObject_Production_Printer`**（带 `craftPlatform`、`OpenCraftPanel(Object)`、`ShowPrintingItem(Sprite)`），均统一打开 `CraftPanel.OpenPanel(CraftPlatform, GameObject)`（注意底层拼写为 `InitInventory_WorkBeanch`）。
- **跨模组「零剧透隐藏联动工作台」标准实现（如 `ZedIndustry` 为 `ZedArsenal` / `ZedRV` 提供专属工作台）**：
  1. **缺模组时彻底隐身**：工作台对应 `TerrainObjectAttr.unlockByDefault = false`，未检测到目标兄弟模组时严禁写入建造面板与搜索列表，并同步保持 `characterData.unlockedCraftItems` / `unlockedBuildings` 净空（避免玩家单装《废土重工》时看到空配方黑箱工作台导致困惑或剧透）。
  2. **按实机 `TerrainObjectAttr.id` 精准分流专属配方**：不建议硬覆写原版有限的 `CraftPlatform (0..13)` 去跟原生工作台混在一起；最干净的做法是在打开工作台 `TerrainObject_Furniture_Workbench.OpenCraftPanel` / `CraftPanel.OpenPanel` 时记录当前交互台实体 `building/terrainObjectAttr.id`（如 `889670` 军工枪械数控工坊、`889671` 房车外接补给坞），或者给自建专有工作台赋予高位自定义 `CraftPlatform` 值（例如 `(CraftPlatform)90`）并挂载在 **`ItemAttr_Crafting / RecipeData`** 与过滤回调上，实现「同一模组内多台专属工作台各管一摊、互不串配方」，卸载兄弟模组时无损隐藏且不坏档。

---

## 第七章：远程武器、弹匣、配件拼装与改装台 (`WeaponModifyPanel`) 暗坑

### 7.1 `GenerateGunSprite` 负耐久变纯红陷阱
- **真相**：原版 `ItemManager.GenerateGunSprite` 内部根据 `1f - Mathf.Clamp01(durabilityFloat)` 对枪身/配件贴图进行红色线性插值染色！若代码想表示“不展示耐久/满耐久”而习惯性传入 `-1f`，`Clamp01(-1f)` 会被夹成 `0f`，导致组装出来的枪/配件**整把染成 100% 纯红**！
- **正确解法**：无损/不染色合成时**必须传入 `1.0f`**（代表 0% 染红），并同步保持基底 `pixelsPerUnit` 与配件图一致。

### 7.2 自定义枪 `2×2` 空占位区导致指引线回指中心
- **真相**：部分自绘或工具生成枪械 JSON 里含 `<= 2×2` 的空白占位块用于保持矩形画布对齐；若合成拼装时未剔除这些小占位块，空槽默认指向坐标就会退化回 `(0, 0)` 弹匣中心；此外加装长消音器或加长枪托导致合图画布向右/向左扩展时，机匣基准原点也会跟着发生像素漂移。
- **正确解法**：合图前先过滤掉 `<= 2×2` 空图层，合图后实时记录机匣偏移量 (`baseRectOut`) 并重新计算所有槽位指引线世界锚点。

### 7.3 `WeaponModifyPanel` 第 4+ 槽位点击锁定、绿条铺屏与排版挤飞三大坑
- **暗坑 A（第 4 槽 `blocksRaycasts = false`）**：原版 `RefreshSlotMarkers` 的 `default` 分支会把槽位下标 `>= 4`（超出默认槽）的 `CanvasGroup.blocksRaycasts` 关成 `false`，只改透明度依然点不动。需在 `RefreshSlotMarkers` Postfix 同步设 `blocksRaycasts = compat` 与 `interactable = compat`，并保证 `duraFillImage.raycastTarget = false`。
- **暗坑 B（巨型绿色矩形铺满屏幕）**：原版靠 `duraFill.sizeDelta = new Vector2(ratio * 34f, 0f)` 控制耐久绿条宽度；如果错误去拉伸 `duraFill.anchorMax`，绿条会撑爆成整块绿色背景板。
- **暗坑 C（第 3 槽被挤到最左墙角）**：原版改装面板每排按最多 2 个槽位排版，一旦同一排塞入 3 个槽（如枪托 + 弹壳收集器 + 下挂导轨），中间槽坐标会被归零丢到最左边。必须手动接管上下两排全部槽位坐标居中展开。

### 7.4 改枪台/密码锁关闭重开虚拟容器吞枪陷阱
- **真相**：打开 `WeaponModifyPanel` 或 `CombinationLockPanel` 时，原版会拍下当前打开的 `LootInventoryPanel` 堆栈，并在关闭弹窗时自动调用 `RestoreLootStackFromContext()` 重开之前的容器。若模组在此期间关闭了自己的虚拟汇总窗口 `_windowInv`，重开后玩家面对的是一个无人接管的幽灵空壳容器，往里拖枪就会在下次切窗口时被吞掉！同时，把影子副本送去改枪/修枪会导致改动无法写回原箱。
- **正确解法**：打开子弹窗瞬间先挂起模组窗口并将操作目标切换为原箱真实 `ItemData`；在 `OpenPanelCore` 加进入重入锁（必须在调 `OpenPanel` **之前**置位防关窗后立即自触发死循环）；检测到非预期幽灵空壳重开时立刻抢救物品并销毁空壳。

### 7.5 `RepairAllGunPartsOf` 禁塞负数下标
- **真相**：在原版 `RepairAllGunPartsOf` 回调内第二重循环会直接按索引读写 `itemData.properties[index]`。若把模组扩充槽位（比如 `-4`）或负数标记直接塞进原版 `repairableList`，当场发生数组负下标越界闪退！
- **正确解法**：自定义槽位配件维修必须通过独立后缀逻辑结算材料与耐久恢复，绝不向原版 `repairableList` 写入负数下标。

### 7.6 弹匣互插校验与开膛待击
- **真相**：只要同口径且符合 `PrimaryAndSecondary` 默认条件，原版会让机枪百发弹链袋错误插进普通步枪/狙击枪。对专属弹链箱、特种弹匣需在 `ItemAttr_Magazine.IsMagazineFit` 后置补丁精确拦截；此外开膛待击枪械（如 PKM、M240B、AA-12）需置 `ammoPlusOne = false` 防止多塞一发膛内弹。

### 7.7 `WeaponModifyPanel` 弹壳收集器类型、`list[0] == null` 拆件行与激活后关窗冻屏三大硬坑 (`v1.7.2` 实证)
- **真相（来自 `GameAssembly.dll` 反汇编 `WeaponModifyPanel` `0x180960D90..0x18096DC00` 与 `BasicItemUI::OpenWeaponModifyPanel` `0x1813F4B10`）**：
  1. **`ShellCollector (3)` 槽位的候选物品不是 `ItemAttr_GunPart`，而是 `ItemAttr_Backpack` (`isShellCollector == true`)**：在 `WeaponModifyPanel.GetCandidates(GunPartType)` 后置补丁中若直接对所有候选物品 `TryCast<ItemAttr_GunPart>()`，会把 `GunPartType.ShellCollector` 列表整表清空！遇到 **`489` 白隼战术霰弹枪**（`weaponType = ShotGun`，`partModifiable = [false, false, false]`，`shellId = 1000`，仅开放弹壳收集器槽位）时，面板 `Refresh()` 会锁死其余 4 个槽位并立即自动选中 `ShellCollector (3)`，直接落入零候选空白界面；
  2. **`GetCandidates` 固定在 `list[0]` 插入 `null` 代表顶部「无 / 拆下配件」行**：`BuildCandidateRow`、`SetDescription`、`InstallCandidate` 与自定义下挂 `OnBeforeChangeGunPart` 均显式支持 `null` 作为“一键卸载当前槽位”；过滤候选列表时若顺手删掉 `item == null`，会让全武器全槽位丢失顶部拆卸选项；
  3. **`OpenWeaponModifyPanel` 先暂停激活面板再关背包**：原版先调用 `WeaponModifyPanel.instance.OpenPanel(weaponData)`（执行 `ClientBeginSuppressLootClose()` + `gameObject.SetActive(true)` + `Refresh()`，且激活后 `Update()` 每帧强制 `GameController.SetTimeScale(0f)`）**之后**才关闭玩家/战利品背包面板；一旦 `OpenPanel` / `Refresh` 内出现任何未捕获异常，会造成改装窗口卡在激活态永久锁死 `Time.timeScale = 0`。
- **正确解法**：
  - `FilterModifyCandidates` 对 `slotType == GunPartType.ShellCollector` 直接提前 `return`，并在常规配件循环中保留 `if (item == null) continue;`；
  - 对 `WeaponModifyPanel.OpenPanel` 与 `Refresh` 挂载 `[HarmonyFinalizer]`，捕获异常后调用 `RestorePausedTimeScale()`、`ClientEndSuppressLootClose()`、停用并销毁异常面板后返回 `null` 抑制异常，同时勿忘遵守 `10.1` 绝不访问 `WeaponModifyPanel.instance` 属性。

---

## 第八章：载具系统与 3D/2D 混合渲染 (`BasicVehicle`) 暗坑

### 8.1 `BasicVehicle.OnHit` 吞伤问题
- **实测确认（`BasicVehicle.OnHit` `RVA=0xAD3BE0` + `ZedNemesis` 实测）**：当攻击者 `BasicCharacterController attacker` 传入异常（如自定义非标准 AI / 无效阵营引用）或部分超高血量定制载具（如 `25,000 HP` 泰坦机甲）受击时，`BasicVehicle.OnHit` 内部可能提前跳过不扣车体血量，导致打载具“不掉血”。
- **正确解法**：自定义伤害系统击中载具时，除了调用 `OnHit`，应在后置检查车体耐久是否按预期下降；若被吞伤，直接同步扣减 `vehicleBodyWorkHP` 与 `vehicleData.vehiclePartDatas` 中 `bodyworkData.hp`，并按载具上限分级换算反馈（叠加受击震动与音效）。

### 8.2 大体积载具碰撞箱把近战怪卡在攻击圈外
- **真相**：大型载具（卡车/重装甲/机甲）物理碰撞箱边缘距离中心点往往长达数米；如果近战敌人仍按 `Vector2.Distance(enemyPos, vehicle.transform.position)` 判攻击距离，怪贴着车壳站死也够不着中心点，永远挥不出拳头/锤子！
- **正确解法**：对载具的一切近战索敌与伤害半径判定，必须改用 `veh.GetClosestBodyPoint(myPos)` 计算贴外壳表面距离。

### 8.3 登车驾驶 `DrivingPanel` 强弹与 `isDriving` 渲染层沉底
- **真相**：玩家进入载具后，原版强制打开 `DrivingPanel` 并在部分角色/怪物的渲染判定中因 `isDriving` 状态改变导致贴图 `SortingLayer` 退回地板层下。
- **正确解法**：若定制载具自带驾驶座舱 HUD，须在 `DrivingPanel.OpenPanel` Prefix 直接拦截并在 `Update` 检查关闭原版驾驶板；自定义实体（强敌/无人机/特效）必须显式锁定到角色或载具渲染层（`Character` / `VehicleQuadRenderer.sortingLayerID`）并严禁受本地驾驶状态降层影响。

### 8.4 自定义载具读档/跨区重生成变回原版卡车（含 `1.0.20` 签名变动）
- **真相**：原版载具生成与读档分散在 4 个独立入口：`BasicVehicle.Init`、`ChunkData.SpawnVehicleOnLayer`、`InGameController.AddVehicle`、`InGameController.LoadPlayerVehicles`；漏挂任何一个入口，存档读回来或离开再返回区块时，自定义机甲/改装车就会瞬间打回原形变成一辆普通卡车！且改完视觉后不调用 `MarkVehicleVisualDirty(4)` 图集缓存不会刷新。此外《隔离区》`1.0.20`（`Assembly-CSharp 2.0.0.668`）为 `InGameController.AddVehicle` 与 `ChunkData.SpawnVehicleOnLayer` 新增了末尾参数 `bool allowNoChunkSpawn = false`，旧版本按固定参数个数/旧签名反射或补丁会失效报错。
- **正确解法**：在 `VehicleData.inventoryData.inventoryId`（或车厢标记串）写入模组专属识别前缀，并同时对上述 **4 个入口** 挂载重建补丁；反射调用 `AddVehicle`/`SpawnVehicleOnLayer` 时需兼容新版 `allowNoChunkSpawn` 参数并提供旧签名回退；同时为支持旧存档兼容救援并拦截 `ApplyBodyVisual` / `RefreshVehicleDisplay` / `RefreshVehicleAppearance`。

### 8.5 高耸/宽肩载具「防卡窄路小碰撞圈」导致敌方步枪一梭子打空陷阱
- **实测确认（`ZedTitanMech v1.2.6` 实机定位）**：为避免大型载具或双足机甲在林间/门口卡死，若只把 `BasicVehicle` 实体行走碰撞体缩成小圆（如 `1.95m`），宽达 `4.6m` 的双肩与机身外廓全是无碰撞空气；而原版 AI 瞄准会切向载具碰撞圈外缘，叠加枪械散布与高穿透步枪弹直接穿背而出，导致敌人一梭子扫过来几乎全空或每发只掉极少血。
- **正确解法**：保留 `1.95m × 1.95m` 小号实体行走碰撞体保证过窄门不卡树，同时在同物理层挂载贴合视觉立姿轮廓（如 `3.25m × 4.10m`）的 `isTrigger = true` 复合装甲受弹判定壳；在 `BasicBullet` 命中载具前瞻校验中对来袭敌弹清零 `penetrate` 与 `bounce` 防穿背，并为本机甲火神炮出膛瞬间的子弹登记双碰撞体免疫（防自伤）。

### 8.6 `BasicVehicle.Update` 静止时跳过压草上报导致载具突然浮到高草层之上陷阱
- **实测原生汇编验证（`ZedTitanMech v1.2.7` `TerrainGrassController` 排查）**：`TerrainGrassController.UploadPressers` 每帧都会先关闭没有收到踩草压平事件的地块的 `TerrainGrassCell.frontRenderer` 前景草遮挡层以节省渲染开销。徒步角色哪怕站着不动也会每帧上报踩草（上车后角色自身停止上报），而 `BasicVehicle.Update` 写死了**仅在 `isInScreen && realVelocity.sqrMagnitude > 0.25f` 时**才调用 `TerrainGrassController._instance.PressGrass(...)`！一旦载具/机甲刹停，下盘前方的高草遮挡层在当帧关闭，整台车或机甲会瞬间浮到草地最上方。
- **正确解法**：挂载 `BasicVehicle.Update` Postfix，当自定义载具同楼层驻停（`realVelocity.sqrMagnitude <= 0.25f`）且处于屏幕上时，补调 `TerrainGrassController._instance.PressGrass(vehiclePos, 2.4f, 1.1f)` 持续维持地面压草状态（已在行进中时不重复调用）。

### 8.7 `GameController.SonarWaveEffect` 波速符号反转与屏幕 UV 折射过曝大白圈陷阱
- **实测 Shader 反编译验证（`Shader Graphs/SonarRipple_Distortion` `ZedTitanMech v1.2.8`）**：原版声呐/子弹波纹与首领砸地空气折射波纹共用 `SonarRipple_Distortion`，其核心相位计算为 `sin(dist * _WaveFrequency + _TimeParameters.x * _WaveSpeed)`：
  1. 波纹**向外扩张传播必须传入负值 `waveSpeed`**（例如子弹拖尾微涟漪 `-2 ~ -6`，重踏/首领大波纹 `-28 ~ -36`），传正值会变成向心内吸；
  2. `distortionStrength` 直接作为整张全屏纹理 `[0..1]` UV 的折射偏移倍率，原版精细安全区间仅为 **`0.008f ~ 0.025f`**；若误填 `0.5f+` 或 `0.85f`，UV 采样会超出边界夹死到边缘白像素，瞬间炸成刺眼大白圈。
- **正确解法**：严格锁定负向 `waveSpeed` 与 `0.008f ~ 0.025f` 低饱和 `distortionStrength`，可模仿原版以 `t = 0.055s / 0.125s` 分段触发外圈小涟漪形成空气折射层次感。

### 8.8 后置全屏扭曲通道 (`DistortionLayerFeature`) 盖在载具之上陷阱与 `ManualBlitTexture` 动态轮廓遮罩解法
- **实测 URP 管线验证（`ZedTitanMech v1.2.9` `CustomBlitTextureFeature` / `DistortionLayerFeature`）**：
  1. 渲染管线在主场景与后处理全部画完后，`CustomBlitTextureFeature`（`RenderPassEvent = 600`）先将干净的 `_cameraColorTarget` 拷贝进 `Resources.Load<RenderTexture>("ManualBlitTexture")`，随后 `DistortionLayerFeature`（`RenderPassEvent = 605`，渲染 `Layer 1 = TransparentFX`）绘制 `SonarWaveEffect` 与 `ScreenDisturbanceManager`，把半径内的前景人物/机甲/草丛像素一并扭曲；因此单调普通精灵 `sortingOrder` 无法让波纹躲开机身；
  2. 同时 `Shader Graphs/SonarRipple_Distortion` **不可**拿来做纯透明/直通遮罩——其顶点着色器会把顶点乘以 `unity_SpriteProps.xy`，片元着色器还会对 `sin(...) <= 0` 的半周环带直接 `discard`。
- **正确解法**：将与机体关联的无遮罩全屏热浪调用剔除，并在 `Layer 1 (TransparentFX)` 上基于角色/机甲紧凑子网格构建轻量化双面轮廓遮罩，使用 **`Unlit/Texture`**（主贴图指向原版 `ManualBlitTexture`，`renderQueue = 3050` 置于波纹之后、`sortingOrder + 500`、`z = -0.05f`），同时在 **`CameraControl.LateUpdate` Postfix** 中将轮廓网格各顶点的屏幕投影坐标换算为 `(ndc * 0.5 + 0.5)` 同步写入遮罩 UV：震波播放期间即把干净无扭曲（且完整保留昼夜光影与脚下前景草层）的原画本体严格盖回波纹前方，让波纹严丝合缝压在机甲身下荡开。

---

## 第九章：角色、丧尸、分部位受伤与 AI 战斗 (`HumanCharacterController` / `ZombieController`) 暗坑

### 9.1 徒步玩家分部位受伤系统：传 `null` 部位必造 `0` 伤！
- **真相**：`HumanCharacterController` 开启了精细分部位受伤机制（头/躯干/四肢独立血量）。直接给伤害接口传入 `bodyPart = null`，原版判定没有命中任何人体部位，会**直接吞掉伤害造成 0 扣血**！
- **正确解法**：任何自定义怪物或环境伤害打在徒步角色身上时，必须从玩家 `characterBodyParts` 中挑选真实的非衣物实体 `CharacterBodyPart`（如躯干），优先走 `OnHitByCharacter`，并在受击未足额生效时提供直扣保护兜底。

### 9.2 `CharacterCollider` 物理层隐身陷阱与宿主染色覆盖
- **真相**：
  1. 若把自定义 2D 人物/怪物子物体放在了 `CharacterCollider` 物理碰撞层而不是 `Character` 渲染层，或者 `SortingLayer` 没与主角对齐，角色和武器在游戏视角中会**完全隐身**！
  2. 劫持原版丧尸控制器做自定义强敌时，宿主自身的 `SortingGroup` 与每帧执行的 `ZombieController.UpdateColor` / `BasicCharacterController.UpdateColor` 会把自绘立绘重新染黑/覆写透明度或隐藏，且镜像转向 (`IHeadingMirroredCreature`) 容易让左右贴图偏移。
- **正确解法**：可视化网格/精灵严格挂 `Character` 层且对齐主角 `sortingLayerID`；劫持原生 AI 时同步接管/禁用宿主原版渲染器，并向 `UpdateColor` 挂载拦截补丁锁定自定义部件配色与层级。

### 9.3 AI 弹道射线被矮杂物阻挡陷阱
- **真相**：如果直接用无差别物理射线判子弹遮挡，草丛、矮垃圾堆、低矮路标、甚至地上物品都会挡住 AI 射击视线。
- **正确解法**：弹道遮挡检测仅过滤 `Building` 与 `Doors` 等实体阻挡层，放行矮杂物，并允许射线命中玩家躯干 `Trigger` 判定盒；对正在驾驶大型载具的目标，将射线瞄准高度贴合至载具中心高度。

---

## 第十章：UI 体系、136 个懒加载单例、防穿透与多语言暗坑

### 10.1 【全游戏 136 处雷区】严禁访问任何 UI 面板的 `.instance` 属性！
- **实测扫描结果**：全游戏共有 **136 个**带 `instance`/`Instance` 懒加载属性的 UI 类（如 `ConstructionPanel`、`CraftPanel`、`WeaponModifyPanel`、`TradePanel`、`ItemCodexPanel`、`PDAPanel`、`PauseMenuPanel`、`GenericConfirmPanel` 等）。
- **致命机制**：只要底层静态私有字段 `_instance` 为 `null`，任何代码读取一次 `XXXPanel.instance` 的 getter，就会**当场从 Resources 实例化一个完整全屏 Canvas 面板且 `gameObject.activeSelf` 默认是 `true`**！随后 `GameController.IsBlockedByUI()` 永远返回 `true`，导致玩家进游戏**鼠标变成小手图标、WASD 走路和所有交互按键全部失灵**！
- **正确解法**：
  1. 检测任何原版 UI 是否正在显示时，**只允许读取静态底层字段 `._instance`**（注意特例：`FurnacePanel` 的静态字段名是 **`_furnacePanelInstance`**！）；
  2. 同时检查 `inst != null && inst.gameObject.activeInHierarchy && inst.isShowing`（及 `canvasGroup.alpha > 0.01f`）才算真正打开；
  3. 最好只在原版面板自身方法（如 `ShowBuildingInfo`）的 Postfix 里改 UI，绝不在全局 `Update()` 轮询 `.instance`。

### 10.2 IMGUI 点击穿透原版 uGUI 与防自锁规则
- **真相**：在 `OnGUI` 中调用 `Event.current.Use()` **完全无法阻止** Unity 的 `EventSystem` / `GraphicRaycaster` 在同一帧向屏幕下方原版背包 (`PlayerInventoryPanel`) 或装备栏 (`EquipmentUI_New`) 发送点击射线！玩家点一下模组按钮，经常顺手把背后的衣服/武器卸下来或误触原版丢弃。
- **正确解法**：
  1. 维护所有可见模组 IMGUI 窗口与按钮的精确矩形列表，加上 `0.22s` 点击余震锁；
  2. 同步挂钩 `GraphicRaycaster.Raycast` Prefix（命中模组区 `return false`）、`EventSystem.RaycastAll` Prefix（清空结果并 `return false`）与 `EventSystem.IsPointerOverGameObject()` Postfix（命中时强制返回 `true`）；
  3. **自建 uGUI 画布防自锁坑**（如机甲战术座舱、空投配装板）：判定“拦截底层 uGUI”的坐标集合时，务必设置 `includeUguiPanels = false`，**不要把自己创建的 uGUI 面板矩形也拿去拦 `GraphicRaycaster`**，否则自己的 uGUI 按钮永远点不中！
  4. **Tab 键焦点抢夺坑**：Unity IMGUI 会在输入框激活时把按 `Tab` 关背包的操作劫持成跳焦点。在 `OnGUI` 处理事件前先拦截 `Tab` 键直接关闭/交还控制权，禁把光标锁死在搜索框。

### 10.3 并排浮窗与 `ButtonsPanel` / `FoodStackPanel` 的 `MouseDown` 抢关陷阱
- **真相**：左键点中物体弹出原版操作菜单（`ButtonsPanel._instance`）后，若模组在其右侧画了个并排快捷浮窗，玩家按下鼠标（`MouseDown`）想点模组按钮时，因为点击落在原版菜单框外，原版 `ButtonsPanel.Update()` 会在 `MouseDown` 当帧立刻自关隐藏！但 IMGUI 的 `GUI.Button` 要到 **`MouseUp`** 才算点击成功——如果在 `Update` 里跟着原版菜单一起关浮窗或重算 X 坐标，按钮在 `MouseDown` 与 `MouseUp` 之间就会瞬移或消失，100% 点空！
- **正确解法**：挂钩 `ButtonsPanel.ClosePanel` 与 `FoodStackPanel.ClosePanel` 的 Prefix（鼠标在模组浮窗矩形内或正在拖拽滑条时阻止其自关），锁定缓存上次测得的 `_frameRect` 坐标防横移，等模组按钮真正执行完再统一手动收起原版菜单。

### 10.4 字体禁用 Emoji 与简/繁/英三语适配
- **真相**：原版字体 `ToolSelectPanel.GetFont()` 不含彩色 Emoji 字符（`🛸`、`🔧`、`⚠` 等全部渲染为丑陋方框 `□`）；且部分繁体社区语言包（如 `mod_zh-tw`）在 `LanguageController.GetLanguageType()` 里也会返回 `0`（Chinese）。
- **正确解法**：UI 界面严禁使用任何 Emoji（仅用纯汉字/英文与基础几何字符 `▲`、`▼`、`·`）；多语言检测结合 `GetLanguageType()` 与对常见词条（如 `UI_Backpack`）繁简体特征字探针识别，同时读取 `ItemAttr` / `TerrainObjectAttr` 时按当前语言分流读取 `englishName` 与 `name` / `chineseName`（不盲读 `chineseName` 避免污染英文端）。

---

## 第十一章：预编译存档序列化 (`ZedZoneSerializer.dll`) 与卸载防坏档规范

### 11.1 【极其隐蔽的丢数据陷阱】自定义 C# 字段绝对进不去存档！
- **实测扫描确认（`ZedZoneSerializer.dll` 共 213 个静态读写方法）**：游戏采用的是 **编译期预生成的 Protobuf-net 静态序列化程序集 `ZedZoneSerializer.dll`**！在运行期通过 Harmony 或内存里给 `ItemData`、`TerrainObjectData`、`VehicleData` 或 `CharacterData` 挂载的任何扩展类或自定义变量，**存档时 100% 被完全忽略、读档全丢**！
- **此外还有角色清洗门卫**：`PlayfabAvatarGate.SanitizeCharacterData` (`RVA=0x1296E20`) 会在特定在线/头像校验阶段对 `CharacterData` 携带内容和资金执行清洗。
- **唯一安全持久化的五大官定“合法借位槽”**：
  1. **物品实例扩展状态** ➔ 写入 **`ItemData.itemPropertyPairs`**（官方 `List`，会完整序列化保存！例如 `ZedArsenal` 用 `za_ub_id` / `za_ub_shots` / `za_ub_dur` 在此完美保存下挂配件数据）或整数状态放 `ItemData.properties`（注意严格避开负数下标！）；
  2. **建筑/地形实体扩展状态** ➔ 写入 **`TerrainObjectData.properties`**（`string[]`）、`TerrainObjectData.customName` 或 `TerrainObjectData.terrainObejctGUID`；
  3. **载具自定义类型与状态** ➔ 写入 **`VehicleData.inventoryData.inventoryId`** 前缀或 `VehicleData.paintTextureDataID` / `vehicleId`；
  4. **角色科技与配方解锁** ➔ 写入 **`CharacterData.unlockedCraftItems`** 与官方特性字符串列表；
  5. **复杂自定义大数据（终端编组规则/工业多步生产队列/机器设置）** ➔ 按当前存档文件夹路径/GUID 写入独立的 **外部 `.json` 侧挂配置文件**（支持崩溃前写盘兜底恢复）。

### 11.2 玩家卸载模组平滑降级防坏档铁律
- **规范**：设计任何新物品、新武器、新载具或新建筑时，应确保一旦玩家卸载本模组重新打开存档：
  - 物品遵循官方 `IsMissingModItem` / `ModItemRemapper` 平滑清理规则不卡死读档流程；
  - 自定义载具借用原版合法 `vehicleId` 基底（如小卡车骨架 + 前缀识别），哪怕卸载模组也能安全退化回原版载具而不会炸毁整个存档区块文件！

---

## 第十二章：性能红线与多人联机 (`ZedZone.Net`) 同步暗坑

### 12.1 严禁 `Count == 0` 触发 `FindObjectsOfType` 与帧内全图重扫
- **真相**：IL2CPP 下调一次 `UnityEngine.Object.FindObjectsOfType<TerrainObject>()` 会穿透几千个原生对象分配包装器，卡顿且伤 GC。一旦缓存刷新条件写成 `EnsureCache(force: _list.Count == 0)`，当玩家还没造该建筑或离开基地区块导致数量合法为 `0` 时，冷却锁会被当场绕过，造成每帧连续触发全图扫描直接卡死！此外打开按 `B` 建造面板一帧会调 `360+` 次物品计数查询。
- **正确解法**：必须用独立的 `_cacheValid` 布尔状态 + 时间戳节流（绝不用 `Count == 0` 判刷新）；建造与高频查料使用 `0.35s` 单遍扫描构建的 $O(1)$ 字典快照缓存。

### 12.2 联机客户端单开箱子：`ClientActiveReplica` 假容器陷阱
- **真相**：在多人联机作为客户端打开地图箱子或冰箱时，`LootInventoryPanel.inventoryData` 指向的是网络同步临时副本 **`NetContainerSync.ClientActiveReplica`**，**不是**真实世界里的 `TerrainObject.objectData.inventoryData`！用副本指针去反查坐标或箱子实体必然全部查空。
- **正确解法**：在客户端环境中通过 `NetContainerSync.ClientActiveLocalObject` 与 `m_activeLocalVehicle` 反查真实世界容器节点和坐标 Key。

### 12.3 联机房主批量操作同步风暴崩服陷阱
- **真相**：当客户端一键存入 80 件物品连发 80 个网络包时，若房主每收一个包就全图扫描一次箱子Key、并立即调一次 `NetSharedInventory.HostNotifyChanged` 把整箱几十格全部序列化广播一遍，相当于同一秒做 `80 × 80` 次序列化，房主直接卡崩！
- **正确解法**：房主维护全局 `Dictionary<string, ContainerNode>` 坐标 Key 缓存（未命中最多每 5 秒全图补扫 1 次）；任何批量入库/拆包/自动产线调料操作外层包裹批量同步锁（`BeginHostBatchSync` / `EndHostBatchSync`），操作结束时对每个实际变动的箱子**合并仅广播 1 次 `NetSharedInventory.HostNotifyChanged(cKey)`**。

### 12.4 跨机世界存档迁移/共享四大隐藏暗坑（`BackupManifest`、`SlotIndex5`、`双岛 MapId`、`CharacterSource.LiveArchive`）
- **真相（来自 `ZedCloudWorld` 实机程序集 & 本地存档审计）**：
  1. **`BackupManifest` 与槽位镜像目录校验**：读档时 `MapController.CheckChunkFolderIntegrityCoroutine` 会比对 `MapData/<mapId>/Chunks/` 与 `MapData/<mapId>/Chunks_<gameId>_SlotIndex<slot>/` 及其内部的 `BackupManifest` 世代（`GameData.saveGeneration`）。若跨电脑导入世界时只覆盖 `Chunks/` 而未同步镜像 `Chunks_<gameId>_SlotIndex<slot>/` 并调用静态方法 `ChunkDataManager.WriteBackupManifest(slotBackupDir, saveGeneration, gameId, slotIndex)`，游戏会触发备份世代不一致弹窗甚至错误回档！
  2. **自动保存写入 `SlotIndex5` 导致新旧槽位错位**：手动画栏保存写 `SlotIndex0~4`，而 `InGameController.AutoSave()` 与 `ReturnToMainMenuWithSave()` 固定写入 `GameDataManager.autoSaveSlotIndex = 5`（`<gameId>_SlotIndex5.game`）。打包世界上传前**必须按修改时间扫描 `<gameId>_SlotIndex*.game` 取最新槽位**；下拉覆盖或跨槽位回档（例如从 `SlotIndex5` 回档到旧 `SlotIndex0`）时，必须先清理本机同 `GameId` 的陈旧槽位与 `.game_AutoBackUp`（先另存外部安全备份），再按压缩包内实际 `.game` 文件名中的槽位号写回并重新对齐 `saveGeneration`。
  3. **主岛 + 二岛双地图结构**：除主地图 `GameData.mapData.mapId`（或 `mapConfigData.mapId`）外，已启程或缓存二岛的存档在 `GameData.secondIslandData.island2MapId` 与 `secondIslandData.inactiveMapConfigData.mapId` 还有第二套独立 `MapData/<mapId>/`（仅需打包 `MapConfig.mapconfig` 与 `Chunks/*.chunk`，剔除 `ChunkFogTexture`、`ChunkTexture`、`ChunkWaterTexture`、`ChunkSeawaterTexture`、`RoadCache` 与 `Chunks_*_SlotIndex*` 可把整世界压到 `2~5 MB`）。
  4. **无损换房主架构**：`WorldEntry.Enter(gd, profileId, CharacterSource.LiveArchive, true, false)` 会通过 `CharacterArchive.LoadCharacter(profileId)` 读取每位玩家本地独立 `.mpchar` 角色档（与世界分离），并由 `VisitorStateService` 按 `characterId` 在 `GameData.visitorStates` 中分别记录每人的上次站位、重生床/睡袋锚点、任务与随从 NPC。因此任何队友都能接力开服而不串角色档。

### 12.5 原生多人“仅限房主”硬锁与官方启动参数清单（独立服改造前必查）
- **真相（来自 `global-metadata.dat` 与 `ZedZone.Net` 调用链扫描）**：
  1. 游戏**无官方 SteamCMD 独立服务端包**，所有联机均走 `LiteNetLib` UDP + `NetCoordClient`（官方房间码/中转）或直连 IP，且程序内原生自带命令行解析 `NetworkBootstrap.ApplyCommandLine`：`-nethost`、`-netjoin`、`-netjoincode`、`-netcoord`、`-netsim`。
  2. 源码存在多处写死“必须房主在场”的逻辑，包括：`BOSS 战需要房主在同一层(地表/地下)才会开始`（`NetIsland2Sync.CheckHostFloor`）、`只有房主可以解救`、`只有房主能操作核电站的设备`、`房主不在地表/这一层` 的刷怪与列车障碍判断、`NetSleepVote` 全队投票与 `NetPlayerDeath.AreAllPlayersDead()`（尸潮结算），以及 `GameController.UpdateFocusAutoPause`（切后台自动暂停）。构建无人值守独立服（Mode 2）时必须逐一挂钩放行并隐身剥离“幽灵房主”实体。

---

## 第十三章：常驻循环音效与场景切换防静音暗坑 (`AudioController` / `ModAudioRegistry`)

### 13.1 `Others/3DAudioSource` 预制件曲线、`Z = -1740` 深度偏移与跨场景静音三大陷阱
- **真相**：
  1. `AudioController.instance.CreatePersistentAudioSource()` 实例化的是 **`Resources.Load("Others/3DAudioSource")`** 预制件（自带 `DestroyTimed`、3D 衰减设置与序列化曲线），还会强制套用 `AudioSpatialProfiles.Apply(src, Medium)`（`SetCustomCurve(CustomRolloff)` + `maxDistance = 28m`），不适用于自定义 2D/全图循环音效；
  2. ZED ZONE 角色 `player.transform.position.z` 会随所在 Y 坐标深度排序（例如 `Z = -1740`），而官方 **`CameraControl.UpdateAudioListenerAnchor` (`0x1815F7008`)** 与 `AudioController.PreparePooled3DAudioSource` (`0x181156706`) **固定把 `AudioListener` 放在 `Z = 0.0f`**！若把自定义 `AudioSource` 直接同步到 `player.transform.position`，与听众 Z 轴相距上千米时 FMOD 会直接触发 `isVirtual = True` 彻底静音；
  3. 同时在宿主 `GameObject` 上设置 `hideFlags = HideFlags.HideAndDontSave` 再调用 `DontDestroyOnLoad` 也会在主菜单切进大世界时卡成游离失活节点。
- **正确解法（对齐官方 `ModEditorWindow::PlayAudioPreview` 与 `FishingPoleAudioController`）**：
  1. 严格校验 `MapController.instance != null && player != null && player.gameObject.activeInHierarchy`，仅在真实进入大世界后创建常驻声源；
  2. **禁止**调用 `CreatePersistentAudioSource()` 克隆 `3DAudioSource` 预制件：改用干净的 `new GameObject("...") { hideFlags = HideFlags.None }` 挂载至 `AudioController.instance.transform`（已有 `DontDestroyOnLoad`），直接 `AddComponent<AudioSource>()` 零曲线初始化，按需复制 `AudioController.instance.audioSource.outputAudioMixerGroup`；
  3. 同步坐标时强制 **`new Vector3(playerPos.x, playerPos.y, 0f)`（保持 `Z = 0f`）**，设置 `spatialBlend = 0f`、`spatialize = false`、`loop = true`，且以 `src.gameObject.activeInHierarchy && src.enabled` 做自愈重建。

### 13.2 外部 WAV 优先走原生解码、先设音量再 `Play()`、且避免帧级 `Pause()` 震荡
- **正确解法**：
  1. 加载外部 `.wav` 时**优先调用 `ModAudioRegistry.LoadClipFromFile(fullPath, 1.0f, 1.0f, true, out err)`**（由游戏原生 `ModWavCodec` + `ModAudioRegistry` 缓存钉死 `AudioClip`），失败时再回退手动 RIFF 解析，同时在独立列表持有托管引用防 GC；
  2. 在调 `src.Play()` **之前**先写入非零 `src.volume`、`src.pitch`、`src.panStereo` 与 `spatialBlend = 0f`（防止 FMOD 按 `volume == 0` 将音轨虚拟化吞音）；
  3. 暂停时原版 `InGameController.PauseGame()` 已将 `AudioListener.volume` 设为 `0f`，循环声道只需将 `src.volume` 置 `0f`，避免在过渡帧频繁调用 `src.Pause()` 造成状态机抖动。

### 13.3 `UnityEngine.Mathf.SmoothStep(from, to, t)` 与 GLSL `smoothstep(edge0, edge1, x)` 参数语义反转陷阱
- **真相**：
  1. `UnityEngine.Mathf.SmoothStep(float from, float to, float t)` **不是** GLSL/HLSL 的 `smoothstep(edge0, edge1, x)`！它会先把第 3 个参数 `t` 按 `Mathf.Clamp01(t)` 钳位到 `[0..1]`，再在输出值 `from` 与 `to` 之间做三次平滑插值，返回值范围是 **`[from .. to]`**，而非归一化权重 `[0..1]`；
  2. 若误把世界距离参数 `(minDist, maxDist, dist)`（例如 `(7.0f, 39.9f, 9.3f)`）传给 `Mathf.SmoothStep`，只要 `dist >= 1.0f`，`Clamp01(dist)` 就恒为 `1.0f`，函数永远返回 `39.9f`（即使 `dist == 0` 也返回 `7.0f`）！随后 `atten = 1f - Mathf.SmoothStep(...)` 恒为负数（`-6.0f ~ -38.9f`），被 `Mathf.Clamp01` 钳死成 **`0.00f`**，造成声音在**任何距离下都彻底静音**；
  3. 而类似 `Mathf.Lerp(1.0f, 0.90f, Mathf.SmoothStep(4.0f, 33.6f, dist))` 也会因为第 3 个参数 `>= 1.0f` 被 `Lerp` 钳位成恒定 `0.90f`，丢失远近场渐隐衰减。
- **正确解法**：
  - 编写规范化的区间平滑辅助函数：
    `float t = Mathf.InverseLerp(edge0, edge1, x); return t * t * (3f - 2f * t);`
  - 任何距离衰减、淡入淡出曲线一律通过 `Mathf.InverseLerp(edge0, edge1, dist)` 先映射到 `[0..1]` 再做平滑插值，**禁止**直接将非 `[0..1]` 的距离值传入 `Mathf.SmoothStep`。

---

## 第十四章：枪械换弹流水线与 `ItemData.properties[0..13]` 精确槽位布局 (`BasicRangedWeapon` / `ItemAttr_RangedWeapon`)

### 14.1 `RangedWeapon` `ItemData.properties[0..13]` 精确槽位映射 (`0x18147B300` / `0x181463578..6F6`)
- **真相（来自 `GameAssembly.dll` 实测反汇编 `ItemManager::EnsureRangedWeaponProperties` 与 `ItemAttr_RangedWeapon::ChangeGunPart`）**：
  - `properties` 长度固定初始化为 `14`（`0x0E`），各索引严格分工如下：
    * `properties[1]`：**当前已插入弹匣 `itemId`**（仅 `feedingType == Magazine` 使用；无弹匣时为 `0`），**绝对不是 1 号瞄具槽！**
    * `properties[2]`：`magazineDurability`（已装弹匣剩余耐久）；`properties[3]`：`magazineAmmoCount`（弹匣内当前余弹数）。
    * `properties[4]`：原版对弹匣型枪械未占用（`ZedArsenal` 快慢机在此存入开火模式）。
    * `properties[8]` / `properties[9]`：**`GunPartType.Barrel` (`0`) 枪管/枪口配件 `itemId` 与剩余耐久**。
    * `properties[10]` / `properties[11]`：**`GunPartType.Aimer` (`1`) 瞄具配件 `itemId` 与剩余耐久**。
    * `properties[12]` / `properties[13]`：**`GunPartType.Gunstock` (`2`) 枪托配件 `itemId` 与剩余耐久**。
- **典型踩坑教训**：
  - 切勿误把 `properties[1]` 当作 `Aimer` (`GunPartType == 1`) 下标！此前读取 `properties[1]` 检查瞄具 `nightVisionEffect` 时，因实为弹匣 ID 导致混合热成像+微光夜视瞄具始终无法激活绿色夜视滤镜；改为读取 **`properties[10]`**（配合 `properties[11]` 耐久）后恢复正常。

### 14.2 `BasicRangedWeapon.ReloadAssignMagazine` 未写入 `reloadMagazineData (+0x280)` 陷阱 (`0x1814BDBC0`)
- **真相（来自 `BasicRangedWeapon::Reload` `0x1814BDF20` 与 `ReloadAssignMagazine` `0x1814BDBC0` 对比反汇编）**：
  1. `BasicRangedWeapon.Reload()`（按 `R` 键换弹）会**先**将选中的新弹匣写入 `this.reloadMagazineData (+0x280)`，再调用 `RefreshMagazineReloadTime()`，最后启动 `ReloadMagazine(chosenMag)` 协程；
  2. 但 **`BasicRangedWeapon.ReloadAssignMagazine(ItemData m_magazineData)`**（背包右键指定装填 / 拖拽换弹）直接调用 `RefreshMagazineReloadTime()` 后将形参 `m_magazineData` 直接传给 `ReloadMagazine(m_magazineData)` 协程，**全程不会写入 `this.reloadMagazineData`**！
  3. 同时 `<ReloadMagazine>d__261::MoveNext` 与 `UpdateReloading` 会读取同一字段 **`this.magazineReloadTime (+0x1A0)`** 控制 `WaitForSeconds`、斜枪倾斜动画与头顶进度条，且结束音仅在 `WaitForSeconds` 到时触发。
- **正确解法**：
  - 为 `BasicRangedWeapon.ReloadAssignMagazine` 添加 `[HarmonyPatch]` Prefix 同步写入 `__instance.reloadMagazineData = __0`，并在 `FinishReload`、`CancelReloadAndCharging`、`InterruptReloadOrCharging`、`OnHolster` 与 `OnDisable` 中将 `reloadMagazineData` 清空为 `null`，确保两种换弹路径下 `RefreshMagazineReloadTime` Postfix 都能准确读取新旧弹匣 ID 并同步耗时、动画、进度条与音效。

### 14.3 `BasicItemUI.OnHover` 与 `CharacterWeaponSlotUI.OnHover` 未调 `IsMagazineFit` 导致假绿框陷阱 (`0x1813EFB20` / `0x18089DD60`)
- **真相（来自 `GameAssembly.dll` 反汇编）**：
  1. 当鼠标悬停在背包枪械 (`BasicItemUI.OnHover`) 或角色手中武器栏 (`CharacterWeaponSlotUI.OnHover`) 时，原生代码只要判断 `feedingType == Magazine (0)` 或 `BuiltInMagazine (1)`，就会高亮该口径弹药并直接遍历 **`ItemManager.instance.magazineNormDic[weaponAttr.ammoId]`**，对整组同口径弹匣调用静态重载 **`InventoryPanel.HighLightInventoryItems(int itemID, bool highLightFlag, InventoryPanel excludeInventoryPanel)` (`0x18144FC50`)**；
  2. 原生悬停流程**全程跳过 `ItemAttr_Magazine.IsMagazineFit(weaponAttr)` (`0x18145F120`)**，导致两类普遍假绿框 Bug：
     - **内置弹仓/管式霰弹/左轮枪 (`feedingType == BuiltInMagazine`)** 也会把背包里所有同口径外置弹匣标绿（如莫辛-纳甘亮 SVD 弹匣、贝纳利/雷明顿 870 亮 AA-12 弹鼓、左轮亮手枪弹匣）；
     - **同口径但专用供弹具的枪械**（如 PKM ↔ SVD、M240B ↔ SCAR-H、GM6 ↔ 巴雷特 10 发匣、AR-15/HK416 ↔ 200 发 5.56 弹链箱）互亮不可安装的绿框；
  3. 而 `BasicItemUI.OnHover(false)` 离开时同样依赖 `HighLightInventoryItems(itemID, false, ...)` 熄灭绿框。
- **正确解法**：
  - 给 `BasicItemUI.OnHover` 与 `CharacterWeaponSlotUI.OnHover` 挂 Prefix（记录当前悬停 `ItemAttr_RangedWeapon`）与 Finalizer（必清静态上下文），并在 `InventoryPanel.HighLightInventoryItems(int, bool, InventoryPanel)` Prefix 中：**`!highLightFlag` 无条件放行（防绿框卡死）**，仅当 `highLightFlag == true` 且目标物品 `itemType == ItemType.Magazine` 时调用 `magAttr.IsMagazineFit(weaponAttr)` 进行拦截过滤。

### 14.4 `"Lights"` 按键默认映射 (`KeyCode.L = 108`) 与 `AETerminal` 跨箱扣料桥接规范
- **真相（来自 `global-metadata.dat`、`GameInputManager::.cctor` `0x1813BA4A0`、`HumanCharacterController::LightOnAndOff` `0x180F5A750` 与 `BasicItemUI::ConsumeMaterialFromSources` `0x1813D9410`）**：
  1. 游戏输入配置中 Action `10`（`"Lights"`）默认绑定 **`KeyCode.L` (`108`)**，而 `KeyCode.T` (`116`) 已被原生占用为 Action `25`（`"Ground Spray"`）；此外 `GameInputManager::GetButtonDownInternal` 直接调用 `Input::GetKeyDownInt(KeyCode)` 而不屏蔽 Shift 修饰键，故可安全使用 `[L]` 与 `[Shift+L]` 进行分流。
  2. 原生 `HumanCharacterController.LightOnAndOff` 若检测玩家身上未装备 `lightingToolItemData` 会提前返回，而模组自定义下挂战术枪灯若仅在用户按 `L` 且戴头灯时不区分修饰键，会导致“装了头灯就无法用 `L` 开关枪灯”。应在 `LightOnAndOff` Prefix 中于持枪且装有枪灯时优先响应该按键，仅在按下 `Shift` 时放行给随身头灯/夜视仪；同时通过 `GameInputManager.GetButtonKeycodeName("Lights")` 动态读取改键后的提示文字。
  3. 原生工作台消耗材料的底层函数 `BasicItemUI.ConsumeMaterialFromSources` 默认调用 `CharacterData.GetCarriedTotalItemNumberByID` / `RemoveItemsFromCarried`（绕过了 `BasicCharacterController.HasItem` / `RemoveItemsFromCharacter`）。当模组自定义面板需要联动《避难所智能仓储终端》(`AETerminal`) 与附近箱子/车辆时，不能只扫 `CraftPanel._instance.nearbyInventories`：必须先调用 **`NearbyStorageLocator.CollectUsableInventoriesAroundPlayer(nearbyInvs)`** 主动触发 `AETerminal.InjectTerminalInventoriesAroundPlayer`，再优先经由 **`player.HasItem(id, count)` + `player.RemoveItemsFromCharacter(id, count)`** 走 `AETerminal` 原生出库、锁检查、`PullItemsFromTerminalForCharacter` 穿梭无人机动画与联机同步。
  4. 对于消耗“耐久度”的工具（如 `53 枪械维修工具包`），无法直接走按数量扣减的 `RemoveItemsFromCharacter`：遍历收集到的容器后，必须对外部箱子/终端箱子/车辆（`i >= carriedCount`）严格检查 **`inv.isLocked` 与 `ItemData.GetProperty("AE_ITEM_LOCK") == "1"`** 跳过锁定物资，并在调用 `inv.CostItemDurability(...)` 后手动触发 `SetOccupyDataDirty()`、`RefreshTotalItemWeight()` 与 `NotifyDataChanged(...)`。

### 14.5 单岛模式（灾变 `IsCataclysmMode` / 尸潮 `IsHordeMode`）、信号弹空投箱、尸堆与商人单价陷阱
- **真相（来自 `GameAssembly.dll` 反汇编 & Cecil 审计）**：
  1. **信号弹空投箱 ID 为 `514` (`0x202`)**：`DropingFlare::OnFlareDroped` (`0x181310977`) 生成 `TerrainObjectData(514)`，其在城镇或野外降落时若只按所在 `ChunkType` 判定等级，会被当成 Tier 1 民房降级；必须在 `ApplyContainerAttrContext` 中显式将 `attr.id == 514` 及 `"空投"`/`"补给箱"`/`"Airdrop"`/`"Supply"` 纳入 `TierMilitaryEndgame`。
  2. **普通僵尸/BOSS 尸体的怪物种 ID 在 `objectData.GetProperty(0)`**：`TerrainObject_Corpse::GenerateLootItems` (`0x1805B2EE2`) 通过 `int.TryParse(corpse.objectData.GetProperty(0), out int monsterId)` 判定人形 NPC (`200/201`)，灾变首领表 `CataclysmBossTable.TryGet` 与 `ZedZone.HordeMode.HordeWaveTable` 首领/军装 ID 可用于在野外或城镇里防止首领尸体掉落被地块等级强行降级。
  3. **尸潮尸堆由 `LootInventory` 直调 `EnsureLootGenerated()` 跳过 `GenerateLootItems()`**：`TerrainObject_HordeCorpseHeap::LootInventory` (`0x1805FA8F0`) 直接调用 `EnsureLootGenerated()`（而 `GenerateLootItems` 在 `0x1805F99A2` 仅是 `jmp EnsureLootGenerated` 跳板），因此补丁必须直接挂在 `EnsureLootGenerated`（且 `TerrainObject_HordeCorpseHeap.GetRarityFloor(int)` 是 `static` 静态方法！）。
  4. **商人单价保底钩子对弹药的隐形倍数陷阱**：`NPCInteractController.GetMerchandiseUnitPrice` 返回的是**单发/单件单价**。切忌对 `TierMilitaryEndgame` 的弹药 (`ItemType.Ammo`，如 `.50 BMG 106` / `5.7x28`) 套用高阶装备通用的 `floor = 2100` 保底价，否则一组 `15` 发子弹总价会被放大到 `31,500`；应对 `Ammo`（如 `1.45x`）与 `Magazine`（合理底价）单独分支定价！

---

## 第十五章：Stage 2B 电网容器、IL2CPP 属性与载具判定新补漏

### 15.1 `ProductionManager.ElectricGrid` 内部容器元素类型为 `ProductionData` 而非 `TerrainObject_Production`
- **真相（`Assembly-CSharp.dll` 实测确认）**：原版 `ElectricGrid` 对象的 `.generators`、`.storages`、`.consumers` 与 `.poles` 四个列表中存放的是数据模型 **`ProductionData`**，而非场景实体 `TerrainObject_Production`。
- **正确解法**：做跨电网电力连接判定、储能检查或 `LineRenderer` 拉线坐标读取时，必须直接读取 `ProductionData` 的世界位置或所属节点映射，切勿把 `.generators` 等直接当成 `TerrainObject_Production` 调用场景组件方法（会引发 Roslyn 编译报错或运行时强转空异常）。

### 15.2 IL2CPP `MonoBehaviour` 子类的自定义属性 (`get_*` / `set_*`) 同样必须加 `[HideFromIl2Cpp]`
- **真相（Stage 2B 编译期 `Mono.Cecil` 审计实锤）**：在 C# 中编写挂载至游戏场景的 `MonoBehaviour`（例如 `TitanMechAttachment`）时，仅给普通方法加 `[HideFromIl2Cpp]` 不够！任何返回或接收非 IL2CPP 纯托管 C# 类型（如自定义配置类、事件回调、`Dictionary`/`List`）的 **C# 属性（`Property`）** 都会被编译为名为 `get_Prop` / `set_Prop` 的实例方法，未加 `[HideFromIl2Cpp]` 会导致 `ClassInjector.RegisterTypeInIl2Cpp<T>()` 注册失败！
- **正确解法**：要么直接改为受 `[HideFromIl2Cpp]` 保护的方法 / `internal` 字段，要么严格在属性本体或 getter/setter 上标注 `[HideFromIl2Cpp]`；并在发布前使用 `Mono.Cecil` 对所有 `MonoBehaviour` 子类的 `!IsStatic && !IsConstructor` 方法（包含 `IsSpecialName == true` 的非原生类型属性存取器）检查 `MissingHideFromIl2Cpp == 0`。

### 15.3 `BasicVehicle` 无 `.isDestroyed` 属性，且 `RestoreHiddenVehicleRenderers` 为 `static` 方法
- **真相（`Assembly-CSharp.dll` `BasicVehicle` 成员核验）**：
  1. `BasicVehicle` 上**不存在 `.isDestroyed` 布尔属性**；判断载具或自定义机甲是否仍存活且有效，必须联合检查 **`vehicle == null || vehicle.gameObject == null || !vehicle.gameObject.activeInHierarchy || vehicle.vehicleBodyWorkHP <= 0f`**；
  2. `BasicVehicle.RestoreHiddenVehicleRenderers()` 是 **`static` 静态方法**，不能通过载具实例调用。

### 15.4 `InventoryData.onChangeAction.Invoke` 必须传入 `InventoryData` 参数
- **真相（`Assembly-CSharp.dll` `InventoryData` 委托签名核验）**：当向容器增删弹药箱或零部件后手动触发 UI 刷新的委托回调时，`InventoryData.onChangeAction` 是带参委托 `Action<InventoryData>`，调用时必须写成 **`inv.onChangeAction?.Invoke(inv)`**（漏传 `inv` 参数无法通过编译）。

### 15.5 离屏小相机调用 `Camera.Render()` 撞穿 `PointLightShadow2DFeature` / `VolumetricLighting2DFeature` 全局静态画布导致 60→6 帧暴跌 (`Renderer2D` 全屏光影反复销毁重建陷阱)
- **真相（`Assembly-CSharp.dll` 与 `Unity.RenderPipelines.Universal.Runtime.dll` 反查实锤）**：
  1. 本作默认 URP Renderer 0（`Renderer2D`）绑定了 `PointLightShadow2DFeature`（静态全局 `s_MaskRT`）与 `VolumetricLighting2DFeature`（静态全局 `s_VolRT`），二者各自维护全游戏唯一的静态 `RenderTexture` 并在 `EnsureMaskRT(w, h)` / `EnsureVolRT(w, h)` 中按当前相机目标尺寸重建；
  2. 若模组通过新建默认 `Camera` 并高频调用 `cam.Render()` 渲染 `160×160`~`300×300` 的小型 3D `RenderTexture`（且未脱离默认 `Renderer2D`），每次离屏渲染都会把全局 `s_MaskRT` / `s_VolRT` 销毁并重建为小画布，随后主画面相机渲染时又被迫销毁并重新申请 `1080p / 2K / 4K` 全屏画布！在开启点光源阴影、体积雾或高分辨率下会造成每秒数十次全屏纹理销毁重建，引发 60 帧断崖跌至 6 帧。
- **正确解法（`AETerminal v2.0.2` / `v2.0.4` 验证方案）**：
  - 对使用烘焙图集或无需场景光照的 `Unlit/Texture` 3D 模型（如 3D 无人机、补给舱），**严禁为每个实体每帧调用独立 `Camera.Render()`**；改用单共享 **`CommandBuffer`** + `SetRenderTarget` + `SetViewport` + **`SetViewProjectionMatrices(view, cam.projectionMatrix)`**（务必直接传原始 OpenGL 约定 `cam.projectionMatrix`，**切勿**预先包装 `GL.GetGPUProjectionMatrix(proj, true)` 或调用 `SetInvertCulling`，详见 15.9）直接把网格光栅化进离线 `RenderTexture`，并在调用末尾恢复 `RenderTexture.active`，同时叠加**静态姿势定格跳过 + 主镜头视野外休眠裁剪**以及 `[3D / 2D省电]` 一键切换，彻底绕开 URP 全局光影画布抢占。

### 15.6 Unity 2023.1.18f1 IL2CPP `MarshalledUnityObject` 下 `AudioSource` 被裁剪属性在 `BepInEx be.682` 触发 `Method unstripping failed` 与每帧孤儿对象泄漏掉帧（`50→4 FPS`）
- **真相（`AETerminal.dll` 二跳 `Mono.Cecil` `DelegateField` / `_InjectedDelegateField` 审计与玩家 `be.682` 实测日志实锤）**：
  1. 在 Unity 2023.1.18f1 IL2CPP 中，原生引擎把底层 icall 重构为 `MarshalledUnityObject` `(IntPtr _unity_self, ...)` (`*_Injected`) 签名；被原版裁剪未编入 `GameAssembly.dll`（仅在互操作程序集里回退为 `*_InjectedDelegateField` -> `IL2CPP.ResolveICall`）的引擎成员在 `BepInEx 6.0.0-be.682` 运行时会直接抛出 **`System.NotSupportedException: Method unstripping failed`**；
  2. 实测核验 `UnityEngine.AudioModule.dll` 中 `AudioSource` 的以下 `15` 处成员调用**无真实 `NativeMethodInfoPtr_`**：
     - **`set_spatialize` / `get_spatialize`**、**`set_bypassEffects`**、**`set_bypassListenerEffects`**、**`set_bypassReverbZones`**、**`set_ignoreListenerPause`**、**`set_ignoreListenerVolume`**、**`get_panStereo` / `set_panStereo`**、**`get_loop`**（注：`set_loop` 有原生指针而 `get_loop` 被裁剪！）、**`get_isVirtual`**、**`get_time`**（注：`get_timeSamples` 有原生指针而 `get_time` 被裁剪！）；
  3. 若 `CreateDroneLoopChannel` 先 `new GameObject(...)` 并 `AddComponent<AudioSource>()` 后在设置 `src.spatialize` 处抛异常且未在 `catch` 中立刻 `Destroy(chGo)`，会导致每帧残留孤儿 `GameObject + AudioSource` 并每帧持续抛出未捕获异常，直接将游戏帧率从 `50 FPS` 拖垮至 `4~5 FPS` 并伴随音频延迟。
- **正确解法（`AETerminal v2.0.2` 验证方案）**：
  - **纯原生属性白名单**：声道初始化与驱动仅允许调用 `GameAssembly.dll` 确有 `NativeMethodInfoPtr_` 的成员（`enabled`、`mute`、`playOnAwake` setter、`loop` setter、`clip`、`outputAudioMixerGroup`、`Play`/`Stop`/`Pause`/`UnPause`/`isPlaying`、`spatialBlend`、`rolloffMode`、`minDistance`/`maxDistance`、`dopplerLevel`、`spread`、`reverbZoneMix`、`priority`、`volume`、`pitch`、`timeSamples`），用 2D `spatialBlend=0` + 距离平滑衰减替代被裁剪的 `panStereo`；
  - **零泄漏异常熔断 + 二跳 Cecil 审计**：创建声道全程包裹 `try/catch`，失败瞬间立即 `Destroy(chGo)`、设置 `15s` 冷却并在连续失败 3 次或命中 `NotSupportedException` 时永久熔断静音；全 4 路音量滑条均为 `0%` 时跳过声道创建；每次发布前跑通二跳 `Mono.Cecil` `DelegateField` / `_InjectedDelegateField` 审计确保高危风险清零。

### 15.7 `ZED ZONE v1.0.21` 容器栈 (`GetOpenedInventoryStack`)、储物改名 (`ItemRenaming`) 与格子缩放滚动 (`InventoryGridScrollView`) 签名变更陷阱
- **真相（`1.0.20 -> 1.0.21` 离线生成 Interop + `Mono.Cecil` 全量差分实锤）**：
  1. **`LootInventoryPanel.GetOpenedInventoryStack` 由 2 参改为 3 参**：因新增 `PlayerPanel/InventoryUIState.lootRenameContexts`，原 `GetOpenedInventoryStack(List<InventoryData>, List<string>)` 变为 **`(List<InventoryData>, List<string>, List<ItemRenameContext>)`**。任何方法内哪怕在未进入的分支里引用了旧 2 参重载（例如 `IsWindowShowing`），在 .NET 6 JIT 编译该方法入口时就会整方法抛出 `MissingMethodException`，导致 `UpdateWindowState()` 每帧中断、切换分类无效且关闭终端后 `_windowOpen` 永远卡死为 `true` 截胡后续 `Tab` 键！
     - **解法**：直接遍历零分配的 `lp.inventoryDataLinkedList`（带节点数安全上限），并在 IMGUI `HandleGuiEvents` 按 `Tab` 时直接同步关闭窗口且为失效的 `_windowOpen` 增加自愈复位。
  2. **`ItemRenaming` 与基类 `TerrainObject` 改名重构**：
     - `ItemRenaming.ApplyContainerRename(TerrainObject_Furniture_Inventory, string)` 放宽并改签为 **`ApplyContainerRename(TerrainObject, string)`**（对应 Harmony Postfix 形参 `__0` 必须改为 `TerrainObject`，否则 `Harmony.PatchAll` 会触发 `ArgumentException` 并中断同批补丁注册）；
     - `TerrainObject.BuildRenameContext()` 与 `IsRenameableContainer` 上移至基类 **`TerrainObject`**（不再声明在 `TerrainObject_Furniture_Inventory`），新增 `ItemRenaming.ApplyOwnedStorageRename(...)`、`VehicleData.customName` 与 `ItemRenameContext.owner`（`System.Object`，替换了原 `ownerContainer`）。
  3. **`InventoryPanel` 格子大小设置 (`InventoryPanel.cellSize`) 与 `InventoryGridScrollView`**：
     - `1.0.21` 新增 `[Inventory Size]` 设置后，`itemUIParent` 在超限滚动画布模式下会比可视视口更大，测量屏幕区域应优先取 **`(gsv != null && gsv.scrollingFlag && gsv.Viewport != null) ? gsv.Viewport : lp.itemUIParent`**，并结合 **`LootInventoryPanel.GetMaxVisibleGridSize(0f)` / `InventoryPanel.cellSize`** 动态夹紧终端最大行列与重测量版本号（如 `_fittedLayoutVer = 5`）。

### 15.8 `BepInEx 6.0.0-be.793` (`dobby.dll`) 对首 6 字节含 `jcc short` (`74/75 rel8`) 原生函数的 Trampoline 重定位偏移 `+4` 字节错位闪退陷阱 (`0xC0000005`)
- **真相（`GameAssembly.dll` 反汇编 + `dobby.dll` `DobbyHook` 实机重定位与 Windows 事件日志 `coreclr.dll + 0x1D1FDD` 实锤）**：
  1. 当给 IL2CPP 原生函数挂载仅 6 字节近跳 detour（`FF 25 <rip32>`）时，`BepInEx\core\dobby.dll` 会把原函数前 6 字节内的指令搬运到新分配的 Trampoline 中；若前 6 字节包含 **2 字节短条件跳转 `jcc short`（如 `74 6E` = `je short +0x72`）**，Dobby 会将其改写为 **6 字节近跳 `0F 84 <rel32>` (`je near`)**；
  2. **Dobby 重定位计算缺陷**：改写后的 Trampoline 目标地址未扣除指令长度从 2 字节膨胀到 6 字节的 **`+4` 字节差值**，从而直接跳进原函数目标地址 **向后偏 `+4` 字节的指令内部中间字节**；此类原生非法指令执行与野指针解引用会瞬间引发进程级 **`0xC0000005` Access Violation** 桌面闪退（C# `try/catch` 与 Harmony Finalizer 均无法捕获，且日志会在 `Player.log` / `LogOutput.log` 甚至不留托管异常栈的瞬间中止）；
  3. **`ZedArsenal v1.7.2` 实测案例 — `WeaponModifyPanel::FallbackAnchorFrac` (`0x18098C200`)**：
     - 原函开头：`+0x00: 85 C9` (`test ecx, ecx`)、`+0x02: 74 6E` (`je short +0x72` -> `0x18098C272` `movss xmm0, dword ptr [183B4C1F4h]`)、`+0x04: 83 E9 01` (`sub ecx, 1`)；
     - Dobby Trampoline 生成 `je near` 指回 **`+0x76` (`0x18098C276`)**，解码为 `jp short +1; sbb eax, [rbx]`（破坏指针当场崩溃）；
     - 凡带有 `_Part0` 贴图的常规枪械都会把 `Barrel (0)` 写入 `currentPartRects`，从不以 `ecx == 0` 调用 `FallbackAnchorFrac`；唯独走 `ComposeCrossbowPartSprite` 的 **气动复合弩 (`490`) / 气动机械弩 (`492`)** 与无 `_Part0` 贴图的 **白隼战术霰弹枪 (`489`) / 双管三管霰弹 / 榴弹发射器 / 信号枪** 等特殊武器在进入 `WeaponModifyPanel` 时必定以 `GunPartType.Barrel (0)` 调入该函数并当场闪退！
- **正确解法与防线**：
  1. 对小函数或仅靠外层 Postfix 已可接管的逻辑（如 `WeaponModifyPanel.RefreshMarkerPositions` 已重算全部槽位坐标），**严禁为了小幅兜底去 Hook `FallbackAnchorFrac`、`WeaponModifyPanel.IsSlotModifiable` 这类入口含短跳的迷你原生函数**；
  2. 发布前将 **`LibCpp2IL + Iced + DobbyHook`** 自动化跳板审计纳入构建门禁：对模组 DLL 内每一个 `[HarmonyPatch]` 原生目标调用一次 `DobbyHook` 并用 `Iced` 反汇编检查 Trampoline 内每条跳转/调用指令的 `NearBranchTarget` 是否精准落在原函数有效指令边界集合内（`corrupt == 0`）。

### 15.9 `CommandBuffer.SetViewProjectionMatrices` + `GL.GetGPUProjectionMatrix(..., true)` + `SetInvertCulling(true)` 双重纵向翻转导致离屏 3D 模型上下颠倒陷阱
- **真相（`ScriptableRenderer::SetCameraMatrices` `VA = 0x183685F40` 反汇编 + D3D11 光栅化管线机制实锤）**：
  1. 从 `GameAssembly.dll` 反汇编确认：游戏本体 URP 在调用 `ComputeCommandBuffer::SetViewProjectionMatrices` 时，传入的是**未经 `GL.GetGPUProjectionMatrix` 包装的原始 OpenGL 约定 `CameraData::GetProjectionMatrix` (`m11 > 0`, Z `[-1, 1]`)**，且完全不调用 `SetInvertCulling(true)`；
  2. Unity 原生底层在先 `cmd.SetRenderTarget(rt)` 绑定 `RenderTexture` 后调用 `cmd.SetViewProjectionMatrices(view, proj)` 时，C++ `GfxDevice` **内部会自动以 `renderIntoTexture = true` 执行一次 `GetGPUProjectionMatrix`（将 `m11` 取反一次）并同步翻转正背面光栅化剔除状态 (`FrontCounterClockwise = m_InvertProjectionMatrix ^ m_InvertCulling`)**；
  3. 若模组在 C# 侧事先调用了 **`GL.GetGPUProjectionMatrix(cam.projectionMatrix, true)`**（把 `m11` 取反成负值 `-1/h`），又再配合 **`cmd.SetInvertCulling(true)`** 反转剔除：
     - `GfxDevice` 会在内部对已经取反的 `m11` **再次取反回正值 `+1/h`（负负得正）**，把网格顶朝下渲染进 `RenderTexture` 的底部行，`AEDroneDisplayQuad` 以常规 `[0, 1]` UV 采样贴图时就会导致整个 3D 无人机/物资舱**完全上下颠倒**；
     - 同时 `SetInvertCulling(true)` 恰好抵消了二次翻转后的绕序反转，使倒翻的网格看起来依然实心而不被背面剔除，极易误导排查。
- **正确解法（`AETerminal v2.0.4` 修复，且已由夕月小朋友进游戏实测确认无误 / `Live In-Engine Verified`）**：
  - 使用 `CommandBuffer.SetRenderTarget(rt)` + `CommandBuffer.SetViewProjectionMatrices(view, proj)` 离屏光栅化 3D 网格时，**必须直接传入原始 `cam.projectionMatrix`**，并且**严禁调用 `GL.GetGPUProjectionMatrix(..., true)` 与 `cmd.SetInvertCulling(...)`**，由底层 `GfxDevice` 统一执行单次垂直翻转、Reverse-Z 映射与环绕方向反转。

### 15.10 原版非 `64×32` 枪械贴图 (`48×32` 手枪 / `80×32` 无托步枪) 的 `GenerateGunSprite` 挂点基准与「老存档已装旧配件可拆保护」作用域模式
- **真相（`resources.assets` 原版 Sprite 像素坐标实测 + `WeaponModifyPanel::RefreshSlotMarkers` / `GetInstalledPartData` 反汇编实锤）**：
  1. **原版挂点像素原点并非固定 `64×32` 画布**：在 `ItemManager.GenerateGunSprite` 中，所有配件的 `pixelOffset = (anchorOffset + gp.worldOffset) * basePpu` 均严格以**基础枪身主图（`MainBody` / `Part0`）自身贴图的左下角 `(0, 0)`** 为原点（`PPU=64`）。原版现代手枪（如 `405` 格洛克17、`409` M1911、`412` 鲁格 MK IV、`414` 格洛克18、`422` 格洛克21）贴图尺寸为 **`48×32`（宽 `0.75` 世界单位）**，`420` 塔沃尔 / `404` ARX100 为 **`64×32` / `80×32`**；若未从贴图自身护木下沿逆推 `x_px / 64`，而沿用普通步枪 `x ≈ 0.56` 的经验值，`X400` 枪灯等下挂件在 `48×32` 手枪身上会向枪口前方明显悬空悬浮；
  2. **原版 `WeaponModifyPanel` 读取已装配件的 `ItemData.properties` 槽位索引**：在 `WeaponModifyPanel.RefreshSlotMarkers`（`0x18098F4CE..0x18098F64C`）与 `GetInstalledPartData`（`0x18098CBBE`）中，三大原版槽位已装配件 ID 分别存储在 `properties[8]`（`GunPartType.Barrel`）、`properties[10]`（`GunPartType.Aimer`）、`properties[12]`（`GunPartType.Gunstock`）（对应前一个紧邻奇数索引或对应槽位读取耐久发数），且 **`Refresh` / `RefreshSlotMarkers` / `SelectSlot` 全程调用 `ItemAttr_RangedWeapon.IsSlotModifiable(GunPartType)` 判断槽位是否允许点击拆装**；
  3. **老存档卡件零死锁拆件模式（方案 A，`ZedArsenal v1.7.3`）**：对被模组锁死的槽位，切忌简单永久放开或直接吞掉旧配件；正确做法是仅在活跃 `WeaponModifyPanel`（`OpenPanel` / `gameObject.activeInHierarchy`）与 `BasicItemUI.ShowItemOptions` 作用域内，若检测到 `properties[8/10/12] > 0` 则让 `IsSlotModifiable` 与 `HasModifyEntry` 临时返回 `true` 以便打开面板并选中该槽位，同时在 `IsPartCompatibleWithWeapon` 内部切入 `_bypassLegacySlotUnlock = true` 调用真实判定——由此 `FilterModifyCandidates` 保留唯一的 `list[0] == null`（「无 / 拆下配件」）行而剔除全部新配件；玩家拆下旧件后 `UninstallSlot` 触发 `Refresh()`，该槽即刻无缝恢复锁定（若整枪 0 可改槽则由 `ClosePanelIfNoModifiableSlotsRemain` 自动退回面板）。

### 15.11 `defaultTerrainObjectPrefab` 多态交互自注册与 `Mono.Cecil` 审计 `HarmonyPatch` / `DefaultAssemblyResolver` 漏检陷阱 (`ZedIndustry v1.0.0`)
- **真相（`Assembly-CSharp.dll` 与 `0Harmony.dll` Cecil 实测实锤）**：
  1. **`defaultTerrainObjectPrefab` 自定义设施与自然树的多态交互陷阱**：自定义 `TerrainObject`（借用 `gc.defaultTerrainObjectPrefab`）在建成后未必自动挂载完整的自定义交互项，需参考 `TitanFactoryManager.EnsureFactoryInteractRegistered` 在近距玩家附近兜底调用 `TryAddDismantleInteract()` 并向 `InteractManager` 注册带唯一缓存委托（按 `obj.Pointer` 索引字典，防 `ConvertDelegate` GCHandle 泄漏）的 `InteractObjectData`；此外如“野生橡胶脂松”这类兼具「未挂桶加装」与「已挂桶收胶」双阶段的物体，**严禁共用同一个 `Dictionary<IntPtr, InteractDelegate>`**，必须拆分为独立的 `_treeMountActions` 与 `_treeHarvestActions`，否则切换状态后仍会命中前一个状态的旧闭包！同时 `OnPushToPool` 与 `OnDestroy` 必须清理这些句柄字典。
  2. **`Mono.Cecil` 静态扫补丁时两大静默跳过陷阱**：
     - **`HarmonyLib.HarmonyPatch` 类名不带 `Attribute` 后缀**：`0Harmony.dll` (`HarmonyX`) 中特性真实短名为 **`HarmonyPatch`** 而非 `HarmonyPatchAttribute`；若构建脚本只写 `-eq "HarmonyPatchAttribute"`，会导致所有补丁检查计数为 `0` 而静默放行全部隐患！必须同时匹配 `Name -eq "HarmonyPatch" -or Name -eq "HarmonyPatchAttribute"`；
     - **未配置 `DefaultAssemblyResolver` 导致 `MethodType.Getter` 等枚举参数解码为空**：Cecil 读取带 `HarmonyLib.MethodType`（或跨程序集枚举）的 `[HarmonyPatch(typeof(...), nameof(...), MethodType.Getter)]` 时，若 `ReaderParameters.AssemblyResolver` 未添加 `BepInEx\core`、`BepInEx\interop` 与 `dotnet` 搜索目录，Cecil 无法解析 `MethodType` 定义并直接返回 `ConstructorArguments.Count == 0`，使属性 Getter 补丁彻底绕过目标存在性与 `Nullable<T>` 检查！

### 15.12 `ItemManager.GetGeneratedGunSprite` 绕过 `ModSpriteRegistry` 优先加载内置 `{id}_Part0` + 透明空 `{id}_Part3`（及 `MovingPart` 混排防误切）陷阱 (`ZedArsenal v1.7.4`)
- **真相（`GameAssembly.dll` `0x1814AF900..0x1814B129C` 反汇编 + `resources.assets` 全量 79 枪排查实锤）**：
  1. **`Resources.Load` 先于 `ModSpriteRegistry.TryGet` 执行，导致直接注册 `"MainBody"` 对原版武器完全无效**：在 `ItemManager.GetGeneratedGunSprite` 中，原生流程会先调用 `Resources.Load<Sprite>("{id}_Part0")`、`Resources.Load<Sprite>("{id}_Part1")`、`Resources.Load<Sprite>("{id}_Part3")`，**仅当 `Resources.Load` 返回 `null` 时才回退查询 `ModSpriteRegistry.TryGet`**；
  2. **官方锁托枪的「空 `_Part3` + 底图焊死枪托」历史遗留**：全游戏 79 把原版枪械中，唯有官方原本设 `partModifiable[2] == false` 的 **`421` M249 通用机枪**（`96×32`，托在 `x=11..28`）、**`415` VSS 微声步枪**（`80×32`，木托后框在 `x=4..24`，保留 `x>=25` 握把）与 **`440` 鲁格 .300 马格南栓动步枪**（`96×32`，骨架托在 `x=6..24`，保留 `x>=25` 握把），其 `resources.assets` 均同时存在非空 `{id}_Part0` 与 `96×32`/`80×32` 全透明 `{id}_Part3` 占位贴图且 `gunstockOffset` 未校准！一旦模组打开 `Gunstock` 槽位，`421/415/440` 就会因 `Resources.Load` 命中原图而无视 `ModSpriteRegistry`，直接把新枪托叠压在原版底图画死的枪托上方；
  3. **`offsetList` 中 `MainBody` 与 `MovingPart` 签名撞车陷阱**：`GetGeneratedGunSprite` 按「`Magazine`（`gunPartSlot=-1`）$\rightarrow$ `MainBody`（`gunPartSlot=-1, pixelOffset=(0,0), 80×32/96×32`）$\rightarrow$ `Barrel(0)` / `Aimer(1)` / `Gunstock(2)` $\rightarrow$ `MovingPart`（同样是 `gunPartSlot=-1, pixelOffset=(0,0), 96×32`!）」顺序装配 `offsetList`；
- **正确解法（`ZedArsenal v1.7.4`）**：
  - 在 `UnderbarrelSystem.OnBeforeGenerateGunSprite` 中，当 `TryGetVanillaBakedStockCutX(weaponData.itemId, out cutX)` 命中且 `HasInstalledPartInVanillaSlot(weaponData, GunPartType.Gunstock)` 为 `true` 时，顺次扫描 `offsetList`——**遇到首个 `s.gunPartSlot >= 0` 立即 `break`（绝对止步于零件段前，杜绝误裁后置 `MovingPart`）**，仅将首个未偏移、宽 $\ge 64$、高 $32$ 的 `MainBody`（含烤漆贴图）替换为按 `srcSprite.Pointer` 缓存且永久 `PinUnityObject` 钉住、擦除 `x < cutX` 原厂托像素的裁剪图；当玩家点「无 / 拆下配件」后，自动回退原版含托底图，零新增 Dobby Hook。

### 15.13 Unity 2023 IL2CPP 裁剪 `GUI.BeginScrollView` / `FocusControl` / `set_fontStyle` 致列表整区消失与 `TerrainObject_Ore` 无 `_0` 贴图键陷阱 (`ZedIndustry v1.0.2`)
- **真相（`UnityEngine.IMGUIModule.dll` 二跳 IL 审计 + `resources.assets` & `Assembly-CSharp.dll` 实锤）**：
  1. **IMGUI 滚动容器与粗体字体被裁成空壳（实机症状：标题/标签全在、中间物品栏全黑空白）**：Unity 2023.1.18f1 IL2CPP 裁剪掉了 `UnityEngine.GUI.BeginScrollView`、`GUI.EndScrollView`、`GUI.FocusControl` 与 `GUIStyle.set_fontStyle`（内部走 `DelegateField` / `NotSupportedException: Method unstripping failed`）！一旦在 `OnGUI` 外层写了吞异常的 `catch {}`，打开面板后画到 `EnsureStyles().fontStyle` 或 `GUI.BeginScrollView` 当行就静默抛异常中断绘制，导致整块滚动列表与底部按钮全部不显示！
     - **正确解法**：严禁调用上述裁剪成员！弃用 `GUI.BeginScrollView` 改写原生 `Event.current.type == EventType.ScrollWheel` + 行切片直绘与 `GUI.Box` 滚动条（`native=True`）；用 `GUIUtility.keyboardControl = 0`（原生指针完整保留）替代 `GUI.FocusControl(null)`；去掉 `GUIStyle.fontStyle = FontStyle.Bold`；`OnGUI` 记录节流异常日志，并在构建脚本内建 **全量 `UnityEngine.*` 多跳 `STRIPPED_UNITY_CALLS == 0`** `Mono.Cecil` 门禁（不再只盯几个 `AudioSource` 名字！）。
  2. **原版 5 大矿脉 `spriteName` 无 `_0` 后缀且带预制件固定贴图（实机症状：地图矿脉还是原版图）**：`resources.assets` 内 `TerrainObjectAttr.spriteName` 实际键为 **`Ore_Iron`、`Ore_Cooper`、`Ore_Niter`、`Ore_Sulfur`、`Ore_Salt`**（不含 `_0`），仅挂 `Ore_*_0` 在 `GetDirectionSprites` 会漏配；同时自带预制件的原版矿/树会直接复用预制件 `SpriteRenderer.sprite` 或 `TerrainObject.directionSpriteCache` 静态缓存而不走 `GetDirectionSprites`。
     - **正确解法**：同时注册无 `_0` 与带 `_0` 的双键映射，并叠加 `oreItemIdAry`（`3/4/38/39/40` 与中英文名）兜底判定；清理 `TerrainObject.directionSpriteCache` 中的旧 `Ore_` 缓存项；并在 **`TerrainObject.Init`**、**`TerrainObject_Tree.Init`** 两处 Postfix（传递 `allowInactive: true` 防止 `Init` 阶段尚未置位 `isInUse` 时跳过）及进存档首次扫图时统一强刷 `sr.sprite = chosen` + `SyncReflectedSprite()`（**严禁 Hook `TerrainObject.ApplyDirectionVisual`，见 `### 15.14`**）。

### 15.14 MSVC `/OPT:ICF` 合并空函数 `ret 0` 导致 Harmony 劫持 1900 个无关函数引发开机即闪退 (`GameAssembly.dll+0x316b0`, `0xC0000005`) 与 `RecipeData.GetStationTerrainObjectId` 入口 `ja short` 隐患 (`ZedIndustry v1.0.3`)
- **真相（Windows 崩溃转储 `ZEDZONE.exe.39732.dmp` / `3828.dmp` + `LibCpp2IL + Iced` 反汇编实锤）**：
  1. **ICF 折叠空函数灾难性误劫持**：在 Unity IL2CPP `GameAssembly.dll` 的 MSVC Release 编译优化 (`/OPT:ICF`) 下，大量无实际逻辑的空方法会被折叠到同一个 `ret 0` (`C2 00 00`) 原生地址。`ZedIndustry v1.0.2` 为强刷矿脉贴图新增了 `[HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.ApplyDirectionVisual))]`，经 `LibCpp2IL + Iced` 审计实锤：
     - `TerrainObject.ApplyDirectionVisual`（`VA = 0x1803faea0`，与 `OnStandVisualApplied` / `NormalizeDirection` / `OnDirectionChangedInPlace` / `OnBuildUpdate` / `ProductionManager.Init` 同址）前部字节为 `+0x0: ret 0 (+0x3: int 3...)`，且被 **`1,900` 个无关 IL2CPP 方法共享**（`CallerCount = 14885`）。
     - Dobby 对 `0x1803faea0` 下钩子后，等效劫持了全游戏 `1,900` 个无关函数；当任意其它共享该函数体的方法在随后其他模组初始化（如 `LogOutput.log` 中 `ZedRV` 加载阶段）被调用时，`RCX` 传入并非 `TerrainObject`（两份转储实测分别为 `0x00000000bf895810` 与 `0x00000000bd907200`），进入 `Il2CppInterop.HarmonySupport` 包装器后调 `il2cpp_object_get_class(RCX)` -> `GameAssembly.dll+0x316b0`（`mov rax, [rcx]; ret`）直接解引用非法指针触发 `0xC0000005` Access Violation，并由 CLR 包装为 `coreclr.dll+0x1d1fdd` 秒退桌面。
  2. **隐蔽二次闪退隐患（触发 Pitfall `15.8`）**：同步对 `ZedIndustry` 全部 Harmony 目标做二进制审计发现，`RecipeData.GetStationTerrainObjectId`（`VA = 0x181521c10`）入口指令为 `+0x00: cmp ecx, 0Ch; +0x03: ja short 0x181521C64`——首 6 字节内存在 2 字节短条件跳转 `ja short`。一旦传入自定义枚举 `PLATFORM_ARSENAL_CNC` (`90 > 12`) 或 `-1` 走默认分支，就会命中 Dobby Trampoline `+4` 字节重定位错位，直接跳入紧随其后的跳表裸数据 (`0x181521c68`) 当场 `0xC0000005` 闪退。而隐藏联动台 `M_ARSENAL_CNC (889670)` 本身通过 `IndustryMachineUI` 自绘工坊界面与安全的 `RecipeData.GetCraftPlatformName` (`0x181520f30`) / `IsCraftStationTerrainObject` (`0x181521ca0`) 工作，无需 Hook `GetStationTerrainObjectId`。
- **正确解法与自动化防线 (`ZedIndustry v1.0.3`)**：
  1. 移除 `[HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.ApplyDirectionVisual))]` 与 `[HarmonyPatch(typeof(RecipeData), nameof(RecipeData.GetStationTerrainObjectId))]`，并在 `ApplyWorldSpriteOverride(obj, allowInactive: true)` 中由 `TerrainObject.Init` 与 `TerrainObject_Tree.Init` 传入 `allowInactive: true` 完成世界物体初始贴图强刷。
  2. 将 **Stage-3 `LibCpp2IL + Iced` Binary Harmony Safety Gate** 直接集成进 `build_zed_industry.ps1`，每次构建自动反汇编核验全部 `[HarmonyPatch]` 目标，强制门禁：**`BINARY_ICF_SHARED_TARGETS == 0`**（严禁共享 ICF 函数）、**`BINARY_RET_IN_FIRST_6B == 0`**（严禁首 6 字节含 `ret`/`ret imm16`/`int3`）、**`BINARY_DOBBY_JCC_IN_6B == 0`**（严禁首 6 字节含短跳转，落实 15.8 防线）与 **`BINARY_UNRESOLVED_VAS == 0`**（`v1.0.3` 实测 `BINARY_HARMONY_TARGETS_CHECKED=46`，全 `0` 违规）。

### 15.15 `GameController.DropItem(..., destroyedItem: true)` 致地面掉落不可拾取与实弹打树须同拦 `TerrainObject.ProduceItems` 陷阱 (`ZedIndustry v1.0.4`)
- **真相（`GameController.DropItem` 反汇编 + `ZedIndustry v1.0.3` 实机测试实锤）**：
  1. **新矿掉落看得到却捡不起来（`destroyedItem = true` 致命开关）**：原版 `GameController.DropItem(item, pos, vx, vy, destroyedItem, rotateSpeed, zLevel, standVz)` 当第 5 参数 `destroyedItem = true` 时（例如家具彻底炸碎后的装饰性残片分支），会剥离正常拾取交互或走一次性销毁逻辑，并绕开 `NetZLayers.DropLayerOf(zLayer)` 规范层号；同游所有正常采矿（`TerrainObject_Ore.ProduceOre` 在 `+0x40b..+0x442` 传 `r12b = 0`）与兄弟模组（`AETerminal`/`ZedRV`/`ZedTitanMech`）一律传 **`destroyedItem = false`** + `NetZLayers.DropLayerOf(zLayer)`！
  2. **枪打树还是一下倒并爆成堆木头（漏拦普通树类型与 `TerrainObject.ProduceItems`）**：部分原版树木实例未挂 `TerrainObject_Tree` 组件，仅做 `GetComponent<TerrainObject_Tree>()` 会漏判；且原版树木受击时会边扣血边经 `TerrainObject.ProduceItems` 掉木头，同时实弹携带高 `m_destroyMultiplier` 会直接触发一次毁伤摧毁。
  3. **`CameraControl.soundVolume` vs `GameController.soundVolume`**：`GameController.get_soundVolume` 为实例属性而非静态属性，须读取 `GameController.instance.soundVolume`；`HumanCharacterController` 的驾驶状态属性为 `isDriving`（非 `isInVehicle`）。
- **正确解法（`ZedIndustry v1.0.4`）**：
  - `SpawnLooseItem` 严格传 `destroyedItem = false` 与 `NetZLayers.DropLayerOf(refObj.zLayer)`；
  - `IsNaturalTree` 综合判定 `TerrainObject_Tree`、自定义树 ID、未由玩家建造的非生产类含树贴图/`ToolType.Chop` 原木（`outputItemList.Contains(0)`）树木，并用 **`TerrainObject.ProduceItems`** Prefix + `OnTreeHitPrefix` (`ref m_destroyMultiplier = 0.05f`, `m_damage` 钳制至 `curHp - 0.5f`) + `GenerateDestroyedItems` 三道协同防刷；
  - `v1.0.4` 构建通过 **`BINARY_HARMONY_TARGETS_CHECKED=50`** 全量二进制门禁 `0` 违规、`STRIPPED_UNITY_CALLS=0` 与 `DRAW_TEXTURE_CALLS=0`。

### 15.16 连续前持动力工具（链锯等）切忌硬改近战骨架，应改走 `ItemAttr_RangedWeapon` + `handPoseVersion = 3` 枪械底盘（附 `ammoId = -1` 防木头 ID=0 污染） (`ZedIndustry v1.0.5`)
- **真相（`ZedIndustry v1.0.4` 实机验证 + `ItemAttr_RangedWeapon`/`BasicRangedWeapon`/`HumanCharacterController` Cecil 与二进制审计实锤）**：
  1. **硬改 `ItemType.MeleeWeapon` + `UpdateHand_MeleeWeapon` Postfix 无法根治刀剑骨架冲突**：近战武器底盘在受击/蓄力/移动帧持续驱动手臂与刀身骨骼摆动，强行在 `UpdateHand_MeleeWeapon` 覆写手部坐标与 `localScale` 仍会在引擎内部 IK 与翻转阶段发生错位；而**`ItemAttr_RangedWeapon` (`handPoseVersion = 3`)** 天生具备「双手前伸随鼠标 360° 指向 + 左右朝向自动保持锯身直立不倒悬 + 按住左键连续触发」全套成熟管线。
  2. **`ammoId = 0` 致命暗坑（回扣 Pitfall 3.1）与静默静态属性编译坑**：
     - `ammoId = 0` 致命暗坑（回扣 Pitfall 3.1）与静默静态属性编译坑：全游戏 `itemId = 0` 为原木（Wood），无弹药的特殊远程工具**严禁将 `ammoId`/`shellId`/`defaultMagazineId`/`liquidAmmoItemID` 设为 `0`**，必须统一显式赋 **`-1`**（`magazineSize = 0`、`ammoPlusOne = false`、`feedingType = FeedingType.BuiltIn`、`singleHand = false`、`partModifiable = new bool[4]` 全 `false`）；同时 **`WeaponSlotSize.SmallWeapon` 仅能装入 3 号副武器槽**，双手主战重工具（如重型链锯）必须设 **`WeaponSlotSize.LargeWeapon`** 才能装入 **1 / 2 号主武器栏位**！
     - 同时 `ItemAttr_RangedWeapon.repairHPPercentPerRepair`、`affixValueMax`、`affixValueMin`、`affixPenetrateMax` 均为**类级静态成员**，实例化克隆后不可通过实例 `rw.*` 写入。
  3. **`64×32` (`PPU = 36` vs `PPU = 64`) 横向重型工具精灵比例与 `handPoseVersion = 3` 像素换算公式**：
     - 全枪械常规主图以 `64px/wu` 渲染，`64×32` 画布在 `PPU = 64` 时宽不足 `1 wu`（仅微冲大小）；像链锯这类 `64×32` 重型工具须改用 **`PPU = 36`** 加载与 `ModSpriteRegistry.RegisterPPU(id, 36)`（成图 `1.67 × 0.61 wu`，约放大 `1.78×` 匹配 PKM/火神机枪体量），再按 `grip/support/tip` 除以 `36f` 算得 `spriteOffset` / `gunPointOffset` / `leftHandOffsetRange`。
     - 且 `ModSpriteRegistry` 需**同时注册 `"Main"` 与 `"MainBody"`**（因 `ItemManager.GetGeneratedGunSprite` 先查 `"MainBody"`），并挂 `GetGeneratedGunSprite` Postfix + `BasicRangedWeapon.Init` / `RefreshWeaponSprite` Postfix 隐藏弹匣/枪机活动件 `SpriteRenderer`。
  4. **禁止在 `UpdateHand_RangedWeapon` Postfix 对 `rw.transform.position` 做 `+=` 增量偏移（否则武器一按左键“飞出屏幕”）**：
     - 反汇编 `HumanCharacterController.UpdateHand_RangedWeapon` (`0x180fb4410`) 实锤：原生每帧只重写 `rangedWeapon.transform` 的旋转角与缩放（`set_right` / `set_localEulerAngles` / `set_localScale`），**并不会每帧重置 `rangedWeapon.transform.position` 归位**！如果在 Postfix 写 `rw.transform.position += delta`，每帧正向累加偏移会让武器像火箭一样朝鼠标方向飞走；
     - **正确写法（`ZedIndustry v1.0.6`）**：缓存子渲染器 `weaponSpriteRenderer.transform`（先确认 `srTr != rw.transform`）的初始 `localPosition`，锯切时用基于 `Time.time` 的零均值绝对值赋给 `srTr.localPosition = basePos + osc` 与 `srTr.localRotation`，松手或切换武器时立即归位 `basePos` 与 `Quaternion.identity`，绝对零漂移；配合 `HasRangedFireIntent` Postfix + `OnRangedWeaponAiming()` + `EquipRangedWeapon` 老存档属性补齐（`BINARY_HARMONY_TARGETS_CHECKED=64` 全 `0` 违规、`STRIPPED_UNITY_CALLS=0`）。

### 15.17 `GUIStyle.set_richText` IL2CPP 裁剪、无人遥控自动驾驶内联门禁与快捷栏实体道具绑定陷阱 (`ZedRV v1.1.0`)
- **真相（`Mono.Cecil` 剥离门禁 + `GameAssembly.dll` 反汇编实锤）**：
  1. **`UnityEngine.GUIStyle.set_richText(bool)` 在 Unity 2023.1.18f1 IL2CPP 下已被裁剪**：连同 `15.13` 提及的 `BeginScrollView`/`set_fontStyle`，调用 `GUIStyle.richText = true` 会触发 `STRIPPED_UNITY_CALLS` 违规；需要多色文本时禁止使用 `<color=#...>` 富文本，应拆分为独立着色的多个 `GUI.Label` 分列渲染；
  2. **无人遥控挪车与原版 `VehicleAutopilot` 的双层「驾驶员门禁」与转向正负号**：
     - `VehicleAutopilot.FixedUpdate`（`0x180af2330`）并未仅调用可 Hook 的 `HasLocalDriver()`，而是内联校验 `vehicle.driverCharacterController != null` 与 `HumanCharacterController.get_isDriving()`（`drivingVehicle != null` 的只读计算属性）；同时 `BasicVehicle.FixedUpdate`（`0x180afe4f0`）在 `driverCharacterController == null` 时直接跳转限速 `driverlessSpeedCeiling` 分支并跳过发动机驱动；
     - 反汇编 `CharacterInput.UpdateDrivingInput`（`0x181046470`）证实：`movementInput.y` 写入 `accelerationFloat`（`W = +1`、`S = -1`），`movementInput.x` 直接写入 `steeringFloat`（**`A / 左转 = -1`、`D / 右转 = +1`**，切忌凭直觉把左转写成正数）；
  3. **底部快捷栏（`ShortcutUI` / `ShortcutManager`）自定义可用 `ItemType.Material` 绑定入口**：`ShortcutUI.OnPointerClick`（`0x180a88be0`）仅为 7 字节尾调用（`xor edx,edx; jmp ShortcutUI.OnClick`），因此交互拦截应下在完整的 `ShortcutUI.OnClick()`、`ShortcutUI.SetShortcut(ItemData)`（清重绑务必走静态 `ShortcutPanel._instance?.ClearDuplicateBindings`，严禁懒单例 `.instance`）、`ShortcutManager.SelectShortcut(ShortcutData)` 与 `ShortcutManager.GetIconSprite(ShortcutData)`，并在 `ShortcutUI.OnClick()` 内放行右键 (`MouseButton 1`) 以保留原版解绑体验；`TryClosePanels()` 位于 `CharacterInput.Update` 内且先于 `UpdateCharacterInput()`，故在键盘遥控模式拦截 `UpdateCharacterInput` 后按 `Esc` 仍能正常关闭面板；
  4. **真多方向车顶实体配件隔离**：通过独立的 `_roofSolarColGos` / `_roofRailColGos` 挂载 `BoxCollider2D`，仅在 `_playerOnRoof && HasSolarArray/HasRoofRailings` 时激活（绝不加入车体墙体列表中），可实现「站上车顶时真实挡人、下车进屋时零阻挡」；且 4 方向驻车前先通过车头灯/转向轮实时世界向量定标 `ParkedEulerZ`，100% 免疫原车预制 0° 基准差异。
  5. **自定义世界交互卡独立键帽 & 载具换皮彻底去宿主名（`ZedRV v1.1.1`）**：`InteractUI` 绘制按键提示调 `GameInputManager.GetButtonKeycodeName(interactButtonName)` 且按键触发调 `GameInputManager.GetButtonDown/GetButton`——只需赋予唯一 `interactButtonName` 并 Prefix 这组 `GameInputManager` 方法即可在原版交互卡内原生显示 `[G] 驻车展开小家`；同时打开车辆后备箱 (`LootInventoryPanel`) 与车况 (`VehicleInspectionPanel`) 读的是 `BasicVehicle.GetDisplayName()` 与 `TextManager.instance.GetText(vehicleNameTextId)`，必须一并 Postfix `BasicVehicle.GetDisplayName()` + Prefix `LootInventoryPanel.OpenPanel` + 全局替换 `VehicleInspectionPanel` 宿主名文本，才能彻底消除「小型卡车」等底盘残影。

### 15.18 人类 NPC 定制外观运行时替换、`1614` PPU=48 头盔坑与 `LoadEquipments()` 尾跳存根 (`ZedNemesis v2.3.0`)
- **真相（`resources.assets` 原版贴图 + `LibCpp2IL + Iced` 反汇编 + `HumanCharacterController` 源码级核验实锤）**：
  1. **原版头盔 `1614` (`AttachmentHat_14`) 为 `PPU = 48`，其余多数头饰 (`1615` / `1608` / `1617` / `1618` / `1625`) 为 `PPU = 32`**：按 `64×32` (`PPU = 32`) 标准制作的自定义头盔若套在 `1614` 基底上会因原生 `scaledHatTransform` / 缩放逻辑偏小；同时在归一化 `CharacterSpecialAttachment_Hat.transform.localScale` 时必须保留 `x` 轴正负号以维持左右朝向翻转。
  2. **`HumanCharacterController.GetHumanClothingSheetSprites(int)` 的切片名与可读纹理红线**：原版布料合成 `ClothTextureMerage` 按确切的**无前缀切片名**检索切片（`"Foot"`, `"Hair"`, `"Hair_Back"`, `"Hand1"`, `"Hand2"`, `"Hat"`, `"Hat_Back"`, `"Head"`, `"Head_Back"`, `"Leg1"`, `"Leg2"`, `"Torse"`, `"Torse_Back"`，`64×96`, `PPU=32`, 中心枢轴），且源 `Texture2D` 必须保持 `markNonReadable = false`（可读）以免像素合图或 `ProceduralCloak` 报错；识别特定 `HumanCharacterController` 宿主应优先查静态运行时指针表 + `human.characterData.characterName`（原版生成器保留预制名如 `"Looter(Clone)"` 而把角色识别名写入 `characterData.characterName`）。
  3. **勿 Hook 10 字节尾跳 `LoadEquipments()` 与 8 字节旗标函数 `RefreshTorseEquipments` / `RefreshLegEquipments`**：`HumanCharacterController.LoadEquipments()`（0 参，`VA = 0x180F84A30`）开头为 `xor r8d, r8d; xor edx, edx; jmp near LoadEquipments(bool)`（第 5 字节跨入 6 字节 Dobby detour 边界），且 `RefreshTorseEquipments` / `RefreshLegEquipments` 仅为 `mov byte ptr ..., 1; ret` 标志位设置器。应直接挂载安全入口的 **`LoadEquipments(bool)` (`0x180F84A40`)**、**`RefreshTorseEquipmentsExecute()`**、**`RefreshLegEquipmentsExecute()`** 与 **`RefreshOtherEquipments()`**（刷脚部 `"Foot"` / `"Hat"` 切片必需）。
  4. **严禁在 `LateUpdate` 里强锁配件 `SpriteRenderer.color = Color.white`**：`BasicCharacterController.UpdateColor()` 每帧负责全身上下的昼夜暗度与受击闪红；若在 `LateUpdate` 强行将 `faceMaskSR` / `backPackSR` / `hat` 染回 `Color.white`，夜间及受击时配件会高亮发光违和（仅染色驱动型 `ProceduralCloak` 使用 `SetTint(Color.white)` 抵消随机衣料色）。

### 15.19 Steamworks `ISteamUGC` 同事务“先删后加 (`RemoveItemPreview` + `AddItemPreviewFile`)”导致创意工坊轮播宣传截图退化为空链接僵尸槽 (`url=""`) 陷阱 (`AETerminal`)
- **真相（`ISteamUGC::GetQueryUGCAdditionalPreview` 实查与工坊网页 `rgFullScreenshotURLs = []` 实锤）**：
  1. 在同一轮 `StartItemUpdate -> SubmitItemUpdate` 更新句柄内同时调用 `RemoveItemPreview(idx)` 与 `AddItemPreviewFile(sameFileName)`（尤其在连续多次热修提交、或携带主包内容 `SetItemContent` 一起提交时），Steamworks 后台虽会在 `QueryUGCNumAdditionalPreviews` 里继续返回 `6` 个槽位名，但异步 UGC 对象清理/去重竞赛会把对应的 CDN URL 解绑清空（`GetQueryUGCAdditionalPreview` 返回 `url = ""`）；
  2. 一旦出现空 URL 僵尸槽，Steam 创意工坊详情页前端 `rgFullScreenshotURLs` 会变为空数组 `[]`、`highlight_strip_item` 数量归零，导致所有宣传图从页面“神秘消失”，仅保留右侧封面缩略图。
- **正确解法（`AETerminal/publish_workshop.ps1` `SyncGalleryTwoPhase` 实证方案）**：
  1. **健康即跳过**：每次发布先通过 `SetReturnAdditionalPreviews(true)` + `GetQueryUGCAdditionalPreview` 逐槽检查图床 `url` 是否为有效 `http...` 且文件名与本地 `gallery/` 一致；若完全健康且未传 `-ForceRefreshGallery`，**直接跳过**轮播图提交流程，零风险扰动线上截图；
  2. **两阶段隔离提交 + 提交后强制核验**：确实需要修复或换图时，必须在**两个完全独立的 `StartItemUpdate -> SubmitItemUpdate(..., null)` 事务**内分别执行“Phase A 纯清空（确认 `0` 槽位残留）”与“Phase B 纯全新上传（延迟查回并校验 `Count` 与逐槽非空 HTTP CDN 链接）”，同时开放 `-RepairGalleryOnly` 开关支持零改动日志的原地补传修复。

### 15.20 `NearbyStorageLocator.QuickStack(List, List)` 嵌套调用清空扁平暂存列表、`InventoryData.AutoSorting` 反向溢出语义与 `TryAddItemWithAutoSorting` `(0,0)` 共用坑 (`AETerminal`)
- **真相（`LibCpp2IL + Iced` 反汇编 `GameAssembly.dll` 实锤）**：
  1. **全包存入嵌套抹除暂存锁物**：`NearbyStorageLocator.QuickStack(List<InventoryData> sources, List<InventoryData> boxes)`（`VA=0x180980670`）循环体内会直接调用单包版 `QuickStack(InventoryData source, List<InventoryData> boxes)`（`VA=0x180980780`）。若两者的 `[HarmonyPrefix]` 共用同一个 `[ThreadStatic]` 扁平 `List` 并在入口 `.Clear()`，外层列表传进来的所有锁定物品已被暂时 `RemoveAt` 移出背包，紧接着内层 `QuickStack` 入口立刻把该共享列表清空，导致外层暂存的锁定物品永久丢失；
  2. **`InventoryData.AutoSorting` 返回值含义为 `bool hadOverflow`（`false` = 全部放入成功，`true` = 发生溢出）**：`InventoryPanel.AutoSort`（`VA=0x18147BBF0`）调用 `InventoryData.TryAutoSortingWithoutOverflow`（`VA=0x181474BF0`），而后者拿到 `AutoSorting(...) == true` 时会回滚并弹出“整理将导致物品掉落”确认框（随后 `AutoSortDropItemConfirmed` 重新执行硬整理）；若锁定保留补丁把“成功”写成 `true`、把“回滚”写成 `false`，成功整理反被误判成溢出弹窗；
  3. **`InventoryData.AutoSorting` 同时被拾取入口 `TryAddItemWithAutoSorting`（`VA=0x181473AA0`）调用**：`TryAddItemWithAutoSorting` 会先把新捡到的物品以默认坐标 `(0,0)` 追加进 `inv.itemList`、保存预快照后调用 `AutoSorting(false, true, 0/1, false)`。若锁定物品恰好位于 `(0,0)` 且整理补丁仅凭 `(x,y)` 坐标相等就把同格所有物品当成同组钉死，新捡到的 `(0,0)` 物品会被错误钉死并重叠；若内部满格回滚后对 `TryAddItemWithAutoSorting` 返回 `hadOverflow = false`，外层会误以为新物品已安放而把它残留在 `(0,0)`。
- **正确解法（`AETerminal v2.0.5` 验证方案）**：
  1. `QuickStack` 前置暂存/末置恢复必须使用 `[ThreadStatic] Stack<List<QuickStackHeldItem>>` 嵌套栈帧，Prefix 无论是否提前返回都压栈一帧、Finalizer 成对弹栈恢复并刷新格子占用；
  2. 新增对 `InventoryData.TryAddItemWithAutoSorting(ItemData)` 的 Prefix/Finalizer 栈上下文追踪：拾取期间满格回滚返回 `true`（`hadOverflow = true`）交由 `TryAddItemWithAutoSorting` 还原预快照，手动整理满格回滚则置 `lastSortingOverflowCount = 0` 并返回 `false` 避免误弹丢物框，正常完成统一置 `lastSortingOverflowCount = 0`、返回 `false`；
  3. 仅当满足原版 `InventoryData.CanGroupFood(pinnedHead, it)` 或同 ID `IsToolGroupable`（且非当前 `TryAddItemWithAutoSorting` 待放入物品）时才跟随锁定主物钉死，并在回写前后强制校验逐个锁定物坐标与总物品数守恒。

### 15.21 跨楼层切换销毁异层 `TerrainObject` 实例而保留 `BasicChunk.chunkData`、`zLayer = -1` 地下室与通配符碰撞坑 (`AETerminal`)
- **真相（`LibCpp2IL + Iced` 反汇编 `MapController+<ChangeMapZLevelCoroutine>d__93::MoveNext` `VA=0x1812BC530` 与 `ChunkData.ShouldInstantiateLayer` `VA=0x1805021F0` 实锤）**：
  1. 玩家从地下室（`zLayer = -1`）上到地面（`Z = 0`）后，`ChangeMapZLevelCoroutine` 会销毁并按 `currentZLevel = 0` 重新实例化周围活跃区块的地图物体，此时 `ShouldInstantiateLayer(-1)` 返回 `false`，因此**场景中零个地下室 `TerrainObject` 活跃，但地下室所在区块依然保持 `mc.IsChunkCoordinateActive(cc) == true`**；地下室的储物箱及物品实例完好保存在 `mc.GetChunkByCoordinate(cc).chunkData.terrainObjectList` 中；
  2. 旧版 `CollectBoundTerminalTargetsForBase` 一看到 `allTargetChunksActive == true` 就跳过了 `ChunkData` 扫描（即使循环外也写了 `if (mc.IsChunkCoordinateActive(cc)) continue;`），同时未传 `includeInactive = true` 且用 `zLayer < 0` 充当全楼层通配符（精确撞上地下室 `zLayer = -1`），最终导致“地下室终端能被识别，但打开空投物资栏一片空白”；
  3. 对活跃区块中跨楼层 `ChunkData` 的原地改写若只调用 `SaveChunkDataAsync(cd)`，会绕过 `ChunkData.SaveChunk(true)`（`VA=0x180500C70`）的地下数组同步与保存流程。
- **正确解法（`AETerminal v2.0.5` 验证方案）**：
  1. 同地图实时扫描改为 `FindObjectsOfType<TerrainObject>(true)` 搭配无条件扫描周围覆盖区块的底层 `ChunkData`（活跃区块优先取 `mc.GetChunkByCoordinate(cc)?.chunkData`，未激活区块走 `ChunkDataManager.LoadChunkDataFromCache ?? LoadChunkData`），依靠 `seenInvPtrs`（`inv.Pointer`）天然去重，并把未初始化容器剔除条件放宽为 `!tod.initFlag && (inv.itemList == null || inv.itemList.Count == 0)`；
  2. `FlushTouchedUnloadedChunks` 区分区块活跃状态：活跃区块调用 `cd.SaveChunk(true)`，离线区块调用 `SaveChunkDataAsync / SaveChunkData`；
  3. 严禁再用 `zLayer < 0` 作为全楼层通配符（`-1` 即地下 B1、`0` 为地面、`+1` 为二楼）；必须定义独立哨兵常量 `const int ANY_Z_LAYER = int.MinValue` 并在全部通配符调用点显式替换。


### 15.22 `NetChatSync` 200 字符截断触发 `GetRandomDataByAttr` 重随枪械配件/弹匣、`InventoryData.IsInstanceEquivalent` 漏判耐久度与 `CanMergeStack` 漏判 `properties[]` 坑 (`AETerminal`)
- **真相（`LibCpp2IL + Iced` 反汇编 `GameAssembly.dll v1.0.21` 实锤）**：
  1. **聊天信令 200 字符截断导致序列化降级重随**：`ZedZone.Net.NetChatSync::SendChat`（`VA=0x180BD17A0`）与 `OnHostReceive`（`VA=0x180BD13F0`）均会将传入字符串在长度 `0xC8`（200 字符）处强行 `Substring(0, 200)` 截断。旧版 `SendItemAddPacket` 因判断 `b64.Length <= 130` 才走 `NetSharedInventory.SerializeItem` 全量序列化包、超过即降级发送仅含 `itemId:count:durability` 的 `ADDSIMPLE / H_ADDSIMPLE`；但本作每把远程枪械自带 `properties = float[14]`（叠加词汇条/涂装/贴花/自定义名后序列化 Base64 达 `140~500+` 字符），**100% 枪械存入必定触发降级**！而接收端旧版代码在 `ADDSIMPLE / H_ADDSIMPLE` 中调用 **`ItemManager.GetRandomDataByAttr(attr, false, false)`**（`VA=0x1814B69C0`），直接现场随机生成带全新耐久、随机配件与**满 30 发全新弹匣**的新枪，致使卸下弹匣的 AR-15 存入关闭再打开终端后“刷新耐久、配件与凭空多出 30 发弹匣”；
  2. **`InventoryData.IsInstanceEquivalent` 漏判耐久、`CanMergeStack` 漏判 `properties[]`**：反汇编实证 `InventoryData::IsInstanceEquivalent(ItemData, ItemData)`（`VA=0x18146B580`）只检查子容器、密码、涂装/贴花、`properties[]` 与 `itemPropertyPairs`，**完全不检查 `durability (+0x18)`**；反之 `InventoryData::CanMergeStack(ItemData, ItemData)`（`VA=0x1814664A0`）只检查 `itemId`、`durability` 与 `GetCookStateBucket`，**完全不检查 `properties[]`、涂装、贴花、密码与词条**！直接按原版 `IsInstanceEquivalent || CanMergeStack` 合并会导致不同耐久的同款枪在终端视图里合槽共用代表件（`Rep`），并掩盖单把枪独立改装与联机 `TAKE` 仅按 `itemId` 删首件的错删问题；
  3. **`RebuildWindow` `reusableCopies` 复用陷阱**：对带 `properties[]`、`itemPropertyPairs`、涂装或贴花的物体若仅刷新 `durability` 与 `CustomName` 而直接复用旧影子副本，容易在热更新期残留过期配件/贴花显示状态。
- **正确解法（`AETerminal v2.0.6` 实证方案）**：
  1. 在 `__AENET__:` 通道新增 **`ADDP / H_ADDP` 分片传输与按端缓存重组协议**（`txId:idx:total[:posKey]:slice`，单条压在 `<= 192` 字符安全阈值内，支持最大 512 片约 55KB 完整 `ItemData` ProtoBuf 字节流无损直达并走 `NetSharedInventory.DeserializeItem` 还原）；任何极罕见 fallback 遇到 `ItemType.RangedWeapon / MeleeWeapon` 时**严禁调用 `GetRandomDataByAttr`**，仅允许构造成洁净 `new ItemData` 配合 `ItemManager.EnsureRangedWeaponProperties`；
  2. `CanGroupInTerminal` 对 `ItemType.RangedWeapon` 强制返回 `false`（永远单格独立显示），非堆叠分支在调用 `IsInstanceEquivalent` 前显式强制 `Mathf.Abs(a.durability - b.durability) < 0.01f` 且互斥锁物；`SameKindForMerge` 同步严格比对 `durability`、`properties[]`、锁状态、密码、涂装、贴花、改名与 `CanMergeStack`；`RebuildWindow` 仅对无 `properties[]/itemPropertyPairs/paint/decal` 的普通物品复用 `reusableCopies`；
  3. 增加基于 `itemId + durability + properties[] + 涂装/贴花 + 密码 + 排序后 itemPropertyPairs + 嵌套子项数` 的确定性 32 位实例指纹 `ComputeItemInstanceFingerprint`，为单品 `TAKE / H_TAKE` 与客户端终端内直接改枪/修枪 (`SyncWindowEntryFromOriginal`) 提供精确实例同步与替换。


### 15.23 `LootInventoryPanel.CurrentOpenInventoryData` 为静态属性、`InventoryData.AddItem` 返回 `int` 与 IMGUI 未绑中文字体乱码坑 (`ZedTitanMech Stage 2B-3`)
- **真相（`Assembly-CSharp.dll` `Mono.Cecil` 成员核验 + Roslyn 编译实锤）**：
  1. **`LootInventoryPanel.CurrentOpenInventoryData` 为类级 `static` 属性**：`LootInventoryPanel._instance.CurrentOpenInventoryData` 在 C# 编译期直接报错 `CS0176`，正确访问写法始终是静态限定 `LootInventoryPanel.CurrentOpenInventoryData`；
  2. **`InventoryData.AddItem(ItemData, bool)` 返回 `int` 而非 `bool`**：把物品稳妥放入车辆/箱子容器并需要判断是否完整装入时，应改用 **`inv.TryAddItem(item, out bool partial, true, false) && !partial`**；
  3. **自定义 IMGUI 创建 `GUIStyle` 若不显式赋值含中文的 `Font`，打包版 IL2CPP 必出乱码/方框**：仅从 `new GUIStyle(GUI.skin.label)` 复制会沿用不含汉字字形的默认字体；在 `EnsureStyles()` 中必须读取 `ToolSelectPanel.GetFont()`（并准备 `Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "SimHei", "SimSun" }, 14)` 兜底，且允许首次返回 `null` 后在后续帧重新赋值刷新已创建样式的 `.font`）。


### 15.24 IMGUI 窗口防左键误攻击必须拦截 `CharacterInput.UpdateCharacterInput` ＋ 3D 离屏建筑预览/蓝图/碰撞统一对齐法则 (`ZedTitanMech Stage 2B-4`)
- **真相（实机试玩反馈 + `CharacterInput` 与离屏渲染矩阵核验）**：
  1. **只挡 `GraphicRaycaster.Raycast` 与 `EventSystem.IsPointerOverGameObject` 仍会左键挥拳/开枪**：上述两个钩子只能挡住下层 uGUI 控件，而原版角色近战挥拳、持枪射击与 WASD 移动直接运行在 **`CharacterInput.UpdateCharacterInput()`**（在 `Update()` 阶段甚至先于本帧 `OnGUI()` 执行）。哪怕是停靠在原版面板旁侧的小型 IMGUI 卡片，只要没在 `CharacterInput.UpdateCharacterInput` Prefix 返回 `false`，点击按键就会穿透进世界打空一拳/开一枪；
  2. **3D 离屏建筑图标 ≠ 举起建造预览图，且不能带斜角与固定裁剪盒**：若 `GetFactoryDirectionSprite` 复用 `128×128` 建造菜单图标、同时离屏摄影机采用过小正交视口 (`ortho=2.65`) 并绕 Y 轴倾斜 `12°`，会导致建筑半身被切掉且摆歪；且未建成期若未对 `SpriteRenderer` 强制施加半透明蓝图色调，就会像实体贴图而非施工蓝图；
  3. **多存储模组外部读取必须接入 `NearbyStorageLocator.CollectUsableInventoriesAroundPlayer`**：单纯 `FindObjectsOfType<TerrainObject>()` 只能找到附近地面箱子，无法联动 `AETerminal` 注入的跨箱/地下室无线终端库存，直接扣物也必须跳过 `inv.isLocked` 与 `AE_ITEM_LOCK == "1"` 并在扣减后刷新容器占位与总重 (`SetOccupyDataDirty()` / `RefreshTotalItemWeight()` / `NotifyDataChanged(true, it, false)`)。
- **正确解法（`ZedTitanMech Stage 2B-4` 实证方案）**：
  1. **全量 IMGUI 防误攻标准模板**：在 `[HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.UpdateCharacterInput))]` Prefix 内判定窗口开启、光标位于停靠 IMGUI 矩形内或位于点击/关闭后 `0.26s` 余震锁 (`_blockWorldInputUntil`) 期内时，清零 `__instance.movementInput / keyboardSprintToggleFlag / controllerSprintFlag` 与 `playerCharacter` 的 `movementInput / _movementInput / runningFrameFlag = 0 (int!) / RunInput(false) / currentVelocity` 后直接返回 `false`；同时在 `ShouldBlockCharacterInput()` 与 `OnGUI()` 内刷新点击瞬间的余震锁；
  2. **3D 建筑统一正交几何标准**：菜单图标与世界建造举起预览分离，`FactoryWorldPreviewSprite` 由与运行期相机完全同参的 `0°` 正交脚本按 `1:1`（如 `384×384`, `PPU=60`, `ortho=4.10`, `worldScale=6.40`, `spriteOffset=(0, +1.56)`）离线生成并同步 `colliderSize = (4.75, 2.60)` 与读档旧建筑碰撞体刷新；举起/未建成维持蓝色半透明蓝图，建成后按需单次 `OffscreenCam.Render()` 并同步 `SpriteRenderer` 昼夜光影色调。

### 15.25 `InteractUI.LateUpdateCore` 仅在标题变时重绘选项文本与橡胶树割胶桶防囤积/拆装刷胶规则 (`ZedIndustry v1.0.8`)
- **真相（`GameAssembly.dll` 反汇编 + `LogOutput.log` 实机测试实锤）**：
  1. **原地改写 `InteractData.interactStr` 导致界面数字“冻死”**：反汇编 `InteractUI.LateUpdateCore` (`0x180968fd0`) 证实，原版仅在 **`String.op_Inequality` 检测卡片标题 (`title / sub`) 发生改变时**才会调用 `InteractUI.RefreshRowLabels()` (`0x18096c580`)；当目标树木标题（如“野生橡胶脂松”）不变、仅修改 `d.interactStr` 中的库存数字（`1/6` $\rightarrow$ `0/6`）时，屏幕已展开的交互卡文本**永久停留在旧文字**，且收获函数未调 `RemoveInteract` + 重注册，给玩家造成“采完不扣库存”的错觉；
  2. **四大刷胶漏洞联动**：
     - `MountSapTapper` 初始化 `AccumulatedResin = Math.Max(1, rec.AccumulatedResin)` 会挂桶白送 `1` 份，搭配 `RemoveSapTapper` 无条件全额退还割胶器可无限“装-收-拆”；
     - `UpdateTappedTreeAccumulation` 在满桶 (`6/6`) 后停止推进 `LastUpdateGameDays` 且 `HarvestTappedPine` 清零后未钳制 `LastUpdateGameDays = nowDays`，导致满桶放久后连按 `[F]` 可把溢出游戏天数折算为连续满桶秒刷新；
     - `RemoveSapTapper` 退回割胶器未包在 `if (rec != null && rec.IsTapped)` 内，且 `IndustryPersistence.GetOrCreateTappedTree` 未在存档仅保留 `ZIND_TAPPED=1` 时自动同步 `rec.IsTapped = true`。
- **正确解法（`ZedIndustry v1.0.8`）**：
  1. 在 `MountSapTapper` 内令 `AccumulatedResin = 0`、`LastUpdateGameDays = nowDays`，满桶与清零收获均钳制 `LastUpdateGameDays = nowDays`（彻底杜绝囤积时间连采），并将挂桶/收获/拆回严格以 `rec.IsTapped` 加锁；
  2. 按树指针缓存上次显示的交互标签 `_treeLastInteractLabel`，一旦文本改变（例如 `1/6` 变成 `0/6，约 4.0h 后产出`）或在收获/挂拆瞬间，调用 `InteractManager.RemoveInteract(go)` 后立即 `AddInteractObjectData` 强制重建（文本未变时不重建，零闪烁）；`v1.0.8` 通过 **`BINARY_HARMONY_TARGETS_CHECKED=64`** 全 `0` 违规与 **`STRIPPED_UNITY_CALLS=0`**。

### 15.26 原生随机多建筑基地注入 (`BuildingDataGenerator` + `ChunkDataManager.LoadChunkData` + `MapPanel` 联动规范, `ZedNemesis v3.0.0`)
- **关键实测发现（`Mono.Cecil` + `LibCpp2IL + Iced` 审计 `Assembly-CSharp.dll` / `GameAssembly.dll`）**：
  1. **`TerrainObject.objectData` 属性命名与玩家家底线**：`TerrainObject` 组件上的持久化数据属性名是 **`objectData`**（不是 `terrainObjectData`，其中仍包含官方拼写 `terrainObejctGUID`）；改造任意区块前必须遍历 `cd.terrainObjectList` 与 `cd.buildingDataList` 内外 `TerrainObjectData.isPlayerBuilt`，只要任意为 `true` 必须立刻放弃改建；
  2. **旧存档注入与防重复地板写入**：同时挂钩 `MapController.GenerateChunk(Vector2Int)`、`ChunkDataManager.LoadChunkData(Vector2Int)` 与双参数重载 `LoadChunkData(Vector2Int, out ChunkLoadStatus)`（注意 `ChunkLoadStatus` 为顶层类型，必须传 `new[] { ArgumentType.Normal, ArgumentType.Out }`），外加 `BasicChunk.Init()` **Prefix** 并在改建前先检查 `!cd.buildingGenInProgress` 与 `cd.GetProperty(...)` 重入锁；写入地坪砖时应先查 `cd.GetSurfaceTileByLocalCoordinate(pos)` 原地修改 `tileId`，避免 `surfaceTileDataList` 产生重复坐标垃圾；
  3. **多房间随机生成与卫星图/地图标实时联动**：通过 `BuildingDataGenerator.instance.GenerateBuildingData(attr, blockData, chunkWorldPos, overrides)`（配合 `subdivideFootprint = true`, `monsterCountMultiplier = 0f`, `prebuiltDamageScale = 0f`）可直接借用官方引擎随机切割室内房间与门窗并支持破墙掀屋顶；改造后调用 `MapController.instance.ReplaceChunkTexture(coord, mc.GenerateMapTexture(cd))` 即可更新卫星底图，结合 `MapPanel.CreateSimpleMapMarker(...)` 与 `MapPanel.RequestFocus(worldPos, 0.85f)` 即可在大地图实现高亮图标与一键聚焦。

### 15.27 JPG 高清母版转像素时 `#FF00FF` 绿幕/洋红背景溢色清理规范 (`ZedNemesis v3.0.0`)
- **现象与原因**：`generate_image`（JPG 有损压缩）生成的纯洋红底色 `#FF00FF` 在人物边缘会产生大量肉眼难察但未达到标准粉阈值、如 `(185, 22, 180)` 的洋红杂边（导致传统单距或窄色相剔除残留粉紫毛边）。
- **正确解法 (`build_nemesis_humans_from_hd.py _dekey_magenta`)**：按三步过滤——首先将满足 `(r > g + 16 && b > g + 14) || euclidean_dist(#FF00FF) <= 120` 视作洋红抠除，再沿透明边执行 1px 外层去溢色并钳制残余高紫分量像素，使实发 PNG 洋红残留像素数 `mag_px == 0`。

### 15.28 `CharacterHitContext.LargeTargetPenetrationFloat` 原生 5 级穿甲上限钳制与 `AudioSource` 只写不读属性扩展 (`ZedIndustry v1.0.9`)
- **真相（`LibCpp2IL + Iced` 反汇编 `GameAssembly.dll` & `Mono.Cecil` 审计 `UnityEngine.AudioModule.dll` 实锤）**：
  1. **`OnDirectedHit(..., int armorPenetration)` 为 `0~5` 等级制而非护甲减法点值**：反汇编 `CharacterHitContext.Apply` (`VA=0x1810878d0`) 与 `CharacterHitContext.LargeTargetPenetrationFloat` (`VA=0x181087f30`) 实锤：入口先执行 `Math.Max(0, penetration)`，而 `LargeTargetPenetrationFloat` 在判断 `penetration >= 2` 后固定调用 **`Math.Min(penetration, 5)`** 严格封顶于 `5`（同时 `ZedNemesis` 亦以 `>= 3` / `>= 4` 分级判断破盾与破重甲）。若模组按习惯传入 `25`/`50` 等大数，原版会被静默截断为 `5`，语义易引起混淆；
  2. **`AudioSource` 写保留/读裁剪不对称清单补充（延续 `15.6`）**：在 `UnityEngine.AudioModule.dll` 中除了 `get_loop` 外，`get_reverbZoneMix`、`get_spread`、`get_dopplerLevel`、`get_playOnAwake` 同样 **`native=False`**（无原生指针），但它们对应的 `set_*` 方法均为 **`native=True`**。
- **正确解法 (`ZedIndustry v1.0.9`)**：
  1. 重型近战/链锯/重机枪调用 `BasicCharacterController.OnDirectedHit(..., armorPenetration)` 时统一对齐 `0~5` 级别上限传入 `4` 或 `5`（不传无意义大数值）；
  2. 驱动自定义 `AudioSource` 时对 `loop / playOnAwake / dopplerLevel / spread / reverbZoneMix` 严守**只写不读**，静音与停止仅依赖 `volume` / `mute` / `isPlaying`（均为 `native=True`）及构建期多跳 `STRIPPED_UNITY_CALLS=0` Cecil 门禁兜底。

### 15.29 自定义 3D 载具接入官方 `VehicleSprayPanel` 自由喷漆、投影着色器、双材质透明陷阱与 `Tab` 键防开背包规范 (`ZedRV v1.2.1 ~ v1.2.2`)
- **真相（`resources.assets` 着色器属性、`Assembly-CSharp.dll` / `GameAssembly.dll` 反汇编 + 实机反馈复现）**：
  1. **`Custom/VehicleUnlitPainted`（`Shaders/VehicleUnlitPainted`）基础车身纹理属性名为 `_MainTexture` 而非 `_MainTex`/`_BaseMap`**：同时在着色器内依赖 `_DamageTexture`、`_VehicleDamageFloat`、`_BodyToModelMatrix` 与非零 `_PaintRegionSize`（默认 `0` 会导致除零异常）。若直接用该 Shader 替代普通 `Unlit` 而漏填 `_MainTexture`（尤其是未喷涂 DIY 图案的默认载具），3D 车身会直接变透明/隐身；
  2. **按 `Tab` 键关闭 IMGUI 模组窗口会穿透触发原版角色背包（`CharacterInput.TryOpenPlayerPanel`）**：仅钩 `TryClosePanels` 只能处理 `Esc`，按 `Tab` 会先走原版 `TryOpenPlayerPanel`（`VA=0x181042BA0, shares=1`）强行拉起背包或被 IMGUI 切走焦点；此外 Unity 2023.1.18f1 IL2CPP 已裁剪 **`GUI.FocusControl`**，严禁调用（触发 `STRIPPED_UNITY_CALLS`）；
  3. **`VehiclePaintRenderer.CANVAS_SIZE` 在 IL2CPP Interop 中为静态 `getter` 属性而非编译期 `const`**：模组须用局部变量 `int dim = VehiclePaintRenderer.CANVAS_SIZE;`，不能写 `const`（`CS0133`）；
  4. **Harmony 补丁 `ref`/`out` 参数与 `__state` 可访问性**：`BasicVehicle.CaptureCanonicalSnapshot(ref Color[])` 为唯一重载，切忌在 `[HarmonyPatch]` 特性上写 `MakeByRefType()`（`CS0182`），直接省略参数类型数组（`[HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.CaptureCanonicalSnapshot))]`）即可同时通过编译与 `build_zed_rv.ps1` 门禁；且 Prefix/Finalizer 共用 `__state` 结构体须声明为 `public`；另外 `NetPaintTextureSync.EnsurePublishedForVehicle` 与 `NetVehicleSync.HostBroadcastVehiclePaint` 均为 `static` 方法，不可通过 `.instance?.` 调用。
- **正确解法 (`ZedRV v1.2.2`)**：
  1. **3D 载具采用与原版一致的双材质切换架构 (`Rv3DMeshRig.BaseMat` vs `PaintedMat`)**：未启用 DIY 喷漆时使用经过验证 100% 不透明的 `Universal Render Pipeline/Unlit` / `Unlit/Texture` 基底材质；创建 `PaintedMat` 时填满 `_MainTexture`、`_DamageTexture`、`_PaintRegionSize`（>= `0.5f`）、`_BodyToModelMatrix` 等全套属性，仅当存在有效 `paintLayerTexture` 时切换到 `PaintedMat`（且在 `CaptureCanonicalSnapshot` 前切回 `BaseMat` 拍干净规范底图）；
  2. **`Tab` 闭窗双保险**：在 `DrawOnGUI` 窗口开启态优先截获 `KeyCode.Tab / '\t'`（`GUIUtility.keyboardControl = 0;` + `Event.current.Use()` 关窗），并配合 `[HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.TryOpenPlayerPanel))]` Prefix 在开窗/关闭余震窗期内返回 `false`；
  3. **多房间/凹凸拓展舱碰撞体基准**：重型拓展车厢门厅进入客厅连接处（East/West 朝向 `Wall_SouthPodL` / `Wall_SouthPodR`），侧拓展舱短柱 `y0` 须从走廊南边沿（`107f`）外伸，严禁误从北边（`82f`）起算堵死内通道；
  4. `ZedRV v1.2.2`（`ZedRV.dll` `206,336 bytes`）编译 `0` 警告，`CECIL_SAFETY_GATE_PASSED (0 violations)` 与 `BINARY_HARMONY_TARGETS_CHECKED=97`（`ICF=0`、`RET6=0`、`JCC6=0`、`UNRESOLVED_VAS=0`）全绿通过。

### 15.30 原版特效资产架构实测 (`FX/*` / `Atlas_FX`)、激光切段消散重叠亮斑坑与 PIL `ImageChops.add` 方块溢光坑 (`VfxPreviewStudio`)
- **真相（`globalgamemanagers` `ResourceManager` + `sharedassets0.assets` / `resources.assets` 只读提取实锤）**：
  1. **原版并非纯硬像素特效，而是四层混搭体系**：`ResourceManager` 实测共包含 `149` 个 `fx/` 预制件、`23` 个 `bullets/`、`38` 个 `materials/` 与 `60` 个 `shaders/`；其中血溅/毒溅 (`Blood_Spurting_2` `256×256`, `4×4=16帧`, `PPU=32`)、电弧/锁链条带 (`TentacleLine_Tesla` / `Rope_Chain` `128×16`, `PPU=32`)、火焰/毒液流 (`FlameTexture` `88×32`, `VomitTexture` `128×32`, `PPU=64`) 与充能指示格 (`465_ChargeEffect` `64×32`, `PPU=64`, 实测像素位 `y=12..14`, `x=21..55`) 为**纯像素透明贴图**；而枪焰 (`GunFireFlame` `128×64`)、火苗 (`Tex_Fire` `128×128`)、火球 (`ParticleFirecloud` `256×256`)、浓烟 (`smokeAnim02` `2048×2048` `8×8`) 与光晕 (`Glow` `256×256`) 为**柔边叠混贴图**，外加 `Light2D` 瞬时照明、`GroundDecalRenderer` 地面贴花及安全 `SonarWaveEffect`（`§8.7`）混搭而成；
  2. **激光/折线分段 `+2px` 叠盖在半透明消散时露出拼接亮斑坑**：在预览台或离屏绘图将直线切割光束切为多段且每段多伸出 `+2px` 叠盖时，全亮不透明状态看似无异，一旦 `globalAlpha < 1.0` 进入淡出消散期，重叠像素被画两遍导致 Alpha 叠倍、整条光束浮现一排等距亮斑；同时仅用 `52%` 宽中点桥接横向贴图会在连续平铺时在接缝端产生轻微亮度断层；
  3. **PIL `ImageChops.add` 无视 Alpha 炸出方形发光块坑**：`PIL.ImageChops.add(base, layer)` 仅对两图 `RGB` 直接饱和相加、**完全忽略 `layer` 的 Alpha 通道**；若 `layer` 透明区域曾填入整块光晕基色（仅靠 Alpha 置 0 遮罩），调用 `ImageChops.add` 会瞬间在场景上炸出巨大纯色正方形块；此外 `np.where(dist < 1.0, (1.0 - dist * dist) ** 2.2, 0.0)` 在边角 `dist >= 1.0` 处也会因 NumPy 先行求幂负数而抛出 `RuntimeWarning`。
- **正确解法（`ZEDZONE_VFX_PIPELINE_SPEC.md` + `VfxPreviewStudio` 实证方案）**：
  1. 新特效统一严格走「路线 A 原版积木重组 + 路线 B 高清母版像素精修（已冻结于 `ZEDZONE_VFX_PIPELINE_SPEC.md`）」；
  2. 横向滚动条带改用 **100% 预乘周期交叉融合 (`_wrap_horizontal_blend`)** 并强制过 `4×` 半透明 (`alpha = 0.35`) 平铺检验；直线光束彻底**禁止切段**（HTML/预览用 `clip()` + `tileW` 紧挨无重叠连续平铺 `drawSeamlessBeam`，Unity 用单条 `LineRenderer` `TextureMode.Tile`）；折线电弧/喷流必须先在离屏缓冲满不透明合图（或逐像素取最大 Alpha）后再按目标透明度一次性合成；
  3. Python 离线合成叠加发光一律采用预乘 Alpha 累加（`b_rgb + p_rgb * (p_a / 255.0) * strength`）并用 `np.maximum(0.0, 1.0 - dist * dist)` 避免负数求幂警告。

### 15.31 `TerrainObjectData.isPlayerBuilt (+0x2D)` 在建造蓝图期恒为 `false` 坑 ＋ 跨模组直连 `AETerminal` 仓储软反射规范 (`ZedTitanMech Stage 2B-5`)
- **真相（`LibCpp2IL + Iced` 反汇编 `GameAssembly.dll` ＋ `Mono.Cecil` 核验 `AETerminal.dll` 实锤）**：
  1. **`TerrainObjectData.isPlayerBuilt` 只在完工瞬间才被置 `true`，未建成施工蓝图期恒为 `false`**：反汇编证实 `GameController::BuildTerrainObject` (`VA=0x181194D10`) 构造 `TerrainObjectData` 并清零 `craftFinishFlag (+0x2C) = 0`，此时与 `TerrainObject::PlaceTerrainObject` (`VA=0x1805933C0`) 落蓝图期间 **`isPlayerBuilt (+0x2D)` 仍保持 `false`**；直到全部材料敲打完工执行 **`TerrainObject::OnBuildFinish`**（`VA=0x18058FDA2` & `0x18058FDB6`），原版才把 `[rax+2Ch]` (`craftFinishFlag`) 和 `[rax+2Dh]` (`isPlayerBuilt`) 一同置为 `1`。若自定义玩家建筑判定写成 `!obj.objectData.isPlayerBuilt || craftFinishFlag || IsBuildFinishApplied`，未建成蓝图在放置瞬间就会被误判成“已完工”，立刻变成实体贴图、隐藏蓝色蓝图并用 `[F] 打开` 覆盖掉原版 `[F] 建造` 交互！且 `PlaceTerrainObject` (`VA=0x18059351E`) 在放下蓝图时会主动把 `SpriteRenderer.color` 刷成白色，因此必须额外挂钩 `PlaceTerrainObject`、`PlaceTerrainObjectWithoutCheck` 与 `Init` Postfix 强制拉回半透明蓝图色；
  2. **仅靠 `NearbyStorageLocator.CollectUsableInventoriesAroundPlayer` 存在三大死角**：其一它以玩家（而非设施中心）为原点且覆盖半径严格卡死 `11.5m`，宽大建筑远端常失灵；其二原版大型生产容器/冰箱（`productionData.inventoryData1`）必须使用 `NearbyStorageLocator.TryGetInventoryNoRoll(to, out inv)` 兼 `productionData?.inventoryData1` 才能读出；其三容器内的套娃背包（`it.inventoryData`）不会主动展开；
  3. **零耦合软反射直连 `AETerminal.AETerminalManager` 细节**：`AETerminalManager.Instance` 是 **`FieldInfo`**（非 Property），而 `EnsureConnectedCacheFresh(TerrainObject)` 与 `AppendTerminalInventoriesToList(Il2CppSystem.Collections.Generic.List<InventoryData>)` 为 **`private` 实例方法**——反射解析时必须使用 `BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static/Instance`，绝不可漏 `NonPublic`。
- **正确解法（`ZedTitanMech Stage 2B-5` 实证方案）**：
  1. **玩家自建设施完工判真法则**：对 100% 玩家建造类设施严禁写 `!obj.objectData.isPlayerBuilt || ...`，举起判定同时核查 `obj.isLifted || obj.IsLifted` 与 `playerCharacter.liftingTerrainObject?.Pointer == obj.Pointer`，未举起且 `craftFinishFlag || IsBuildFinishApplied` 才算真正完工；`OnGetFactoryDirectionSprites` 用 `(__1 == null) || !__1.craftFinishFlag`；`InjectFactoryCardInteract` 未完工前仅放宽 `interactRange` 后立即 `return`，绝不修改/覆盖含 `"建造"` / `"Build"` 的交互项；
  2. **四路仓储全覆盖＋深度 `<= 2` 防环递归**：优先随身与停靠机甲货舱 $\rightarrow$ 零耦合软反射依次按玩家位置、设施位置调用 `FindBuiltTerminalCoveringPoint(pos, int.MinValue)` 与兜底 `FindNearestBuiltAeTerminal(16f)` 取出全套 `AETerminal` 连线箱子/14m 载具 $\rightarrow$ `NearbyStorageLocator.CollectUsableInventoriesAroundPlayer` $\rightarrow$ 设施 `12m` `TryGetInventoryNoRoll` + `productionData.inventoryData1`，所有容器按深度 `<= 2` 展开未上锁子包，扣物后软反射触发 `InvalidateItemCountSnapshot()` 刷新终端显示。

### 15.32 `RangedWeapon` 双轨耐久、`RangedWeaponInfoPanel` 定制隐藏与原生冷却覆写陷阱 (`ZedIndustry v1.0.11`, `GameAssembly.dll` 反汇编实证 · 2026-11-22)
- **实证来源**：`ZedIndustry v1.0.11` 排查链锯白块/快慢机残留、背包与武器栏耐久失步、以及枪管热量条更新时通过 `LibCpp2IL + Iced` 对 `BasicItemUI.RefreshItemUI` (`0x181420710`)、`CharacterWeaponSlotUI.RefreshSlotUI` (`0x1808D4F40`)、`RangedWeaponInfoPanel.RefreshWeaponDurability` (`0x180A66F90`)、`RangedWeaponInfoPanel.RefreshGunTemperatureBar` (`0x180A65320`)、`RangedWeaponInfoPanel.Refresh` (`0x180A675E0`) 与 `HumanCharacterController.UpdateStatus` (`0x180FBE0D0`) 的二进制反汇编。
- **三大原版陷阱**：
  1. **枪械耐久度双轨分离（`properties[0]` vs `durability`）**：`RangedWeaponInfoPanel.RefreshWeaponDurability`（读取 `properties[0] / attr.hp + 0.05f`）、`BasicRangedWeapon.get_durabilityFloat`、`BasicItemUI.RefreshItemUI`、`CharacterWeaponSlotUI.RefreshSlotUI` 与 `ShortcutUI_WeaponSlot.RefreshDurability` 对 `ItemType.RangedWeapon` **均优先读取 `itemData.properties[0] / attr.hp`**，仅在数组为空或 `hp <= 0` 时才回退到 `itemData.durability / 100f`（百分比轨，范围 `0~100`）；但 `ItemManager.GetRandomDataByAttr` 默认把 `itemData.durability = 100f`，`EnsureRangedWeaponProperties` 又会分配全 `0f` 的 `float[14]` 数组，若模组生成时未同步初始化 `properties[0] = attr.hp`，或消耗时只扣 `durability`，便会立刻导致右下角武器栏显示满/空异常与背包、装备槽之间失步；
  2. **`RangedWeaponInfoPanel` 定制隐藏枪械部件陷阱**：
     - 当无弹药武器配置 `ammoId = -1` 时，原版 `Refresh` 调用 `ItemManager.GetItemSprite(-1)` 返回 `null`，未赋值有效贴图的 `gunAmmoIconImage` 会直接渲染成一块刺眼白矩形；
     - `GunProperties/GunTemperatureBar`（屏幕右缘竖直热量条，随温度高于 `0.75 / 0.90` 动态闪烁警报色）挂在 `gunPropertyParent` 子层级下，定制隐藏子弹/快慢机时**绝不可粗暴关闭 `gunPropertyParent`**，必须保持 `gunPropertyParent` 及其下 `GunTemperatureBar` 父子激活，单独隐藏 `gunAmmoIconImage`、`gunAmmoText`、`bulletUIGrid`、`autofirePropertyParent`、`autofireImage`、`weaponAmmoPlusOneImage`、`magazineDurabilityBarImage`、`weaponJamImage` 并拦截 `AutoFireButtonClick`；
     - 原版 `RefreshWeaponDurability` 仅用 `Behaviour.enabled` 控制 `weaponJamImage`（`+0x80`）与 `weaponAmmoPlusOneImage`（`+0x88`），因此模组调用过 `gameObject.SetActive(false)` 隐藏它们后，切回普通枪械分支时必须显式对其执行 `SetActive(true)` 恢复，否则普通枪械将永久丢失卡壳与 `+1` 提示；
  3. **`HumanCharacterController.UpdateStatus` 每帧主动扣减 `"GunTemperature"`**：原版角色状态循环每帧会遍历装备栏中的 `RangedWeapon` 并用内置速率递减其 `"GunTemperature"` 属性。如果自定义武器使用自己的升温/过热锁机/冷却速率状态机并复用 `"GunTemperature"` 驱动 UI 热量条，必须保留内存权威温度映射并在 `MonoBehaviour.LateUpdate()` 将权威温度覆盖写回 `ItemData.SetProperty("GunTemperature", ...)` 及刷新 `RangedWeaponInfoPanel._instance.RefreshGunTemperatureBar()`，才能避免同一帧内被原版扣温造成条抽搐或双倍冷却。
- **标准解法 (`ZedIndustry v1.0.11`)**：
  1. 以 `ZIND_SAW_INIT` 属性标记+轻量快速通道，在发放、掉落、装备及 `GetItemSprite(ItemData)` 渲染热路径前统一同步 `properties[0]` (`0..maxHp`) 与 `durability` (`0..100%`)，消耗时双轨同步扣除，同时不复活真正 `0/maxHp` 的报废装备；
  2. 为 `RangedWeaponInfoPanel` 按状态分支精确开关子控件并加设恢复标记，切回普通枪械全量还原；
  3. 发热/冷却期间以内存权威表 + `LateUpdate` 权威覆盖 `"GunTemperature"`，使原版温度条表现稳定丝滑。

### 15.33 IMGUI `set_clipping`/`get_textColor`/`16×16` 拉伸粗边坑、龙门架 `180°` 反向与 `MAT_HAZARD` UV 夹断、高空枪口视差与 `BasicItemUI.DropOn` 拖拽直装 (`ZedTitanMech Stage 2B-6 & 2B-7`)
- **真相（`UnityEngine.IMGUIModule.dll` & `UnityEngine.Physics2DModule.dll` & `GameAssembly.dll` 实锤）**：
  1. **Unity 2023.1.18f1 额外裁剪属性列表与 16×16 无九宫格纹理畸变**：除 `15.13`/`15.14` 已知的 `BeginScrollView`/`set_fontStyle`/`set_richText` 外，Mono.Cecil IL 门禁实锤 **`GUIStyle.set_clipping`、`GUIStyleState.get_textColor`（如写 `hover.textColor = normal.textColor`）、`Font.CreateDynamicFontFromOSFont`、`Rigidbody2D.set_freezeRotation` 及 `CapsuleCollider2D.get_direction`** 均走 `DelegateField` 或被剥离！且未设九宫格的 `16×16` 1px 边贴图拉伸到 432×74px 会形成 `27px` 实心侧边块与 `57px` 顶栏缺口；
  2. **蓝图与离屏相机的 `180°` 反向＋`MAT_HAZARD` 相位越界拉丝**：`MapPointBpToUnity(bx,by,bz) = (-bx, bz, -by)` 搭配 `Quaternion.identity` 让原本面向 `-Y` 前方的全息台与气瓶背转至后方并被后梁遮挡；同时 `MAT_HAZARD` 直接写 `Clamp(0.5 + (x+y+z)*0.24, 0.03, 0.97)` 在底座长横条上三顶点均撞到 `0.03`/`0.97` 钳位边界，斜纹斜率消失变成锯齿波浪；
  3. **俯视高空枪口与鼠标瞄准视差 ＋ 货舱侧栏压左错位**：3D 机甲枪枢轴相对车体地面中心抬高约 2m、右偏移 ~1.3m，仅用车体原点向鼠标旋转会造成近/中距弹道相对加特林枪管斜折；而 `LootInventoryPanel.rectTransform` 在宽屏或自适应窄屏时右留白不足最小固定宽 `326px` 时被强挤至左侧盖住人偶与背包；
  4. **按 `Tab` 关窗串联开随身背包 ＋ `BasicItemUI.OnBeginDrag` 预先移物机制**：仅在 `OnGUI` 处理 `KeyCode.Tab` 会被同帧 `CharacterInput.TryOpenPlayerPanel` 立即再弹出背包；而反汇编 `BasicItemUI.OnBeginDrag` (`VA=0x181416D10`) 证实拖拽开始瞬间已调用 `InventoryData.RemoveItem` 把物移至 `itemdataTemp`，故拒绝放入时需调 `RestoreDraggedItemToSource() + ClearDragOwnerFlag()`，接收放入时则只累加弹药仓并清零 `itemdataTemp`/`draggingGroupMembers` 与刷源容器占用。
- **正确解法（`ZedTitanMech Stage 2B-6 & 2B-7`）**：
  1. **0 裁剪全纯色边框＋手写切片翻页＋字符宽防溢出**：全 UI 改用 2×2 纯色 `MakeSolidTex` + `DrawBorderedBox` 1px 精框、局部变量 Color 四态赋值（禁用 `.normal.textColor` 读取）、`EstimateTextWidth` + `FitSingleLineText` 防溢出、`Rigidbody2D.constraints = FreezeRotation` 及本地缓存 `_lastBroadphaseDir`；全编译期强制执行 **全量 `UnityEngine.*` 多跳 `STRIPPED_UNITY_CALLS == 0`**；
  2. **正对旋转＋周期相位包裹**：3D 设施离屏宿主设 `Quaternion.Euler(0, 180, 0)`，前缘警示条分段布置且 `MAT_HAZARD` UV 以三角平均相位减去 `Floor(pMid / period) * period` 包回图集中心，0 越界拉丝；
  3. **枪枢轴混合瞄准＋右停靠分栏＋`DropOn` 接管**：炮塔朝向以 `Lerp(chestCenter, gunPivot, clamp01((d-1.4)/1.0))` 为原点并以枪管视觉线校直发射方向；侧边弹药区双测 `rectTransform` 与 `gridScrollView.Viewport` 且优先右侧 `216~344px` 贴边下错 `34px` 避开 `改名/筛选`，分【右手武器】/【左手武器】双卡实时显示＋独立一键填装＋支持背包拖拽松手装弹；补全 `TryOpenPlayerPanel`/`anyBlockingPanelOpen`/`CanPressMouse` 防护彻底杜绝 `Tab` 关窗串背包。

### 15.34 公路生成 V2 管线、`Byte[,]` `+0x20` 行主序内存布局、`NatVeg`/`RoadAccident` 编译期 `const` 内联与区块中心局部坐标 (`[-47..+48]`) (`ZedRoadFix v1.0.0`, `GameAssembly.dll` 反汇编实证 · 2026-11-22)
- **实证来源**：开发《废土公路畅行修复》(ZedRoadFix) 期间通过 `Mono.Cecil` 与 `LibCpp2IL + Iced` 对 `MapController.get_RoadTileGrid` (`0x18128E730`)、`GetRoadIDByPosition` (`0x18123A4E0`)、`BuildRoadCenterIndex` (`0x1811DD760`)、`GenerateRoadsFromEdgeListCoroutine` (`0x1812C3930`)、`NvTreeAllowed` (`0x181253740`)、`NvLowAllowed` (`0x1812530F0`)、`RoadIndexToLocalCell` (`0x18126C100`) 与 `GenerateChunk_Road` (`0x181213CD0`) 反汇编实锤。
- **四大公路引擎底坑**：
  1. **`Byte[,]` (`mainRoadTileIDAry`) 原生行主序布局 ＋ `roadCenterTiers` 实为 `Byte[]`**：`RoadTileGrid` 直接返回 `[this+0x748]` 即 `mainRoadTileIDAry`（同一 IL2CPP 二维数组对象）。在 x64 下 `Il2CppArray` 的 `+0x10` 为 `Il2CppArrayBounds*`（每维 16 字节 `{ ulong length, long lower_bound }`），连续字节数据紧跟在 **`arr.Pointer + 0x20`** 处以行主序 (`x * yLength + y`) 排列；核验 `bounds` 匹配后可用 `Marshal.Copy` 在 `< 3ms` 完成全岛路网格安全读写。此外 `MapController.roadCenterTiers` 在 IL2CPP 中实测为 `Il2CppStructArray<System.Byte>`（而非 `RoadTier`），且 `RoadCenterLists` 存的是与数组索引 `0..xLength-1` 完全相同的 `Vector2Int(gx, gy)`；
  2. **新开档与老存档在 `GenerateRoadsFromEdgeListCoroutine` 统一汇合于 `BuildRoadCenterIndex()` 且新档先写原版 `road.bin`**：新档在 `FinishRoadV2Routing` $\rightarrow$ `ApplyRoadReservedMaskV2` 后先调 `ChunkDataManager.SaveRoadCache` 将原版路网写入 `RoadCache\road.bin`，紧接着才连同缓存读档路径一并调用 `ApplyRuntimeHiddenRoadClear()` $\rightarrow$ **`BuildRoadCenterIndex()`**（随后执行 `EnsureLakeChunks` $\rightarrow$ `EnsureRoadsideFacilityMarks` $\rightarrow$ `BuildBaseTexturesCoroutine`）。因此在 `BuildRoadCenterIndex()` Prefix 叠加路网修改及独立 sidecar (`road_zedroadfix.bin`)，既能让 `roadCenterTiers`/`roadRunsByChunk`/`BuildRoadFenceSamples()`/大地图底图自动重算生效，又能做到 **100% 不污染覆写原版 `road.bin`**；
  3. **`NatVegTreeRoadClear` (`7`)、`NatVegLowRoadClear` (`4`) 与 `RoadAccidentGapMin`/`Max` (`40`/`60`) 已被编译期内联成机器码立即数**：`NvTreeAllowed` 与 `NvLowAllowed` 直接把 `MapController.s_nvRoadDist[idx]` 与立即数 `7`/`4` 比较，在运行期只修改静态属性 `NatVegTreeRoadClear` **完全无效**！同理路肩退树必须挂钩 `MapController.NatVegBuildContext` Postfix 原地递减静态距离场 `s_nvRoadDist`（clamp $\ge 0$）；车祸减薄与让道则须在 `EnsureRoadAccidentPlan` Postfix（及 `GenerateRoadV2AccidentPoints`/`PlaceRoadAccidentScene`/`GenerateMainRoadWrecks`）直接过滤 `m_roadAccidentPlanByChunk` 并沿 `plan.normal` 外推废车；
  4. **区块内地表砖与物体局部坐标是以区块中心为原点的有符号整数 (`[-47 .. +48]`)**：反汇编 `RoadIndexToLocalCell` 与 `GenerateChunk_Road` 证实 `M_TileData.coordinateX/Y` 与 `TerrainObjectData.localCoordinateX/Y` 并非 `[0..95]`，而是以区块中心 `(cx * 96, cy * 96)` 为 `(0, 0)` 的 **`[-halfW + 1 .. +halfW]`**；做老存档补铺地表砖或推移车祸物体时，必须直接调用 `mc.RoadIndexToLocalCell(new Vector2Int(gx, gy), cd.coordinate)` 转换，否则负半轴局部坐标会被错误越界丢弃或错位到东北象限。
- **标准解法 (`ZedRoadFix v1.0.0`)**：通过 `RoadGridAccessor` 校验 `+0x10` 边界指针并以 `Marshal.Copy(+0x20)` 批量读写；在 `BuildRoadCenterIndex` Prefix 统一走 `road_zedroadfix.bin` 热补；以 `NatVegBuildContext` Postfix 递减 `s_nvRoadDist` 实现真退树；全程使用 `RoadIndexToLocalCell` 对齐有符号局部坐标。

### 15.35 `MapPanel` / `MinimapPanel` 战争迷雾渲染链、`GetChunkTexture` 回退底图机制与大地图无损全显规范 (`ZedRoadFix`, `GameAssembly.dll` 反汇编实证 · 2026-11-22)
- **实证来源**：开发《废土公路畅行修复》测试用一键全显大地图功能时，通过 `Mono.Cecil` 与 `LibCpp2IL + Iced` 对 `MapController.GetChunkTexture` (`0x181236730`)、`MapPanel.IsChunkExplored` (`0x180a35240`)、`MapPanel.GenerateMap` (`0x180a2cd70`)、`MapPanel.<GenerateMap>g__GenerateArrivedRawImge|92_0` (`0x180a38550`)、`MapPanel.InitMapIcons` (`0x180a30ab0`)、`MapPanel.Init` (`0x180a345f0`)、`MapPanel.OnDestroy` (`0x180a36340`)、`MinimapPanel.IsChunkExploredMinimap` (`0x1809a6180`)、`SecondIslandMapMarkers.AnyExplored` (`0x1817c3a70`) 与 `PDAPanel.ClosePanel` (`0x180a45d90`) 反汇编实锤。
- **核心架构与五大注意事项**：
  1. **`GetChunkTexture` 自带全岛底图回退，全显大地图无需生成任何磁盘 `.chunk`**：反汇编 `MapController.GetChunkTexture(Vector2Int)` 实证先查 `chunkTextureDic (+0x798)`，未命中时自动回退查询 `terrainBaseTextureDic (+0x770)`（由进图期 `BuildBaseTexturesCoroutine` 一次性为全岛 64×40 区块绘制完地表与公路颜色），而 `MapPanel.GenerateMap()` 本身就为全岛所有网格创建了铺满 `GetChunkTexture` 的 `RawImage`；
  2. **大小地图与二岛地标的探索判定全部收敛于两处单点函数**：大地图由 `MapPanel.<GenerateMap>g__GenerateArrivedRawImge|92_0`（注意官方方法名中的拼写 `RawImge`）绘制黑色 `generatedFogMaskTexture` 遮罩，配合 `MapPanel.InitMapIcons()`、`MapPanel.GenerateMap()`（卫星图）及 `SecondIslandMapMarkers.AnyExplored()`（接收 `MapPanel.IsChunkExplored` 委托），均统一经过 **`MapPanel.IsChunkExplored(Vector2Int)`**（`ICF=1, RET6=False, JCC6=False`）；右上角小地图的 `RefreshChunkCells`/`RebindCellTextures` 则统一经过 **`MinimapPanel.IsChunkExploredMinimap(Vector2Int)`**（`ICF=1, RET6=False, JCC6=False`）。测试期拦截这两处返回 `true`，即可在纯内存实现零改存档、秒开零卡顿且随时可关闭还原的无损全图预览；
  3. **面板重建周期与无害即时刷新**：按 `M` 关大地图时 `PDAPanel.ClosePanel()` 会清理销毁 PDA 子界面、`MapPanel.OnDestroy()` 触发，下次按 `M` 重新跑 `MapPanel.Init()` $\rightarrow$ `MapPanel.GenerateMap()`；通过挂钩 `MapPanel.Init`（Postfix）和 `MapPanel.OnDestroy`（Prefix）维护 `_activeMapPanel`，配合 `MapPanel.GenerateMap()` 开头自带的非特效子物体清理逻辑，可在大地图开启状态下安全幂等重绘；小地图则应读取 **`MinimapPanel._instance`** 静态字段并调用 `RebindCellTextures() + RefreshChunkCells()`；
  4. **严禁直接访问 `MapPanel.instance` / `MinimapPanel.instance` / `PDAPanel.instance` 或局内调用 `BuildBaseTexturesCoroutine`**：反汇编 `MinimapPanel.get_instance` (`0x1809ac360`) 实证其无实例时会现拼 `MinimapPanel` 并 `BuildUI()`，且触犯 18 红线 `UI_LAZY_INSTANCE`；而 `BuildBaseTexturesCoroutine.MoveNext()` (`0x181296160`) 在读图走廊期间会频繁访问 `LoadingInfoPanel.get_instance()`，仅适合开局读图阶段自然执行，切勿在局内热重跑；
  5. **公路清晰显色 (`ClearMapRoadColors`) 对未探索底图的生效时机**：`FillBaseTexturePixelsKernel` 仅在进图期 `BuildBaseTexturesCoroutine` 生成 `terrainBaseTextureDic` 时读取 `highwayMapColor` / `roadMapColor` / `dirtRoadMapColor`；若已探索区块本地缓存了旧 `ChunkTexture` 或进图前未启用新配色，需读档进图（或逐块重建贴图）才会将新路色刷入底图。
- **标准解法 (`ZedRoadFix`)**：新增 `RoadMapRevealPatches.cs`（4 个零违规 Harmony Hook），在 `F5` 面板左下角提供「一键全显全图 (按M看全岛)」即时无损切换按钮，并支持 `07_DebugAndTesting` 可选热键绑定。

### 15.36 容器独立面板懒加载空指针（首次打开前须先唤醒 `PlayerPanel`）与 2D 世界粒子动态相对 `sortingOrder` 隔离原则 (`ZedTitanMech Stage 2B-8`)
- **发现场景**：`ZedTitanMech Stage 2B-8` 修复驾驶舱首次点击「货舱·弹药」按钮无效（需先手动按 `Tab` 后才生效），以及 2D 世界战斗/尘烟特效按垂直方向南北遮挡与防止高空烟雾抢低层或地面扬尘抢高层的规范改造。
- **两条核心真相**：
  1. **只取 `LootInventoryPanel.instance` 在未按过 `Tab` 时可能无效或失焦**：若玩家载入存档或上车后尚未按 `Tab` 唤出过随身背包，`PlayerPanel` / 背包容器根 UI 尚未完成首帧激活初始化，仅访问 `LootInventoryPanel.instance` 打开容器窗口会在首次点击时失灵。在真正交互触发主动开窗的按钮路径内（注意区别于后台每帧轮询场景，后者仍禁止触发 `.instance` 懒加载），先调 `PlayerPanel.instance?.OpenPanel()` 完成容器父级栈唤醒，再紧接着调用 `LootInventoryPanel.instance?.OpenPanel(inv, title, null)`，即可确保首次点击即稳妥展开；
  2. **绝对固定 `sortingOrder` 会破坏南北遮挡，共用 `ParticleSystemRenderer` 会互相抢层**：全图所有 2D 世界粒子与刀光/闪电 `LineRenderer` 必须锚定宿主渲染器实时 `sortingOrder` 计算相对层级（地面压痕/扬尘 `baseOrder - 1`，机身同级爆炸/火焰/枪口 `baseOrder + delta`）；同时，地面类粒子（履带/脚步扬尘）与高空悬浮类粒子（尾烟/蒸气/火星）**绝对不可复用同一套共享 `ParticleSystemRenderer`**，因为修改一次 `psr.sortingOrder` 会立刻改变该系统内所有尚在存活的旧粒子渲染层级！此外，C# 方法体内写的带参数局部函数会编译为宿主 `MonoBehaviour` 的私有无 `[HideFromIl2Cpp]` 方法（如 `<Method>g__Helper|...`）触发 Cecil 安全门禁报错，涉及 `Il2Cpp` 对象或托管泛型的辅助扫描函数一律须显式拆成带 `[HideFromIl2Cpp]` 的类私有方法。
- **标准解法 (`ZedTitanMech Stage 2B-8`)**：主动打开载具/模组容器前先调 `PlayerPanel.instance?.OpenPanel()` 再开 `LootInventoryPanel.instance`；在 [`TitanMechVfx.cs`](../mods/ZedTitanMech/src/TitanMechVfx.cs) 独立设立 `_psGroundDust` / `_psrGroundDust` 地面专用粒子发射器并全部按 `baseOrder ± delta` 分层，同时禁用在 `MonoBehaviour` 内部书写含宿主/托管类型的局部函数。

### 15.37 IMGUI 拦截 `EventSystem.RaycastAll` 导致 `MouseController.IsMouseOverUI()` 返 `false` 丢失鼠标箭头 ＋ `AutopilotRoutePlanner` 寻路代价细节 (`ZedRoadFix`, `GameAssembly.dll` 反汇编实证 · 2026-11-22)
- **实证来源**：排查 `ZedRoadFix` 按 `F5` 面板不显示鼠标光标与原版导航抄近路机制时，通过 `LibCpp2IL + Iced` 对 `MouseController.LateUpdate` (`0x1812cf930`)、`MouseController.IsMouseOverUI` (`0x1812cf4d0`)、`MouseController.SetCursorCached` (`0x1812d1010`)、`CharacterInput.UpdatePASInput` (`0x181047090`)、`AutopilotRoutePlanner.ComputeCell` (`0x180ae7190`)、`AutopilotRoutePlanner.CoverageCost` (`0x180ae78f0`) 与 `AutopilotRoutePlanner.WalkCost` (`0x180aea730`) 反汇编实锤。
- **核心真相**：
  1. **只拦 `EventSystem.RaycastAll` 而漏补 `MouseController.IsMouseOverUI` / `anyBlockingPanelOpen` 会隐藏或僵住游戏指针**：`MouseController.IsMouseOverUI()` 内部清空 `s_raycastResults` 后调 `EventSystem.RaycastAll(...)` 判定列表是否非空；而 `MouseController.LateUpdate()` 根据 `isOnUI = IsMouseOverUI()` 和 `!CharacterInput.instance.characterInputFlag`（由 `anyBlockingPanelOpen` 控制）才切换至标准 UI 箭头指针！若只拦空 `RaycastAll` 却没把 `IsMouseOverUI()` Postfix 置 `true` 且补齐 `anyBlockingPanelOpen`/`CanPressMouse`/`CanControlMouseActions` + `LateUpdate` 显式维护 `Cursor.visible = true; Cursor.lockState = CursorLockMode.None;` + 开关瞬间 `MouseController.InvalidateCursorCache()`，打开 IMGUI 面板时便会不显示标准鼠标箭头（或受 `HudVisibility.mainCanvasHidden`/缓存帧限制而隐身）；同时注意 `UnityEngine.Cursor.SetCursor` 存在一个 `native=False` 被裁重载，切忌裸调，直接调用 `MouseController.InvalidateCursorCache()` 即可安全驱动原版切换到清晰 UI 箭头；
  2. **`AutopilotRoutePlanner` 抄近路的两大根因**：
     - 驾车默认单位代价：`CostHighway=1.0`、`CostSecondary=1.15`、`CostStreet=1.3`、`CostDirt=1.5`、`CostField=4.0`（均按 4×4 格计算，`CoverageCost` 在路径覆盖率 $< 0.75$ 即不足 12/16 格时对公路额外线性加罚最高 `2.4×`，同时 `HeuristicWeight=1.1`、`LineAcceptable` 允许总价 `<= 1.02×` 且每格代价 `<= 4` 时拉直）；
     - 徒步/M大地图预览 (`Walk`) 使用 `WalkCost(c) = 1f + (c - 1f) * 0.1f`，直接把荒野林地代价从 `4.0` 压缩到 `1.30`，公路几乎毫无价格优势。
- **标准解法 (`ZedRoadFix`)**：在 [`RoadFixPanel.cs`](../mods/ZedRoadFix/src/RoadFixPanel.cs) 补齐 `IsMouseOverUI` / `anyBlockingPanelOpen` / `CanPressMouse` / `CanControlMouseActions` 四重 Harmony Hook 与 `LateUpdate` 光标保活 + `MouseController.InvalidateCursorCache()`；在 [`RoadLegacyAndNemesisBridge.cs`](../mods/ZedRoadFix/src/RoadLegacyAndNemesisBridge.cs) 写完修复网格后调 `AutopilotRoutePlanner.InvalidateBaseGrid()` 刷新导航底图缓存。

### 15.38 `VehicleData.isPlayersVehicle` 提前置 `true` 致退游丢车、`CustomAxis (0,1,0)` 绑定单人 Y 抬高遮挡机甲与大尺寸 3D 载具超 `10m` 串镜裁边陷阱 (`ZedRV v1.2.4`, `GameAssembly.dll` 反汇编实证 · 2026-11-22)
- **实证来源**：`ZedRV v1.2.4` 排查“退游重进房车消失”“角色在房车上半边时机甲被反盖”与“两辆 1:1 房车一展一收时未展开 3D 车被切边照方框”期间，对 `BasicVehicle.SetPlayersVehicle` (`0x180b0b450`)、`BasicVehicle.SetVehicleChunk` (`0x180b0c130`)、`BasicVehicle.ReleasePlayersVehicleToChunk` (`0x180b09ae0`)、`BasicVehicle.OnBeginVehicleCameraRendering` (`0x180b03e30`)、`BasicVehicle.OnEndVehicleCameraRendering` (`0x180b046b0`)、`CameraControl.Awake` (`0x18161d940`) 及 `.game` 主存档与 `.json` sidecar 实测验证。
- **三大核心陷阱**：
  1. **`vd.isPlayersVehicle = !wreckedDefault` (`true`) 提前置位导致退出重进整车蒸发**：生成载具时若在调用 `BasicVehicle.SetPlayersVehicle(true)` 之前就先把 `VehicleData.isPlayersVehicle` 设为 `true`，`SetPlayersVehicle(true)` 见该布尔已为 `true` 会直接早退不写入 `GameData.playersVehicles`，同时随后调用的 `SetVehicleChunk()` 见 `isPlayersVehicle == true` 又会把 `vd` 从所属 `ChunkData.vehicleDataList` 移除——造成既不在主存档 `.game` 玩家载具名单、也不在 `.chunk` 区块名单的“两头落空”，退出重进立即消失（仅有模组 sidecar JSON 残留）。此外超出 `BasicVehicle.maxPlayersVehicleCount` 的多车场景或展开后位置变化也需在 `InGameController.SaveCurrentGameData` 前主动兜底核验；
  2. **绑定玩家单人 Y 硬抬 `sortingOrder` 破坏 `CameraControl.Awake` 全局 `CustomAxis (0,1,0)` 排序**：在 2.5D 可步入小屋/展开载具中，根据玩家一人相对于南墙的 Y 坐标将 `_frontWallSr`/`_doorSr` 抬到 `pOrder + 30`、把 `_roofSr` 写死 `25000`，会导致当玩家走到车厢上半边时，整面南墙与屋顶强行压住位于房车南侧门外的 `TitanMech`（`sortingOrder = 0`）与其他角色/3D 车；
  3. **放大后的 3D 载具（`>10m`）突破原版 `10m` 防串镜隔离半径且强点光外溢照亮透明 Quad 框**：`1:1` 重型房车全长 `13.58m`，在斜停或双车紧邻时原 `ortho 9.40` / `22m` 视口易碰边界裁边，原版 `OnBeginVehicleCameraRendering` 的 `10m` 平方距离（`183B4BCD0h = 100f`）无法屏蔽旁边展开车残留的 Layer 19 3D 网格，叠加展开车过大的室内 `Light2D` 半径会直接照亮旁边 `ZedZone/VehicleQuadPremultiplied` 的直角透明底板轮廓。
- **正确解法 (`ZedRV v1.2.4`)**：
  1. `SpawnRv` 严格参照 `TitanMechManager` 先设 **`vd.isPlayersVehicle = false;`**, 加入 `chunkData.vehicleDataList` 并置 `chunkData.pendingSaveFlag = true;`，`AddVehicle` 完成后再调 `SetPlayersVehicle(true)` + `SetVehicleChunk()`；并在 `InGameController.SaveCurrentGameData` Prefix 巡检全部存活房车（同步当前/展开坐标，未超上限补入 `playersVehicles`，超上限或未认领强制写回最新坐标所属 `ChunkData.vehicleDataList` 并置 `pendingSaveFlag = true`）；
  2. 展开小屋彻底改用 **`SortingGroup` 真实南脚线锚点父节点**（父节点 `localPosition.y = footLineY`、`localScale = Vector3.one`，子 `SpriteRenderer` 设为 `localPosition.y = -footLineY`、`localScale = _spriteScale`）且地面态统一保持 `Character` 层 `sortingOrder = 0`，仅玩家沿尾梯上车顶时临时禁用 `_roofGroup` 让其夹层排序；
  3. 扩大 `1:1` 3D 房车离屏视口与远距（轻型 `8.80 / 28m`、重型 `12.40 / 28m`），展开态全面禁用 3D 网格、关闭离线相机及残留大灯，挂载 `BasicVehicle.OnBegin/EndVehicleCameraRendering`（Dobby 首 6 字节已审计安全）执行 `28m` 超距邻车 3D 网格临时隔离，并适度收敛展开暖光半径；同时展开后扫描占地范围将玩家及附近生物按无碰撞外缘/门外 + `PlayerUnstuck.Relocate` 安全推离。

### 15.39 基地选址四象限有符号坐标、`BuildRoadCenterIndex` 跨模组接路优先级握手与 `BasicBullet` 掩体贴近穿射双阶段拦截规范 (`ZedNemesis v3.1.0`, `GameAssembly.dll` 反汇编实证 · 2026-11-22)
- **实证来源**：`ZedNemesis v3.1.0` 开发大门自动接全岛公路与可破坏战术沙袋/连爆油桶期间，对 `MapController.BuildRoadCenterIndex`（RVA `0x11DD760`）、`RoadEdge`、`BasicBullet.UpdateHitCheck`（RVA `0x13B41D0`）、`BasicBullet.OnHit`（RVA `0x13B31A0`）、`BasicExplosion.ExplodeEffect`（RVA `0x14F5D20`）、`ItemData.itemId` 与 `BaseChainloader<T>.Plugins` 的 `LibCpp2IL + Iced` 审计与跨模组源码联调实证。
- **三大核心机制与防踩坑要点**：
  1. **全图选址必须扫真有符号区块范围（禁止 `< 3` 硬过滤），且 `RoadEdge` 为值类型 `struct`**：游戏大地图以 `(0, 0)` 为中心对称展开（一岛 `[-32..31]×[-20..19]`、二岛 `[-16..15]×[-10..9]`），若区块避让过滤误写 `chunkX < 3 || chunkY < 3` 会直接切掉整个西/南半图；此外遍历 `roadEdgeList` 时注意 `RoadEdge` 是包含 `chunkAId`, `chunkBId`, `tier` 的值类型 `struct`，不可按引用判空。
  2. **`BuildRoadCenterIndex` 跨模组接路优先级握手**：为让模组基地规划（`world_plans\<safeMapId>_i1/i2.json`，含 `OriginX`, `OriginY`, `Kind`, `GateSide`, `AbortedByPlayerBase`）先于公路大修模组生效，需在 `MapController.BuildRoadCenterIndex` 上用 **`Priority.High` Prefix** 完成靠路选址、面向道路 `GateSide` 决策与 JSON 落盘，让处于 **`Priority.Normal` Prefix** 的 `ZedRoadFix` 顺滑接管铺设外接主路；再用 **`Priority.Low` Prefix** 通过 `IL2CPPChainloader.Instance.Plugins`（定义于基类 `BaseChainloader<T>`）检测未安装 `ZedRoadFix` 时才触发独立修路兜底（直接写 `mainRoadTileIDAry` 时遵守 `VerifyBoundsMatch + Marshal.Copy` 安全规范并追加 `mainRoadCenterLists`）。
  3. **`BasicBullet` 掩体贴近穿射必须“双阶段拦截”，不能只钩 `OnHit`**：`BasicBullet.FixedUpdate()` 先调用返回单次命中 `RaycastHit2D` 的 `BasicBullet.UpdateHitCheck()`，紧接着判角色再调用 `BasicBullet.OnHit(RaycastHit2D)`。若仅在 `OnHit` 放行近距离沙袋，子弹会在 `UpdateHitCheck` 已终止于沙袋坐标而无法击中后方敌军；正确做法是在 `UpdateHitCheck` **Postfix** 检测射手距命中沙袋 `<= 2.45m` 时以 `result.point + dir * 0.04f` 向前重新射线跳过沙袋直接打向背后目标，同时在 `OnHit` **Prefix** 拦住远程命中（`> 2.45m`），并通过 `ItemData.itemId` 查询 `ItemManager.instance.itemAttrDic` 的 `ItemAttr.ItemName` / `ItemName_EN` 按武器口径分级扣除沙袋耐久；爆炸破坏经由 `BasicExplosion.ExplodeEffect()` **Postfix** 统一结算。
- **标准解法 (`ZedNemesis v3.1.0`)**：见 [`NemesisIronCitadel.cs`](../mods/ZedNemesis/src/NemesisIronCitadel.cs)、[`NemesisTacticalProps.cs`](../mods/ZedNemesis/src/NemesisTacticalProps.cs) 与 [`ZedNemesisPlugin.cs`](../mods/ZedNemesis/src/ZedNemesisPlugin.cs)。

### 15.40 怪物真实血量膨胀体系、灾变减伤上限、玩家近战 5 重连乘链与自定义伤害/做敌人平衡铁律 (`ZedIndustry v1.0.12`, `GameAssembly.dll` 反汇编实证 · 2026-11-22)
- **实证来源**：排查《废土重工》(ZedIndustry) 重型燃油链锯初期裸伤 `38f` 打怪明显刮痧期间，通过 `LibCpp2IL + Iced` 对 `BasicCharacterController.RefreshProperties` (`0x180C61EC0`)、`GetMonsterHPBalanceFloat` (`0x180C50AB0`)、`GetDifficultyHPFloat` (`0x180C4F750`)、`HordeElite.ApplyIfFlagged` (`0x180DB3BA0`)、`NuclearMutation.ApplyIfFlagged` (`0x181144200`)、`CharacterHitContext.Apply` (`0x1810878D0`)、`CataclysmLevel.Refresh` (`0x181625CB0`)、`BasicCharacterController.OnHit` (`0x180C5A570`)、`HumanCharacterController.OnHit` (`0x180F8D440`)、`HumanCharacterController.RefreshMeleeWeaponAttrs` (`0x180F9A880`)、`BasicCharacterController.OnMeleeWeaponHit` (`0x180C5CC90`)、`HumanCharacterController.ApplyMeleeSkillModifiers` (`0x180F64F40`) 与 `GameConfigs..cctor` (`0x1813BBD80`) 的完整反汇编实锤。
- **四大原版数值真相与做敌人/做武器基准**：
  1. **怪物真实血量多层膨胀公式**（`RefreshProperties` + `GetMonsterHPBalanceFloat` + `GetDifficultyHPFloat`）：
     - 凡非人类/非动物感染体，`BasicCharacterController.RefreshProperties` 计算最终血量写入 `difficultyFullHP (+0x464)` 与当前血量：
       `difficultyFullHP = maxHP × (GameConfigs.zombieHPFloat × CataclysmLevel.HpFloat) × DifficultyHPFloat × IslandBossHpScale`；
     - 其中 `GameConfigs.zombieHPFloat` 默认即 **`1.5f`**（仅 `ZombieController` 的人类/动物等免除分支返回 `1f`）；存档难度 `DifficultyHPFloat` 按难度档位为 `0.5 / 0.75 / 1.0 / 1.25`；若带精英或核变异词缀，早在 `Init` 阶段已由 `HordeElite.ApplyIfFlagged` / `NuclearMutation.ApplyIfFlagged` 预先放大基础 `maxHP (+0x68)`；
     - **大体型 Boss 穿甲增益门槛**：`CharacterHitContext.Apply` 在目标为非玩家侧、非 `FactoryMechController`、非联机客机外权体且 **`FullHP >= 6000f`**、同时 `armorPenetration >= 2` 时，伤害再乘 `1f + 0.1f × (Min(penetration, 5) - 1)`（满 `5` 级破甲对 `>= 6000 HP` 目标额外 `+40%`）。
  2. **实际掉血链路与灾变 `60%` 减伤天花板**（`BasicCharacterController.OnHit` + `HumanCharacterController.OnHit` + `CataclysmLevel.Refresh`）：
     - `BasicCharacterController.OnHit` 实际折算伤害为：
       `finalDamage = m_damage × partMultiplier × CataclysmLevel.DamageTakenFloat × ch.mutationDamageTakenFloat (+0x3B0)`；
     - 仅当非联机客机外权且开启 `onHitDirectCostHP (+0x6C9)` 时才执行直接扣减 `hp -= finalDamage`（`hp <= 0.1f` 触发死亡）；而类人角色/玩家由 `HumanCharacterController.OnHit` 在受击前另行按 **`damage /= part.defenseFloat (+0x4C)`** 护甲抵扣并走部位系统；
     - **灾变减伤上限**：`CataclysmLevel.Refresh` 将第 `2` 项减伤比钳位于 `[0, GameConfigs.cataclysmDefenseCap]`（默认 **`0.6f`**），再写入 `DamageTakenFloat = 1f - defense`，即中后期感染体最高可**直接免除 `60%` 伤害**；
     - **兄弟模组 `ZedNemesis` 对敌对人类与高甲联动**：启用 `ZedNemesis`（`RebalanceVanillaHumanCombat = true`）时，原版敌对人类血量乘以 **`VanillaHumanHpMultiplier`（默认 `5.2`）**，其 `OnHit` 前置过滤会对输入伤害除以该倍率后再按破甲系数（`<=1: 0.80x`、`2: 0.94x`、`>=3: 1.12x`）放行，且 **`armorPenetration < 4` 时单跳伤害硬封顶于 `48f`**（作用于 `HumanCharacterController.OnHit` 之前），自定义武器或新敌人对抗设计必须将此机制纳入预算。
  3. **玩家原版近战武器 5 重连乘伤害链（以及空手基准）**：
     - `HumanCharacterController.RefreshMeleeWeaponAttrs` 先以 `weaponAttr.damage × (1 + perk_meleeWeaponDamageGain) × skillProperty_meleeDamageFloat` 写入 `meleeAttackDamage (+0x684)`；
     - 实际砍中目标时（`OnMeleeWeaponHit` + `ApplyMeleeSkillModifiers`），再继续连乘 `meleeAttackDamageGain (+0x1B0)` × `buffMeleeAttackMultiplier (+0x3CC)` × **`GameConfigs.playerMeleeWeaponDamageFloat`（`1.25f`）** × 蓄力/连击系数 × **`RollMeleeCrit()`（触发时 `× 1.8f`）**；
     - 原版连空手攻击 `GameConfigs.defaultHandAttackDamage` 都有 **`45f`** 且吃全套连乘。**做武器铁律**：自定义持续近战/工具武器若跳过该连乘链只传静态裸伤，必然在中后期沦为刮痧；**做敌人铁律**：设计自定义丧尸/精英/Boss 的基础 `maxHP` 时，必须反向考量玩家满养成近战连乘 DPS、`ZedArsenal` 枪械实战 DPS（`1,500~2,500 DPS`），叠加默认 `1.5×` 僵尸血量与灾变倍率，切忌直接按白板面板数值估算单杀时间。
  4. **`CharacterBodyPart` 部位选取与 `showPlayerOnHitPanel` 双重语义陷阱**：
     - `BasicCharacterController.Init` 仅按 Unity 子节点遍历顺序 `GetComponentsInChildren<CharacterBodyPart>()` 填充 `characterBodyParts`，`all[0]` 极可能是四肢或低倍率/有防具部位，传入 `OnDirectedHit`/`OnHit` 后 `xmm11` 会乘以 `part.damageFloat (+0x48)`；自定义武器直伤须显式比对 `torseTransform.Pointer`（注意官方字段拼写为 `torse`）/ `headTransform.Pointer` 及 `IsClothingBodyPart` 挑选合理部位；
     - `OnHit` 第 7 参数 `showPlayerOnHitPanel` 不仅控制左下角 `InformationMassagePanel` 战斗伤害日志，还同时门控受击喷血雾与 `DropEffectRunner` 喷血滴；若全程传 `false` 会让命中失去血滴打击感与伤害数字反馈。高频多跳武器应按暴击或每 N 跳节流置 `true`，并显式补齐 `ch.OnHitByCharacter(h, ...)` 与 `HitMarkerFX.OnCharacterHit(...)` 才算完整接入原版战斗闭环。
- **标准解法 (`ZedIndustry v1.0.12`)**：见 [`IndustryHarvestOverhaul.cs`](../mods/ZedIndustry/src/IndustryHarvestOverhaul.cs#L1560-L1662) 中 `PickChainsawBodyPart` 与 `ComputeChainsawEnemyDamage` 的完整实现。

### 15.41 `AutopilotRoutePlanner` 内联陷阱、`Grid.street` 实为 `Byte[]` 与 `VehicleAutopilot` 出厂保守参数及退车 `Fail()` 阈值 (`ZedRoadFix`, `GameAssembly.dll` 反汇编与 IL2CPP 元数据实证 · 2026-11-22)
- **实证来源**：在 `ZedRoadFix` 实现「导航优先走公路」与「自动驾驶全面优化」期间，通过 `Mono.Cecil` 与 `LibCpp2IL + Iced` 对 `AutopilotRoutePlanner.BuildBaseGrid` (`0x180ae4630`)、`RecomputeChunk` (`0x180ae9f50`)、`ComputeCell` (`0x180ae7190`)、`CoverageCost` (`0x180ae78f0`)、`Plan` (`0x180ae9140`)、`BuildRoute` (`0x180ae5170`)、`VehicleAutopilot.Awake` (`0x180af0490`)、`Drive` (`0x180af0d60`)、`BeginRecovery` (`0x180af0660`) 与 `BasicVehicle` 实测查证。
- **核心底层真相**：
  1. **`WalkCost` 的 `0.1f` 已被内联，`Grid.street` 在 IL2CPP 中为 `Il2CppStructArray<byte>`**：反汇编证实 `AutopilotRoutePlanner.View.Cost` (`0x180af5660`) 与 `CoarsePath` (`0x180ae66f0`) 已直接内联 `WalkCost(c) = 1f + (c - 1f) * 0.1f` 压缩野地代价，**单 Hook `AutopilotRoutePlanner.WalkCost` 无效**；最稳做法是在 `AutopilotRoutePlanner.Plan(Snapshot, Vector2, Vector2)` Prefix 将 `snap.profile` 从 `PlanProfile.Walk` 改设为 `PlanProfile.Car`。此外 `AutopilotRoutePlanner.Grid.street` 的实测 Interop 类型是 `Il2CppStructArray<System.Byte>`（而非 `bool`），且 `BuildBaseGrid` 与 `RecomputeChunk` 均先循环调用 `ComputeCell` 再紧接着调用 `UpdateChunkMinCost` 与 `BuildComponents`，故在 `ComputeCell` Postfix 对 `tier[idx] == 0 && street[idx] == 0`（跳过 `IsInfinity`/`IsNaN`）放大代价即可零侵入同步生效于 `CoarsePath`、`CorridorMask`、`AStar` 与 `LineAcceptable`；
  2. **`VehicleAutopilot` 出厂保守参数与 `stuckTimes >= 8` 直接 `Fail()`**：`VehicleAutopilot..ctor` 默认写死 `cruiseHighway=11.0f, cruiseSecondary=10.5f, cruiseDirt=8.0f, cruiseField=6.0f, lateralAccel=3.0f, unreadyChunkSpeed=5.0f, rammingSpeed=5.0f, wheelBase=2.8f, manualResumeDelay=1.5f`；其中 **`unreadyChunkSpeed`（5.0~6.0 m/s）是防高速冲入未加载物理区块撞隐藏墙的核心安全底线，切忌无脑取消**。长轴卡车/`ZedRV` 房车按 `BasicVehicle.vehicleSize`（辅以 `vehicleCollider2D.size` / `bounds.size`）动态计算 `Clamp(len * 0.62f, 2.2f, 4.8f)` 取代写死 `2.8f` 可稳固过弯转向；同时 `BeginRecovery` 在 20 秒窗口内 `stuckTimes.Count >= 8` 即直接调 `Fail()` 放弃导航，配合放宽 `AutopilotSensors.IsFlimsyProp` 判定与适度有限次滑动窗口宽容可大幅减少误中断。
- **标准解法 (`ZedRoadFix`)**：见 [`RoadAutopilotPatches.cs`](../mods/ZedRoadFix/src/RoadAutopilotPatches.cs)，7 个新 Hook 均已验证 `ICF=1, RET6=False, JCC6=False` 且支持 `F5` 第 3 页实时调校与刷新。

### 15.42 多实例动态昼夜调色 `CommandBuffer` 3D 建筑、自发光分离与摧毁切废墟双哨防滞留规范 (`ZedNemesis v3.2.0`, `BepInEx\interop` Cecil 实证 · 2026-11-22)
- **实证来源**：`ZedNemesis v3.2.0` 实装可 360° 实时旋转+俯仰的 3D 探照灯哨塔期间，对 `UnityEngine.Rendering.CommandBuffer`、`Light2D` 等 `589` 次 Interop 调用的 `Mono.Cecil` 裁剪审计与跨模组 `AETerminalDrone3D.cs` / `TitanMechAttachment.cs` 管线整合实证。
- **核心架构与防踩坑要点**：
  1. **共享图集 + 实例微材质分离昼夜染与自发光**：遵循 `§15.5` 与 `§15.9`（单一共享 `CommandBuffer` + 禁用相机的原生 `projectionMatrix`，绝不 `Camera.Render()`），若多个 3D 建筑需要在同一帧随 `LightingManager.instance.globalIntensity` 与受击闪白单独染色，不可共用同一份修改 `material.color` 的主体 `Material`；正确做法是全部实例共享唯一烘焙图集 `Texture2D`（零显存膨胀），主体网格用按实例创建的轻量 `_instanceBodyMat` 改 `_BaseColor/color`，而发光灯镜/信标用全局共享全亮 `_emissiveMat`，在夜间实现“塔身冷暗、灯芯爆亮”的反差效果；
  2. **摧毁早退分支遗漏渲染致 3D 卡在完好画面坑**：当光束控制器（如 `UpdateSearchlights`）在 `sl.Destroyed == true` 时直接清理光锥并 `continue` 跳过更新循环，会导致 3D 离屏 `RenderTexture` 停在摧毁前最后一帧的完好模型上；必须在销毁早退分流以及道具池同步层 `SyncPropsNearPlayer` 与 `RefreshPropAppearanceAndCollider` 中均保障下发一次 `ruined: true` 的光栅重绘（随后凭状态锁永不再重画，零 GPU 开销）；
  3. **同步真实 URP `Light2D` 角度与层安全**：按游戏 2D 世界极角 `angleDeg` 驱动 `Light2D`（`LightType.Point` 聚光参数）必须将 Transform Z 轴设为 `angleDeg - 90f`，且必须从玩家 `handFlashLight` 复制 `blendStyleIndex`/`lightOrder`/`m_ApplyToSortingLayers` 并经过非空兜底校验。
- **标准解法 (`ZedNemesis v3.2.0`)**：见 [`NemesisWatchtower3D.cs`](../mods/ZedNemesis/src/NemesisWatchtower3D.cs)、[`NemesisTacticalProps.cs`](../mods/ZedNemesis/src/NemesisTacticalProps.cs) 与 [`NemesisCitadelSystems.cs`](../mods/ZedNemesis/src/NemesisCitadelSystems.cs)。

### 15.43 `ItemType.Clothing` 奇偶 ID、静态 `GetArmorPoints` 上下文、`RefreshWornFaceMaskSprites` 硬编码与武器穿甲逆向推导铁律 (`ZedArsenal v2.0.0`, `Assembly-CSharp.dll` / `Mono.Cecil` 与 `LibCpp2IL + Iced` 实证 · 2026-11-22)
- **实证来源**：`ZedArsenal v2.0.0`（方案 A 单兵战术护具与模块化护甲系统）期间对 `Assembly-CSharp.dll`、`GameAssembly.dll` 的 IL、`Mono.Cecil` 递归审计、Roslyn 编译报错与 109 个原生目标 `dobby.dll` 跳板实测所得。
- **五大核心底层真相与防踩坑规范**：
  1. **服装基类 `ItemType.Clothing` 的 `% 10 == 0` / `BaseId + 1` 法则与三类穿戴贴图隔离路径**：
     - 模块化背心按 `BaseId % 10 == 0` 注册基底，上衣躯干实际穿戴与图标实例为 `TorsoId = BaseId + 1`（`% 10 == 1`）；制造背心的合成配方必须显式指定 `recipe.outputBodyPartIndex = 1`（否则按 `-1` 默认生成，会导致掉落或部件映射错乱）；
     - **致命缺失 MOD 深坑 (`FindItemAttrById` `0x1814AB110` 反汇编实锤)**：`ItemManager.FindItemAttrById` 先查 `im.itemAttrDic.ContainsKey(itemId)`；若未命中且 `BaseModData.IsModRuntimeId(itemId)` (`0x18155A710`，即 `100000..999999`) 为真，会**直接跳过**原版的 `(id / 10) * 10` 折算并返回 `null`，触发 `GetOrCreateMissingItemAttr` 令 `TorsoId` 报“缺失 MOD”。因此**必须**额外写入 **`im.itemAttrDic[torsoId] = cl;`**（仅写字典，**绝不可**写入 `itemList`/`clothingList`/`itemTypeAttrDic` 防战利品重复）；
     - 面具（`1302` 克隆）的 `HumanCharacterController.RefreshWornFaceMaskSprites` 原生直接按 `Resources.LoadAll("FaceMask" + id)` 读内置包，完全绕过 `ModSpriteRegistry`，必须用 Postfix 对自定义面具强制回填前后精灵；披风（`1501` 克隆）须走 `ProceduralCloak.SetTexture` + `UnifiedSilhouetteMask.InjectMaskClass`；头盔（`1617` 克隆）则通过 `ItemFeature_HeadDecoration` + `ModHeadDecorationRegistry` 挂载并保留正背面锚点（正面 `(0.461f, 0.329f)` / 背面 `(0.483f, 0.313f)` 附近）。
  2. **`HumanCharacterController.GetArmorPoints` 实为静态方法、`HeadDamageFloat` 方向与 `NightVision.Request` 每帧重置**：
     - `HumanCharacterController.GetArmorPoints(ItemData itemData, float defenseValue)` 为 **`static`** 方法，在其 Harmony 补丁中声明 `HumanCharacterController __instance` 会直接被 Cecil 判定为静态绑定失败并在运行时崩溃；若需针对《天谴强敌》敌对 NPC 跳过额外防弹减伤以防海绵怪，必须在 `HumanCharacterController.RefreshEquipmentGains` Prefix/Finalizer 维护 `[ThreadStatic]` 上下文栈供 `GetArmorPoints` 读取（悬停面板/改装台查询时栈为空，仍可正确展示插板增防）；
     - `CharacterBodyPart.RefreshArmorDamageFloat` 对头部 `armorDamageFloat` 取最小值覆盖，且 `HeadDamageFloat` 是**伤害乘数**（越小越抗爆头）；`NightVision.Request(Color)` 原生**每帧清空重置**，开启头盔夜视时须每帧持续请求，并对旧 `Shift+L` 光源热键退让协调。
  3. **缺失的 `ItemManager.Instantiate` / `GameController.GenerateItem` 与 `registryVersion` 静态访问陷阱**：
     - 原版 `Assembly-CSharp.dll` 中**不存在** `ItemManager.Instantiate` 与 `GameController.GenerateItem`；运行期生成自定义物品/卸下配件返还必须调用实例方法 **`im.GetRandomDataByAttr(attr, false, false)`**，背包满时地面掉落兜底必须调用 **`GameController.instance.DropItemByPlayer(item, pos, 0f, 0f, 0, zLevel)`**；
     - `ItemManager.registryVersion` 是**静态属性**（`Get=True, Set=True`），须通过类型名 `ItemManager.registryVersion++` 访问（实例访问报 `CS0176`）。
  4. **`ItemAttr_RangedWeapon` 无 `penetrateTime` 与词条穿透白板反推**：
     - `ItemAttr_RangedWeapon` 不含 `penetrateTime`，且 `BasicRangedWeapon.GetBasePenetrateTime` 是双参静态 `(ItemData, ItemAttr_RangedWeapon)`；在 `BasicBullet.Init` 计算武器白板基础穿甲时，对未收录在静态 `PENETRATION_SPECS` 表的枪械（如外挂模组枪或新版本枪），应以 `bullet.penetrateTime` 减去 `Math.Max(0, fw.affixPenetrateInt)` 及 Mod 自定义 `ap_boost` 加成，再按 `effectiveAp = basePen + Min(extraPen, 1)` 封顶跨档并将溢出穿甲转为破板磨损。
  5. **搜刮池 `itemRarity` 倒置曲线、禁用 `<= 0` ID 判定与防重复提示锚点**：
     - `ZED ZONE` 的 `itemRarity` 呈高数值更罕见的倒置分布（须校准于 `0.60f..0.97f`）；自定义物品 ID 拦截应避免 `itemId <= 0`（会误伤原版木材 `0` 且触发静态扫描拦截），对肯定不可能是 0 的自定义 ID 用 `itemId < 1` 或 `< 9000`；背包说明文本去重优先用可读唯一锚点如 `"Shift+B"`。
  6. **原版左键物品展开菜单注入规范（`ButtonsPanel.ShowButtons` / `ClosePanel`）**：
     - 复用 `BasicItemUI.ShowItemOptions` Prefix 记录当前选中物品栏 UI，在 `ButtonsPanel.ShowButtons(RectTransform, List<Button>)` Prefix 从安全非危险按钮（跳过空文案、`---`、丢弃、拆解）克隆并设置琥珀文字与独立点击委托插在「修复」之后（或「丢弃/锁定」前），同时更新 `buttonList` 与 SiblingIndex；在 `ButtonsPanel.ClosePanel` Postfix 按 `bp == null || !bp.gameObject.activeInHierarchy` 销毁克隆对象，可与 `AETerminal` 的「锁定物品」按钮零冲突共存。
- **标准解法 (`ZedArsenal v2.0.0`)**：见 [`ArsenalArmorSystem.cs`](../mods/ZedArsenal/src/ArsenalArmorSystem.cs)、[`ArsenalArmorModifyUI.cs`](../mods/ZedArsenal/src/ArsenalArmorModifyUI.cs)、[`ArsenalDevSupplyUI.cs`](../mods/ZedArsenal/src/ArsenalDevSupplyUI.cs) 与 [`ZedArsenalPlugin.cs`](../mods/ZedArsenal/src/ZedArsenalPlugin.cs#L1510-L1585)。

### 15.44 中立多阵营 `IsHostileCamp` 放行边界、`ChunkType` 实际枚举、`FindObjectsOfType<T>` 返回值及 `TradePanel.OpenPanel` Dobby 序言实证 (`ZedNemesis v0.4.0`, `Assembly-CSharp.dll` / `LibCpp2IL + Iced` 实证 · 2026-11-22)
- **实证来源**：制作 `ZedNemesis v0.4.0` 三人类阵营外交（钢铁秩序中立化/原生贸易、黑曜雇佣兵对峙、疯狗掠夺者结盟）期间对 `Assembly-CSharp.dll` 枚举、Roslyn IL2CPP 编译报错及 `GameAssembly.dll` 序言汇编的直接实测验证。
- **三大必避深坑**：
  1. **`CharacterData.IsHostileCamp` / `BasicCharacterController.IsHostileCamp` 放行过度会引爆原版 NPC 误杀连环战**：原版中立幸存者 AI 直接依据 `IsHostileCamp` 判断是否主动开火；若把中立阵营（钢铁秩序 `7101`）或对峙预警阵营（黑曜雇佣兵 `7102`）也一律设为 `IsHostileCamp = true`，原版幸存者见到即直接点射进而彻底打乱中立体验。`IsHostileCamp` 只应对无差别攻击一切非匪帮目标的疯狂派系（`CampMadDogRaiders = 7103`）返回 `true`，其余中立或条件敌对阵营一律交由 `IsSameSideForDamage` + `GOAPAgent.SetThreatData` 精细过滤。
  2. **`ChunkType` 真实枚举缺省项与 `FindObjectsOfType<T>()` 的 `Il2CppArrayBase<T>` 坑**：`Assembly-CSharp.dll` 的 `ChunkType`（共 `43` 项）中**不存在**直觉名称 `City` / `Suburb` / `Commercial` / `PoliceStation` / `FireStation` / `School`，城镇商业街区应改判 `Town` / `Hospital` / `SuperMarket` / `GunShop` / `GasStation` / `TrainStation` / `Mall` / `Stadium` / `CargoTransferStation` / `Dock` / `Port`；此外 `UnityEngine.Object.FindObjectsOfType<TerrainObject>()` 在 IL2CPP 下返回 `Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase<TerrainObject>`，不可强写为 `Il2CppReferenceArray<TerrainObject>` 变量接收（会报 `CS0266` 编译错），须用 `Il2CppArrayBase<TerrainObject>`。
  3. **`TradePanel.OpenPanel` 6 字节 Dobby 安全序言实证与点击回调隔离**：反汇编实测 `TradePanel.OpenPanel(HumanCharacterController)` (`VA=0x181523910`) 前 `7` 字节为 `push rsi; push rdi; sub rsp,78h` (`40 56 57 48 83 EC 78`)，无任何跳转/调用，具备完整 `>=6` 字节线性覆写空间 (`Danger=False`)；同时必须在用户主动按 `[F]` 点击的 `InteractDelegate` 回调中按需初始化 `PlayerPanel.instance` 栈（**严禁**放在 `Update` 后台轮询中触碰任何 UI `.instance`），并在阵亡/通缉/销毁时同步 `InteractManager.RemoveInteract`。
  4. **中立人类 NPC 的三大隐藏敌意暗坑 (`GOAPAgent` 与 `MouseController`/`CharacterInput`)**：
     - 原生 `GOAPAgent.UpdateAgentSight` (`0x180681950`) 使用 **`camp % 10`** 做同阵营跳过对比，且 `GOAPAgent_Looter` 对 `GOAPAgent.get_isBanditAgent` (`0x18068CAA0`) 无条件返回 `true`，同时 `GOAPTeamCoordinator.BroadcastThreat` 会直接通过 `GOAPAgent.ReceiveThreatData` (`0x18067C1D0`) 绕过 `SetThreatData` 塞入仇恨、甚至在 `ResumeGOAP()` 早于包装组件 `Bind()` 的空窗期内就锁定玩家。打造中立人类小队必须：① 在 `agent.ResumeGOAP()` 之前先完成组件 `Bind` 与 `isBandit = false`；② 在 `ShouldAllowGoapThreat` 中对早期的 `npcData.characterData` 做兜底；③ 额外钩住 `ReceiveThreatData` Prefix 与 `get_isBanditAgent` Postfix（均为 `Danger=False`）；④ 模组自身子弹/载具/手雷/自爆无人机伤害入口全量走外交开关，把 `ShouldAllowAttackOnTarget` 置于 `target == player` 分支**之前**；
     - 自建 IMGUI 弹窗只钩 `EventSystem` 时，原版 `MouseController` 仍会把鼠标指针藏起来且世界鼠标动作照常触发开枪：打开面板必须显式调用 `Cursor.visible = true; Cursor.lockState = CursorLockMode.None; MouseController.InvalidateCursorCache();`（在 `Update()` 内维持），并联动 `MouseController.IsMouseOverUI`、`CharacterInput.anyBlockingPanelOpen`、`CanPressMouse`、`CanControlMouseActions` 补丁（均经实测 `Danger=False`）。
  5. **濒死倒地时序漏判、`CanRescue` 尾调用 `IsSameSideForDamage` 及 `GOAPGoal_WarningHumanEnemy` 枪口盯人坑**：
     - 原版 `HumanCharacterController.CharacterDead` 内部会先调用 `CharacterAidManager.TryBeginDowned`；若 Mod 的 `CharacterDead` Prefix 提前把单位从 `ByHostPtr` 移出，而 `OnTryBeginDownedPrefix` 只查了 `ByHostPtr`，就会漏判导致敌人进入原生濒死倒地！加之 `CharacterAidManager.CanRescue` (`0x180B282A0`) 末尾直接 `jmp IsSameSideForDamage`，若两支原本对峙/中立的自定义人类阵营在停火态下互判 `IsSameSide = true`，就会出现“甲阵营跑去扶起被玩家打倒的乙阵营敌人”。解法：`IsNemesisHumanCharacter` 同时检查 `ByHostPtr`、`characterName` 前缀与自定义 `camp`，在 `TryBeginDowned` 与 `CanEnterDowned` (`0x180B28120`) 双重阻断，并在 `CanRescue` Postfix 禁止任何人扶起自定义敌兵；
     - 原生 `GOAPGoal_WarningHumanEnemy` (`0x1808CD970`) + `GOAPAction_WarningHumanEnemy.Execute` 会让持枪中立人类一靠近玩家就执行 `LookAtPositionSmooth(玩家) + PullOutWeapon()` 造成“不打人但枪口一直对着玩家转”。必须对自定义人类兵团屏蔽 `GOAPGoal_WarningHumanEnemy.IsValid`，并在和平巡逻/交易停步期间主动 `HolsterWeapon(false, false)`。
  6. **收枪 (`HolsterWeapon`) 与原生 `GOAPAction_EquipRangedWeapon` / `EquipMeleeWeapon` 无限切枪拔河循环**：
     - `HumanCharacterController.HolsterWeapon` (`0x180F80620`) 会把手中武器挂点 `SetActive(false)`；随后原版 `GOAPAgent.UpdateAgentState_HumanWeapons` 误判“未装备可用武器”，在帧循环中不停派发 `GOAPAction_EquipRangedWeapon.Execute` (`0x18055A830`) 与 `GOAPAction_EquipMeleeWeapon.Execute` (`0x18055A140`) 切换主副武器并调用 `PullOutWeapon()` (`0x180F95C30`)，若 Mod 又每帧调用 `HolsterWeapon` 就会形成高频原地抽搐切枪鬼畜。解法：① Prefix 接管 `GOAPAction_EquipRangedWeapon.Execute` 与 `GOAPAction_EquipMeleeWeapon.Execute`（`__result = true; return false;`）；② 在 `PullOutWeapon` Prefix 拦住应保持收枪的和平单位 (`ShouldStayHolstered()`)；③ 收枪使用瞬收参数 `HolsterWeapon(true, false)` 并加冷却节流 (`0.85s`) 与双标志判空（`!holsterWeapon && !hosterRangedWeapon`）。
- **标准解法 (`ZedNemesis v0.4.0`)**：见 [`NemesisFactionDiplomacy.cs`](../mods/ZedNemesis/src/NemesisFactionDiplomacy.cs) 与 [`ZedNemesisPlugin.cs`](../mods/ZedNemesis/src/ZedNemesisPlugin.cs)。

### 15.45 `NetChatSync.OnClientReceive` 前 6 字节 `je short` 陷阱、Unity 2023 IL2CPP 音频裁剪规避、`AudioCategory` 实测与网易云外链 302 `/404` 预检 (`ZedRV v1.3.0`, `GameAssembly.dll` / `Mono.Cecil` 实证 · 2026-11-22)
- **实证来源**：`ZedRV v1.3.0` 开发房车车载音乐厅与 `DrivingPanel` 旁迷你音响挂条期间，对 `ZedZone.Net.NetChatSync`、`DrivingPanel`、`AudioCategory` 枚举、`UnityEngine.AudioModule.dll`、`UnityEngine.UnityWebRequestAudioModule.dll`、`UnityEngine.UnityWebRequestModule.dll` 与 `UnityEngine.IMGUIModule.dll` 执行 `Mono.Cecil` 与 `LibCpp2IL + Iced` 审计并参考 `TartaricAcid/NetMusic` 架构实测所得。
- **四大核心踩坑实证**：
  1. **`ZedZone.Net.NetChatSync.OnClientReceive` 前 6 字节包含短跳转 `je short`（`badJcc=True`），应彻底避 Hook**：反汇编 `OnClientReceive(MsgChat, NetPeer)`（`VA=0x180BD1130`，全文仅 `0x4B` 字节）可见 `+0x00: test rdx,rdx; +0x03: je short 0x180BD117A`，落入 Dobby 前 6 字节危险区；而其成功路径唯一的业务调用就是 **`this.Append(msg.senderId, msg.senderName, msg.text)`**。与此同时 `OnHostReceive` (`VA=0x180BD13F0`)、`Append` (`VA=0x180BD03C0`) 与 `ShowSpeechBubble` (`VA=0x180BD1AF0`) 三者均具备 `share=1, badRet=False, badJcc=False` 的干净序言。故联机隐身信令频道应采用 **`OnHostReceive + Append + ShowSpeechBubble` 三钩方案**（结合 `(senderId, seq)` 去重与 `senderId == NetworkManager.instance.localPlayerId` 忽略回声），100% 避开 Dobby 短跳转风险且零聊天框/气泡刷屏；此外 `NetworkManager.localPlayerId` 为实例属性（须通过 `NetworkManager.instance.localPlayerId` 读取，不可当静态调用）。
  2. **Unity 2023.1.18f1 IL2CPP 音频与网络裁剪清单一览**：
     - **`AudioSource.get_time` 被裁剪**，但 `set_time`、`get_timeSamples`、`set_timeSamples`、`AudioClip.get_frequency`、`get_samples`、`get_length` 均为 `[native=True]`！读取与跳转播放进度必须统一改用 `timeSamples / (float)clip.frequency` 与 `clip.samples`；
     - **`DownloadHandlerAudioClip.get_streamAudio`（与 `UnityWebRequest.GetAudioClip`）被裁剪**，加载本地/网络音频必须用 **`UnityWebRequestMultimedia.GetAudioClip(uri, audioType)` + `DownloadHandlerAudioClip.GetContent(uwr)`**（二者均 `[native=True]`），并将外网下载卸载到 .NET `HttpClient` 后台线程落盘至 `%TEMP%\ZedRV_MusicCache\` 后以 `file://` URI 解码，防主线程卡顿；
     - **`AudioCategory` 枚举实际仅含 `{ Sfx = 0, Vehicle = 1, Ambience = 2, UI = 3 }`**（无 `Music`），且 `AudioController.CategoryVolume(AudioCategory)` 与 `DrivingPanel.compactMode` 均为 **`static` 成员**；
     - **`GUIUtility.systemCopyBuffer` (`get` / `set`) 为 `[native=True]`**，可直接实现一键读取剪贴板粘贴分享链接；**`RectTransform.GetWorldCorners(Il2CppStructArray<Vector3>)` 与 `Canvas.renderMode/worldCamera` 为原生可用**，适合停靠紧贴原版 UI 组件（当 `DrivingPanel` 根节点为全屏容器时需统计 `speedNeedleImage` / `engineStartButton` 等活跃子控件的屏幕联合包围盒并避让右下角武器框）。
  3. **网易云音乐直连接口与 302 `/404` VIP 拦截细节**：
     - 搜歌接口使用 `https://music.163.com/api/search/get/web?s={q}&type=1&limit=N`（旧 `/weapi/cloudsearch/get/web` 已失效）；歌词使用 `https://music.163.com/api/song/lyric/?id={id}&lv=-1&kv=-1&tv=-1`；歌单优先 `GET https://music.163.com/api/v6/playlist/detail?id={listId}` 并用批量 `GET /api/song/detail/?ids=[...]` 补齐缺项（若自写 `EncryptUtils` 的 WEAPI `rsaEncrypt` 回退，.NET 6 构造 `BigInteger` 时须传 `isUnsigned: true, isBigEndian: true` 以对齐 Java `BigInteger(1, bytes)`）；
     - 公开直链 `https://music.163.com/song/media/outer/url?id={id}.mp3` 遇到纯 VIP 或下架曲目时会 **`302` 跳转到 `http://music.163.com/404`**，必须在禁止自动重定向的探测请求里拦截 `/404` 并检查下载文件头魔数（`ID3`/`0xFF 0xE0` -> `MPEG`、`OggS` -> `OGGVORBIS`、`RIFF` -> `WAV`），拒绝 `<html` 错误页写入缓存。
- **标准解法 (`ZedRV v1.3.0`)**：见 [`RvNetEaseApi.cs`](../mods/ZedRV/src/RvNetEaseApi.cs)、[`RvMusicSystem.cs`](../mods/ZedRV/src/RvMusicSystem.cs)、[`RvMusicUI.cs`](../mods/ZedRV/src/RvMusicUI.cs) 与 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs#L1344-L1393)。

### 15.46 `ItemAttr_Magazine.IsMagazineFit` 枚举陷阱、合法子弹预制体清单、`UseItem_RangedWeapon` 不刷背包、高帧率 `boltActionClip` 重合与 IL2CPP `RaycastHit2D` 禁忌 (`ZedArsenal v2.0.0`, `Assembly-CSharp.dll` / `resources.assets` / `Mono.Cecil` 实证 · 2026-11-22)
- **实证来源**：修复 `ZedArsenal v2.0.0` 实机排查 5 大问题（防弹衣插板详情缺失、M134 加特林无法换弹/联动枪无弹道报错、右键装备步枪背包不立即刷新、莫辛纳甘等栓动步枪缺拉栓音）及 Gate 3 `Mono.Cecil` 审计期间对 `Assembly-CSharp.dll`、`resources.assets`、`BepInEx\LogOutput.log` 与 `ArsenalCrossoverVfx` 的实测验证。
- **六大核心实证陷阱与解法**：
  1. **`ItemAttr_Magazine.IsMagazineFit` 只认 `magazineFit` 枚举 `0 / 1 / 2`，误填枪械 ID 必永久不兼容**：原生 `ItemAttr_Magazine.magazineFit` 枚举值为 `PrimaryAndSecondary = 0`、`PrimaryOnly = 1`、`SecondaryOnly = 2`。若错把目标枪械 ID（例如 `421`）填入弹匣 JSON 的 `"magFit"`，原版 `IsMagazineFit` 会在所有 Harmony Postfix 执行之前就先一步直接返回 `false`，导致加特林弹鼓永远装不进枪里；专属限定匹配必须把基础 `"magFit"` 设成 `1`（或 `0/2`）放行前置校验，再在 `FilterMagazineCompatibility` Postfix 内拦截配对。
  2. **原版 `resources.assets` 合法 `bulletPrefabName` 全量清单（填写 `"SniperBullet"` / `"RifleBullet"` 必空引用崩弹）**：实测 `resources.assets` 中实际存在的子弹预制体名称仅为：`22LRBullet`、`25AirGunBullet`、`300MagBullet`、`45ACPBullet`、`5.56mmBullet`、`50AirGunBullet`、`50BMGBullet`、`7.62mmBullet`、`9mmBullet`、`FlareBullet`、`FlareBullet32x32`、`RailgunBullet`、`ShotgunBullet`。原版并不存在 `"SniperBullet"` 或 `"RifleBullet"`，使用不存在的名字会在开火瞬间报错 `The Object you want to instantiate is null` 且零弹道零伤害；此外已缓存在武器上的尺寸/伤害/预制体属性在旧档运行时必须显式覆盖同步。
  3. **`BasicItemUI.UseItem_RangedWeapon` 成功装备分支不刷新背包 UI**：原生 `BasicItemUI.UseItem_RangedWeapon` 仅在 `TryMoveToWeaponSlot == false` 失败分支调用 `GameController.RefreshInventoryPanels()`，成功把背包内枪械移入武器槽时却跳过刷新，导致背包网格看似没变化，必须关闭背包重开才更新。需挂 `BasicItemUI.UseItem_RangedWeapon` Postfix，补调 `GameController.instance.RefreshInventoryPanels()` 并遍历刷新 `PlayerPanel.instance.weaponSlotUIAry[i].RefreshSlotUI()`。
  4. **`BasicRangedWeapon.UpdateFiring` 把 `boltActionClip` 写死在 `fireFrameFlag + 5` 帧导致高帧率拉栓消音**：原生仅延迟 `5` 帧触发 `boltActionClip`（`165Hz` 下仅约 `30ms`），会被巨大的枪声瞬间爆音完全掩盖。必须在 `BasicRangedWeapon.Init` 接管记录原 `boltActionClip` 后将字段置空，再在真实开火后按 `0.26s~0.30s` 物理时间延时通过独立控音逻辑 `PlayOneShot` 播放（切枪、装弹、停用时自动取消）；同时 `GameController.soundVolume` 为实例属性，须经 `GameController.instance.soundVolume` 读取而非静态访问。
  5. **Tooltip 去重标记严禁与静态物品简介撞词**：`AppendVestDetailString` 若用 `"Shift+B"` 判断是否已追加过详情，只要静态 `DescCn`/`DescEn` 文本里原本就含 `"Shift+B"`，就会命中早退吞掉整段防弹插板/内衬实时说明。去重标记应选用只有动态详情段才会生成的专有标题锚点（`"【防弹插板】"` / `"[Ballistic Plate]"`）。
  6. **IL2CPP Harmony 补丁严禁声明 `RaycastHit2D` 参数**：即便在 `BasicBullet.OnHit(RaycastHit2D hit)` 上挂补丁，只要方法或辅助函数签名中出现 `UnityEngine.RaycastHit2D` 值类型参数，就会触发 Cecil 跨 ABI 值类型警报并在运行时造成栈损坏风险。应改为 `OnBulletHit(BasicBullet __instance, bool __result)` 并配合 `Physics2D.OverlapCircleAll` 查找命中点邻近有效目标。
- **标准解法 (`ZedArsenal v2.0.0`)**：见 [`ArsenalArmorSystem.cs`](../mods/ZedArsenal/src/ArsenalArmorSystem.cs)、[`ArsenalAmmoAndMagazines.cs`](../mods/ZedArsenal/src/ArsenalAmmoAndMagazines.cs)、[`ArsenalCustomWeapons.cs`](../mods/ZedArsenal/src/ArsenalCustomWeapons.cs)、[`ArsenalCrossoverVfx.cs`](../mods/ZedArsenal/src/ArsenalCrossoverVfx.cs) 与 [`ZedArsenalPlugin.cs`](../mods/ZedArsenal/src/ZedArsenalPlugin.cs)。

### 15.47 误拦战斗单位 `EquipWeapon` 致 `PullOutWeapon` 音频死循环、`BuiltIn` 内仓武器 `defaultMagazineId == 0` 撞木材陷阱及卡壳/换弹无冷却连响 (`ZedNemesis v0.4.0`, `GameAssembly.dll` + 跨模组实证 · 2026-11-22)
- **实证来源**：排查《天谴强敌》疯狗掠夺者小队刷出交战时频繁出现“咔嚓咔嚓”高频音频卡死，通过 `LibCpp2IL + Iced` 反汇编 `GOAPAction_RangeAttack.Execute` (`0x180566760`)、`GOAPAction_RangedWeaponReload.Execute` (`0x180569540`)、`HumanCharacterController.PullOutWeapon` (`0x180F95C30`)、`HumanCharacterController.EquipWeapon_WeaponSlot` (`0x180F769E0`)、`BasicRangedWeapon.Fire` (`0x1814E23F0`)、`BasicRangedWeapon.Reload` (`0x1814EF230`) 并对照 `ZedArsenal` `ArsenalCustomWeapons.cs` 内 `SKS` / `莫辛-纳甘` / `AA-12` 定义所得。
- **三大核心机制与防踩坑规范**：
  1. **不可无条件拦截战斗态强敌的 `GOAPAction_EquipRangedWeapon` / `EquipMeleeWeapon` 返回 `true`，且必须节流 `PullOutWeapon`**：`GOAPAction_RangeAttack.Execute` (`+0x1F5`) 与 `GOAPAction_RangedWeaponReload.Execute` (`+0x30`) 会高频调用 `HumanCharacterController.PullOutWeapon()`（其 `+0x1B7` 调用 `AudioController.PlayAudioclip3D` 与 `+0x200` 调用 `PlayCharacterActionSound`）。若对双武器槽角色（如 `RaiderWelder` 0槽锤 + 1槽AA-12）无差别拦掉 GOAP Equip 并返回 `true`，会令 GOAP 误判无需换槽却又拿不到预期武器，每帧重入 `PullOutWeapon()` 形成每秒几十响“咔嚓”声。解法：`OnEquipRangedWeaponExecutePrefix` / `OnEquipMeleeWeaponExecutePrefix` 仅拦截应保持收枪的和平单位 (`hu.ShouldStayHolstered()`)；同时在 `PullOutWeapon` Prefix 对已持有显形武器（`!holsterWeapon && !hosterRangedWeapon && activeInHierarchy`）或 `0.45s` 内重复拔枪调用直接短路，且自写开火兜底须先调用 `PullOutWeapon()` 再清除 `holsterWeapon` 标志以免触发前被误判为已持枪。
  2. **`FeedingType.BuiltIn` 固定内仓枪（`SKS`、`莫辛-纳甘`）`defaultMagazineId == 0` 撞上原版 `ID=0`（木材）陷阱**：`ZedArsenal` 与原版内置弹仓武器将 `defaultMagazineId` 设为 `0`、供弹类型设为 `FeedingType.BuiltIn`。若补弹/配装仍以 `defaultMagazineId >= 0` 或 `!spec.TubeFed` 判定“使用弹匣”，不仅会把 `itemId = 0`（木材）强传给 `BuildFullMagazine` 并塞进士兵背包，还会让内仓枪跳过 `LoadLooseAmmoIntoWeapon` 造成永远 0 发弹、每帧反复尝试 `rw.Reload()`。必须双条件判断 **`rwAttr.feedingType == ItemAttr_RangedWeapon.FeedingType.Magazine && rwAttr.defaultMagazineId > 0`**，并在 `BuildFullMagazine` 入口阻断 `magId <= 0` 与 `ItemAttr_Magazine == null`。
  3. **高射速全自动连喷（`AA-12`）卡壳干扣与无冷却 `Reload()` / 临界距切槽**：`BasicRangedWeapon.Fire` (`+0x205`) 遇到过热/故障 `isMalfunction == true` 时会拒绝出弹并伴随扳机机械声；自写 `TickWeaponDiscipline` 与 `TickActiveWeaponCombat` 若不先判断 `rw.isMalfunction`（调用 `CoolDownOnMalfunctionCleared` + `ClearWeaponMalfunction` 后跳过当帧 `Fire`）、不对空弹 `rw.Reload()` 与原生开火未减弹重试加冷却（`_reloadRetryCooldown = 0.95f`、`!firedVanillaBullet` 后至少冷却 `0.15s`），且双武器近战/枪械切换未拉宽迟滞死区（如 `<=3.8m / >=6.8m` + `1.50s` 冷却），就会同时爆发卡壳空扣、鬼畜换弹与临界距离疯狂切槽叠音。
- **标准解法 (`ZedNemesis v0.4.0`)**：见 [`ZedNemesisPlugin.cs`](../mods/ZedNemesis/src/ZedNemesisPlugin.cs#L435-L480)、[`NemesisFactionAndGear.cs`](../mods/ZedNemesis/src/NemesisFactionAndGear.cs#L649-L691) 与 [`NemesisHumanUnit.cs`](../mods/ZedNemesis/src/NemesisHumanUnit.cs#L1241-L1805)。

### 15.48 2.5D 建筑原版圆孔半透 `CircleTransparencyHole` 接入规范、北墙碰撞下移防室内误判/家具穿帮，以及 Python 预览光栅器双重反转 `cross_z` 陷阱 (`ZedRV v1.3.1`, `GameAssembly.dll` + 视觉对比实证 · 2026-11-22)
- **实证来源**：排查 `ZedRV` 展开房车北侧屋顶边缘无法贴脚穿过/不半透及 3D 蓝图与 2.5D 展开外观不一致期间，通过 `LibCpp2IL + Iced` 反汇编 `CircleTransparencyHole.IsHoleEnabled`/`HasHoleMaterial`/`SetHole` (`0x181674C80..0x181675230`)、`BuildingFloor.UpdatePlayerBehindWallHole` (`0x1804D0160`)、`SecondIslandTallOccluder.Update` (`0x181861950`)，并对 `build_rv_3d_blueprint.py` / `build_aligned_parked_sprites.py` 逐三角面绕序验算所得。
- **三大核心实战铁律**：
  1. **原生复用原版人物周围圆孔半透 (`CircleTransparencyHole`)**：游戏原版房屋与高遮挡物体使用 `GameController.instance.foregroundTransparentMaterial`（Shader 内建 `_CircleRadius` 与 `_CircleHole` 属性，自动读取全局人物屏幕位置打柔和透明圆窗）。自建 2.5D `SpriteRenderer` 建筑只需：用 `CircleTransparencyHole.IsHoleEnabled(mat)` 校验材质有效性 → 赋为 `sr.sharedMaterial` → 按玩家相对北侧投影盒调用 `CircleTransparencyHole.SetHole(sr, true/false)`（内部用 `MaterialPropertyBlock` 独立开关，**绝不污染原版共用材质状态**），即可原汁原味融入游戏原版视觉；同时须保留材质为空时自动降级为平滑调整 `SpriteRenderer.color.a` 的兜底路径。
  2. **2.5D 建筑北墙碰撞下移必须三点联动，严防室外误判进屋与家具穿帮**：为了让玩家在建筑物北侧屋顶投影带下方贴近地面北底脚走动并捡取地上背包，需要将北墙 `BoxCollider2D` 上沿从“屋顶图像最高像素”下移到“真实地面北底脚”（如保留 ~9px 实心厚度防穿墙）。此时若不**同步收紧室内区域判定 `IsPointInsideCabin()` 的北界**并把**车内家具/墙上设备隐藏条件收严为 `_localPlayerInside == true`（不能再用 `_roofAlpha < 0.35f` 等亮度关联）**，玩家站在室外北墙根时就会提前触发半透并暴露房间内部摆设甚至被误判定进屋。此外推离出脚框 `GetBodyOuterBoundsWorld()` 仍应保留完整建筑外廓。
  3. **Python 软件光栅预览器（对齐 `Rv3DMeshBuilder.cs`）的双重镜像 `cross_z` 符号陷阱**：Unity 运行时 `MapPointBpToUnity(-x, z, -y)`（行列式 `-1`）配反转顶点序 `[i0, i2, i1]` 是**唯一合法**的 Unity 左手系外法线 CCW→CW 写法；但在 Python `render_model_view()`（用右手叉乘检查屏幕空间 `cross_z = (c1-c0)x(c2-c0)`）中，如果先做了 `c0, c1, c2 = cam_verts[i0], cam_verts[i2], cam_verts[i1]` 反转、又沿用 `if cross_z >= -1e-6: continue` 剔除，就会把所有朝向镜头的正面屋顶/前壁全部剔除，仅渲染背面内壁（导致顶面命中背光 `u=0` 黑化发暗，误导调色板调亮）。在先反转 `[i0, i2, i1]` 的 Python 光栅器里，正面三角形满足 `cross_z > 0`，须写为 **`if cross_z <= 1e-6: continue`**。
- **标准解法 (`ZedRV v1.3.1`)**：见 [`RvParkedEnclosure.cs`](../mods/ZedRV/src/RvParkedEnclosure.cs)、[`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs)、`build_rv_3d_blueprint.py` 与 `build_aligned_parked_sprites.py`。

### 15.49 `BuiltIn` 武器绑定多段 `fillingClip` + 高冲击换弹音致「连珠炮换弹」、`templateId=400` 回填 `fillingClip` 与闭合白孔去背陷阱 (`ZedArsenal v2.0.0`, 实测反馈 · 2026-11-22)
- **实证来源**：排查《废土重工》联动高斯狙/脉冲激光/高压强酸枪原本出现「换弹飞快且音效听起来像开枪」以及重绘枪械贴图像素化时的实测经验。
- **三大核心机制与避坑规范**：
  1. **有独立弹匣概念的科幻武器切勿滥用 `FeedingType.BuiltIn` + `fillingClip`**：原版 `BuiltIn`（类似霰弹枪逐发填装）会高频触发 `fillingClip` 而跳过完整慢速拔插弹匣流程；若误把自带瞬间起音或高能爆冲的音频赋给 `fillingClip` / `reloadClip`，进游戏一按 `R` 就会快速“嗒嗒嗒”像连续开枪一样瞬间补满。应改用 `FeedingType.Magazine` + 专属 `ItemAttr_Magazine` + `magFit = 1 (PrimaryOnly)` + 双向 `FilterMagazineCompatibility`，并将换弹音效刻意设计为**低爆发机械摩擦/卡榫/泄压嘶声与柔缓就绪嗡鸣**。
  2. **运行期按 `templateId` 补齐缺失字段会悄悄回填原版枪的 `fillingClip`**：如 `PolishPhase2Items` 从 `templateId == 400 (M870)` 执行 `if (string.IsNullOrEmpty(rw.fillingClip)) rw.fillingClip = tpl.fillingClip;` 时，若我们新建的是“使用弹匣 (`Magazine`)、故意留空 `fillingClip = ""`”的强酸喷射器等武器，模板 M870 的单发填弹声会在运行期被回填复活。所有改切为 `FeedingType.Magazine` 的自定义武器必须在运行期强覆盖分支里显式置空 **`rw.fillingClip = "";`**。
  3. **像素武器外轮廓洪泛去背（Flood-Fill）必留闭合孔洞白块**：高清 AI 概念图转 1× 游戏像素图时，若只从外边界洪泛清除纯白背景，枪身封闭孔洞内部（如骨架狙击托三角形减重孔、双导轨镂空缝、顶部提把孔、下挂金属半圆抱箍内腔、扳机护圈孔）的纯白背景会全部原样残留在贴图里形成刺眼白块。正确流程是在去背阶段做全图连通域分析：只要是低饱和高亮中性白域且连通面积大于高光点阈值（如 `>= 25` 高清像素，同时保留微小的温暖米黄压力表盘面等低阈值或暖色细节），无论是否接触画布外边缘一律扣除透明。
- **标准解法 (`ZedArsenal v2.0.0`)**：见 [`ArsenalCustomWeapons.cs`](../mods/ZedArsenal/src/ArsenalCustomWeapons.cs)、[`ArsenalAmmoAndMagazines.cs`](../mods/ZedArsenal/src/ArsenalAmmoAndMagazines.cs) 与 [`ArsenalIndustryBridge.cs`](../mods/ZedArsenal/src/ArsenalIndustryBridge.cs)。

### 15.50 `CharacterData.IsHostileCamp` 白名单取反陷阱、`CharacterFactionMarker.LateUpdate` 内联 `Classify()` 致三角标染红与 NPC 头顶气泡 `ShowDialogueBubble` 清理规范 (`ZedNemesis v0.4.0`, `GameAssembly.dll` 反汇编实证 · 2026-11-22)
- **实证来源**：排查《反机甲多阵营强敌军团》平时中立钢铁秩序头顶原版三角标显红并改接原版气泡聊天框期间，通过 `LibCpp2IL + Iced` 反汇编 `CharacterData.IsHostileCamp` (`0x181065310`)、`BasicCharacterController.IsHostileCamp` (`0x180C55C60`)、`CharacterFactionMarker.Classify` (`0x18103C130`)、`CharacterFactionMarker.LateUpdate` (`0x18103CF50`) 与 `BasicCharacterController.ShowDialogueBubble` / `DialogueBubbleUI.Init` (`0x180C68F10`, `0x1813214F0`) 所获一手依据。
- **三大核心实战铁律**：
  1. **原版 `IsHostileCamp` 是“非友即敌”的白名单取反逻辑**：`CharacterData.IsHostileCamp(int camp)` 仅放行 `2 / 10 / 12 / 22`（`lea eax, [rcx-2]; test eax, 0xFFFFFFF5; cmp ecx, 4; cmp ecx, 0x16`），任何自定义中立阵营 ID（如钢铁秩序 `7101`、黑曜雇佣兵 `7102`）只要不在 Postfix 显式拉回 `false`（按通缉/敌意实时判断），原版 `CharacterFactionMarker`、小地图、`DeployableItem_Turret`、`CombatDrone`、`PetCharacterController` 与 `NetSleepVote` 全会将其视为红名敌对目标。
  2. **`CharacterFactionMarker.LateUpdate()` 将 `Classify()` 内联展开，单 Hook `Classify` 无法实时改色**：`LateUpdate` 默认每 `31..62` 帧周期刷新且内部直接内联执行 `IsHostileCamp` 分支并驱动 `SpriteRenderer.color`。做动态外交实时变色阵营（中立 `Neutral=2` 灰三角 <-> 敌对 `Hostile=3` 红三角）必须同时 Postfix Hook `CharacterFactionMarker.Classify()`（前 6 字节 `push rbx; sub rsp, 20h` 安全）与 `CharacterFactionMarker.LateUpdate()`（前 10 字节 `mov [rsp+18h],rbx; push rdi; sub rsp, 50h` 安全），在 `LateUpdate` Postfix 同步修正 `m_kind`、`m_appliedKind` 与 `m_sr.color`。
  3. **原版 `BasicCharacterController.ShowDialogueBubble(string, float)` 可直接驱动 AI 角色状态气泡，死亡须清理残余 UI**：`ShowDialogueBubble` 自动在 `GameController.instance.mainCanvas` 底层加载并复用 `dialogueBubbleUI`、调用 `UIFontPolicy.Apply` 适配中文，并在超过 `Time.unscaledTime` 时限后自动销毁；但若角色被瞬间击杀销毁或触发异常清理，须在死亡清理路径主动判空销毁 `host.dialogueBubbleUI?.gameObject` 并置空引用，同时在发言侧叠加全局、小队与单兵三层冷却防刷屏。
- **标准解法 (`ZedNemesis v0.4.0`)**：见 [`ZedNemesisPlugin.cs`](../mods/ZedNemesis/src/ZedNemesisPlugin.cs#L341-L407)、[`NemesisFactionDiplomacy.cs`](../mods/ZedNemesis/src/NemesisFactionDiplomacy.cs#L183-L276) 与 [`NemesisHumanUnit.cs`](../mods/ZedNemesis/src/NemesisHumanUnit.cs#L100-L152)。

### 15.51 动态挂载 `VehicleAutopilot` 的 `autopilotCached` 假空缓存陷阱、`HasPackPower` 燃油自动点火盲区与多人上车 7 字节跳转桩禁 Hook 规范 (`ZedRV v1.3.2`, `GameAssembly.dll` 反汇编实证 · 2026-11-22)
- **实证来源**：为《房车与移动小家》接入与原版自动车一致的驾驶座原生自动驾驶以及联机防盗锁门阻断时，通过 `LibCpp2IL + Iced` 反汇编 `BasicVehicle.get_autopilot` (`0x180B107A0`)、`VehicleAutopilot.EnsureEngine` (`0x180AF1D50`)、`VehicleAutopilot.MotorTopSpeed` (`0x180AF2CA0`)、`BasicVehicle.HasPackPower` (`0x180B013F0`)、`DrivingPanel.RefreshAutopilotDisplay` (`0x18092A0A0`)、`DrivingPanel.AutopilotButtonOnClick` (`0x180926110`)、`BasicVehicle.PlayerRequestDriverSeat` / `PlayerRequestPassengerSeat` 及 `ZedZone.Net.NetVehicleSync.RequestSeat` (`0x180D78EA0`) / `OnHostReceiveSeatRequest` (`0x180D75750`) 所得一手依据。
- **三大核心实战铁律**：
  1. **`BasicVehicle.get_autopilot` 会永久缓存 `null` (`autopilotCached = true`)**：`get_autopilot` 先检查字段 `autopilotCached` (`[rbx+2F8h]`)；若任何原生或模组代码在 `AddComponent<VehicleAutopilot>()` 之前访问过一次 `vehicle.autopilot`（例如 `DrivingPanel` 或脚本状态探测），`autopilotCached` 就会被设为 `true` 且 `autopilotCache = null`，哪怕之后动态挂上组件也永远返回 `null`。正确挂载流程必须紧接 `AddComponent<VehicleAutopilot>()` 后显式写入 **`ap.vehicle = vehicle; ap.enabled = true; vehicle.autopilotCache = ap; vehicle.autopilotCached = true;`**。另外实证确认原版 `DrivingPanel` 完全仅靠 `get_autopilot != null` 判断显示自动驾驶按钮（并无固定 `vehicleId == 9` 限制），且 `VehicleAutopilot.MotorTopSpeed` 对非电动车默认返回 `cruiseHighway`（默认 `11.0f`）。
  2. **`VehicleAutopilot.EnsureEngine` 硬性调用只查电包的 `BasicVehicle.HasPackPower()`**：`EnsureEngine` (`+0x97`) 每次自动起步点火都会检查 `vehicle.HasPackPower()`，而原版实现只枚举电车电池包 (`Battery`)，导致没有电动车动力包但油箱有油的普通燃油载具（如房车）打开自动驾驶后无法自动打火起步。解决方案是在 `BasicVehicle.HasPackPower` 挂 Postfix：当 `!__result` 且为目标非电载具时，校核车身耐久 `> 0`、油箱余油 `> 0.01f`、发动机零件 `hp > 0` 与起动电瓶 `CanStartEngine()`，条件满足则补签 `__result = true`。
  3. **禁 Hook 7 字节跳转桩 `PlayerRequestDriverSeat` / `PlayerRequestPassengerSeat`，联机上车锁门须拦 `NetVehicleSync.RequestSeat` + `OnHostReceiveSeatRequest`**：`PlayerRequestDriverSeat` 与 `PlayerRequestPassengerSeat` 的前 7 字节即直接无条件跳入 `NetVehicleSync.RequestSeat`（Stage-3 二进制门禁会拒收）；正确做法是在单机/世界交互入口拦截 `BasicVehicle.PlayerGetInVehicle` / `PlayerSearchVehicle` / `PlayerInspectVehicle` / `PlayerSprayPaintVehicle` + `HumanCharacterController.GetInVehicle`，并在联机链路拦截 **`NetVehicleSync.RequestSeat`** 与主机权威校验 **`NetVehicleSync.OnHostReceiveSeatRequest`**——且主机校验必须严格加上 **`if (msg == null || !msg.enter) return true;`**，严禁误拦下车请求 (`enter == false`) 把玩家困死在别人刚锁上的车里。
- **标准解法 (`ZedRV v1.3.2`)**：见 [`RvSecuritySystem.cs`](../mods/ZedRV/src/RvSecuritySystem.cs)、[`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs) 与 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs)。

### 15.52 `TerrainObjectData.direction` 非连续顺时针枚举、`GetPlaceCheckBox` 乘半碰撞、`ChunkData.Add/RemoveTerrainObjectData` 零脏标与退回主菜单保存链 (`ZedRV v1.3.3`, `GameAssembly.dll` 反汇编实证 · 2026-11-22)
- **实证来源**：排查《房车与移动小家》换向展开时家具错位以及退游重进家具消失/收车留原地的实机缺陷期间，通过 `LibCpp2IL + Iced` 反汇编 `TerrainObject.GetPlaceCheckBox` (`0x1805C53E0`)、`TerrainObject.GetNextDirection` (`0x1805C53A0`)、`TerrainObject_Furniture_Chair.SitOnChair` (`0x18062EEA0`)、`ChunkData.AddTerrainObjectData` (`0x18052DCD0`)、`ChunkData.RemoveTerrainObjectData` (`0x180538CA0`)、`MapController.WorldToChunkLocal` (`0x1812F3330`) 与 `InGameController.ReturnToMainMenuWithSaveCoroutine` / `SaveWorldThenGameCoroutine` (`0x181318390`, `0x181230630`) 所得一手依据。
- **三大核心实战铁律**：
  1. **原版家具 `direction` 枚举是 `0=南, 1=北, 2=东, 3=西`（顺时针循环 `0→3→1→2→0`）**：不可直觉假定 `(d + 1) % 4` 是 90° 旋转！`GetPlaceCheckBox` 对 `direction == 2 || direction == 3` 交换宽高、`0/1` 不换；`GetNextDirection(dir, 4)` 按 `0 → 3 → 1 → 2 → 0` 顺时针步进；`SitOnChair` 证实 `dir=3` 向左(-right) 且水平翻转（朝西）、`dir=1` 朝上（朝北）。跨 90° / 水平镜像映射必须查固定置换表（如顺时针 `East->South`: `{3,2,0,1}`，逆时针 `East->North`: `{2,3,1,0}`，东西镜像: `{0,1,3,2}`），并对 2 方向与单方向物体分别处理；同时 2.5D 透视建筑不同朝向地板宽高比不对称时应采用“分舱区语义轴归一化坐标”而非刚体绕心硬旋转。
  2. **`GetPlaceCheckBox` 返回的 `boxSize` 实为完整放置框 (`attr.colliderSize * 0.5f`)**：`TerrainObject.GetPlaceCheckBox` 仅将 `attr.colliderSize * 0.5f`（并仅在 `dir == 2 || dir == 3` 时交换 XY）作为 `checkSize` 返回，因此**半尺寸（half-extents）**等于 `checkSize * 0.5f`（即 `attr.colliderSize * 0.25f`）。直接把 `attr.colliderSize * 0.5f` 当半尺寸传入夹紧算法会误放大 2 倍并缺失方向宽高互换，导致靠墙家具被狠推偏离。
  3. **`AddTerrainObjectData`/`RemoveTerrainObjectData` 均不设置 `pendingSaveFlag = true`，且退回主菜单保存优先走 `SaveWorldThenGameCoroutine`**：`ChunkData.AddTerrainObjectData` 与 `RemoveTerrainObjectData` 只改内存 `terrainObjectList`/`terrainObjectArray`，根本不置 `pendingSaveFlag = true`；此外“保存并返回主菜单”调用 `AutoSaveImmediately → SaveWorldThenGameCoroutine` 写盘而非 `SaveCurrentGameData`（同步或自动存盘同理直调 `SaveWorldThenGameCoroutine`）。任何脚本化新增、移动或清理区块物体的模组，必须：在修改区块数据后立即强设所有相关引用 `ChunkData.pendingSaveFlag = true`，并额外挂钩 `InGameController.SaveWorldThenGameCoroutine` Prefix (`ICF_count=1` 且前 26B 干净) 做写盘前快照/标脏，收车或批量扫描时须 `FindObjectsOfType<TerrainObject>(true)`（含休眠）与 `ChunkData.terrainObjectList`（含异步待实例化对象）双通道去重合并。
  4. **`ShortcutUI.OnClick(0)` 与 `ShortcutUI.OnPointerClick(1)` 被 MSVC ICF 折叠，应改 Hook `ShortcutPanel.SelectShotcut(ShortcutUI)`**：在当前 `GameAssembly.dll` 中，`ShortcutUI.OnClick(0)` 与 `ShortcutUI.OnPointerClick(1)` 共用同一函数体 VA `0x180AD8C50`（仅调用 `ShortcutPanel.get_instance()` 后尾跳 `0x180AD7760`），会触发 Stage-3 `ICF shared stub (x2)`；唯一尾调目标为 **`ShortcutPanel.SelectShotcut(ShortcutUI)`**（注意官方拼写少 `r` 为 `SelectShotcut`，VA=`0x180AD7760` 实测 `ICF=1` 且前 23 字节线性安全，另含 `int` 重载故 `[HarmonyPatch]` 必须显式传入 `new Type[] { typeof(ShortcutUI) }`）。
- **标准解法 (`ZedRV v1.3.3`)**：见 [`RvStatePersistence.cs`](../mods/ZedRV/src/RvStatePersistence.cs)、[`RvParkedEnclosure.cs`](../mods/ZedRV/src/RvParkedEnclosure.cs)、[`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs) 与 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs#L279-L295)。

### 15.53 `ChangeGunPart` 自动向玩家退件、`TryAutoDetachIncompatibleUnderbarrel` 未判持有者、NPC 误弹矿树提示与 `HumanCharacterController.OnHit` 双重护甲叠减 (`ZedNemesis v0.4.0` / `ZedArsenal v2.0.0` / `ZedIndustry`, `GameAssembly.dll` 反汇编实证 · 2026-11-23)
- **实证来源**：排查“走着走着莫名获得枪械配件”、“钢铁秩序开火打树/矿弹重工换工具提示”与“M240B/PKM 打钢铁秩序过肉不死”期间，通过 `LibCpp2IL + Iced` 反汇编 `ItemAttr_RangedWeapon.ChangeGunPart` (`0x181502A40`)、`ItemAttr_RangedWeapon.SwapMagazineIntoWeapon` (`0x181505D50`)、`HumanCharacterController.OnHit` (`0x180FFA6B0`)、`HumanCharacterController.RefreshEquipmentGains` (`0x1810042B0`)、`ExoskeletonEquipment.TryBlock` (`0x1811092E0`)、`BasicCharacterController.OnHit` (`0x180D8D210`) 与 `BasicRangedWeapon.Fire_Cartridge` (`0x181569350`) 所获一手依据。
- **四大核心实战铁律**：
  1. **严禁为 NPC/AI 武器调用原生 `ItemAttr_RangedWeapon.ChangeGunPart(partItem, slot, gun)`**：原生 `ChangeGunPart` 会调用 `ReturnEquippedGunPart` 将武器生成时自带的原有配件直接塞入**本地玩家背包**（`AddItemToCharacter`/`DropItem`），并触发换件音效与尝试从玩家背包扣除 `partItem`。为 NPC 预设枪口/瞄具/枪托必须改为先调用 `ItemManager.EnsureRangedWeaponProperties(gun)` 确保长度 ≥ 14，再直接写入 `gun.properties[8/9]`（枪管 ID/耐久）、`[10/11]`（瞄具）、`[12/13]`（枪托）；相对地，`SwapMagazineIntoWeapon` 仅修改 `gun.properties[1..3]` 并返回旧弹匣对象，可安全复用。
  2. **武器初始化自动卸除不兼容配件必须判断 `weapon.character` 是否为本地玩家**：在 `OnAfterInitWeaponAttrs(BasicRangedWeapon)` 等全局武器初始化回调中调用自动拆卸逻辑时，NPC/远区枪械也会触发；若不传入 `allowReturnToPlayer = (weapon.character?.Pointer == player?.Pointer)`，会将 NPC 枪械上的不兼容下挂隔空退回本地玩家背包或掉在玩家脚下。非玩家武器仅应执行属性字段静默清理（`ClearUnderbarrelOnWeapon`）。
  3. **地形受击拦截（防子弹砍树炸矿等）的交互 Toast 与日志必须按攻击源严格隔离本地玩家**：在 `BasicBullet.HitTerrainObject` / `BasicMeleeWeapon.OnMeleeAttackHitObject` 门控中，虽然需要保留非玩家 NPC 命中树/矿时的降伤与防掉落保护（防止交火顺带炸光森林矿脉），但必须在 Prefix 检核 `__instance.fireCharacter` / `__instance.character` 是否为 `GameController.instance.playerCharacter`（配合 `out bool __state` 与 `[ThreadStatic]` 深度计数配对收放），非玩家发起的子弹与近战命中严禁触发面向玩家的 `ShowToast`。
  4. **模组类人强敌自带 `FilterIncomingDamage` 时必须抵消 `HumanCharacterController.OnHit` `+0x6D8` 二次护甲除法并禁给普通精英套用原版外骨骼**：原生 `HumanCharacterController.OnHit` (`+0x6D8`) 会对传入的 `m_damage` 再次除以 `bodyPart.defenseFloat`（`= 1 + AggregateLayeredArmorPoints / 170`），若 NPC 穿戴满耐久高阶原版军甲甚至将 `10040` 外骨骼额外塞入 `eq.torseItemList`，叠加后会把已做过穿甲衰减与单发封顶的伤害再腰斩近一半，再加上无限次低血瞬回便成极难打死的子弹海绵。解法：在 `HumanCharacterController.OnHit` Prefix（标准 IL2CPP 位置参数 `ref float __0, Vector2 __1, Vector2 __2, CharacterBodyPart __3, ref bool __result`）对经 `FilterIncomingDamage` 结算的伤害回乘 `Mathf.Clamp(__3.defenseFloat, 1f, 3f)` 精确抵消原版二次除法，并仅保留终局 Boss 专属 `exoskeletonItemData`（不复用进 `torseItemList`）及限制 AI 战地自救次数上限。
- **标准解法 (`ZedNemesis v0.4.0` / `ZedArsenal v2.0.0` / `ZedIndustry`)**：见 [`NemesisFactionAndGear.cs`](../mods/ZedNemesis/src/NemesisFactionAndGear.cs#L1195-L1231)、[`ZedNemesisPlugin.cs`](../mods/ZedNemesis/src/ZedNemesisPlugin.cs#L927-L969)、[`NemesisHumanUnit.cs`](../mods/ZedNemesis/src/NemesisHumanUnit.cs#L625-L800)、[`ArsenalAttachmentsAndUnderbarrel.cs`](../mods/ZedArsenal/src/ArsenalAttachmentsAndUnderbarrel.cs#L1211-L1249)、[`ZedIndustryPlugin.cs`](../mods/ZedIndustry/src/ZedIndustryPlugin.cs#L823-L844) 与 [`IndustryHarvestOverhaul.cs`](../mods/ZedIndustry/src/IndustryHarvestOverhaul.cs#L115-L152)。

### 15.54 区块居中局部坐标 `[-48..47]` 与世界坐标集合混用陷阱、`BlockData` 中心原点与 2.5D 模块化防爆墙 4m 宏栅格正交化实践 (`ZedNemesis v0.4.0`, `GameAssembly.dll` 反汇编实证 · 2026-11-23)
- **实证来源**：重构钢铁秩序基地地面洁净化、禁草禁僵尸缓冲带及替换正交模块化防爆围墙期间，通过 `LibCpp2IL + Iced` 反汇编 `MapController.InChunkLocal` (`0x1812A8720`)、`MapController.RoadIndexToWorld` (`0x1812D59B0`)、`BuildingDataGenerator.GenerateBuildingData` (`0x1804DDD10`)、`BlockData.ContainsCoordinate` (`0x1806CE690`)、`TerrainGrassController.AddTerrainGrass` (`0x1805E2B60`)、`InGameController.CreateMonster` (`0x1812298A0`) 与 `DirectorController.IsValidSpawnAnchor` (`0x18121B610`) 所获一手依据。
- **四大核心实战铁律**：
  1. **区块原点在正中央而非左下角（`ChunkData` 内部集合世界坐标 vs 局部坐标严格分流）**：区块 `(cx, cy)`（默认 `cw=96, ch=96`）的世界几何中心是 `(cx * cw, cy * ch)`，左下角原点为 `(cx * cw - 48, cy * ch - 48)`，`localCoordinateX/Y` 有效范围是 **`[-48..47]`**；且 `ChunkData` **不存在** `chunkCoordinate` 属性，须用 `new Vector2Int(cd.coordinateX, cd.coordinateY)`。清理/写入分块数据时绝不可混用坐标帧：
     - **区块局部帧 `[-48..47]`**：`terrainObjectList`、`surfaceTileDataList`/`Dic`、`surfaceDecalTileDataList`/`Dic`（以及 `BuildingData` 的左下角坐标）；
     - **世界坐标帧**：`groundDecalList` (`posX/posY`)、`tileStatusList` (`coordinateX/Y`)、`vehicleDataList` (`coordinateX/Y`)、`groundItemdataList` (`position`) 与 `monsterDataList` (`CharacterData.positionX/Y`)；
     - **例外注意点**：`MapController.mainRoadTileIDAry` 网格基准 `baseGx0 = (originX + mapSizeX / 2) * cw` 本身已对应 `originX * cw - cw/2`（即左下角），勿叠加两次 `48m` 偏移。
  2. **`BlockData.coordinateX/Y` 是「分块居中局部坐标系下的建筑中心点」，而非左下角**：`BuildingDataGenerator.GenerateBuildingData` 内部计算 `BuildingData.coordinateX = block.coordinateX - blockWidth / 2`，`BlockData.ContainsCoordinate` 同样以 `[coordX - width/2, coordX + width/2)` 判定归属。将建筑左下角直接赋给 `BlockData` 会使建筑向西南偏移半个楼体宽并越界踩中相邻块。正确公式：`blk.coordinateX = (localLeftX - offX) + width / 2 - halfW`。
  3. **跨分块 8m 禁刷/永久禁草须结合静态网格扩展、原生钩子与运行时清扫**：草皮与刷怪坐标按世界格传入，`TerrainGrassController.AddTerrainGrass` (`VA=0x1805E2B60`)、`InGameController.CreateMonster` (`VA=0x1812298A0`) 与 `DirectorController.IsValidSpawnAnchor` (`VA=0x18121B610`) 前 6 字节均为纯压栈/寄存器保存无短跳，适合直接 Dobby Hook。但拦截 `CreateMonster` 时**务必先检查 `!SuppressNuclearMutationOnSpawn`**，避免意外截停模组自身或允许范围内的生成调用；对贴近分块边缘外的 `<= 8m` 缓冲带，须用世界坐标距外墙 Chebyshev 距离回查邻接站点。
  4. **2.5D 正交围墙不可单面贴图通用化，须拆 H/V 独立切图 + 去端帽无缝直脊 + 4m 宏格消锯齿**：2.5D 俯视角下水平前墙必须展现立体立面与警示条（如 `66x72` 重叠 1px 咬合柱身），而垂直侧墙须从高清竖版剥离南北端头帽只留纯连续直脊（如 `38x72` 纵跨 `y=3..70` 满 64px 间距无缝融合），交角以宽 `90°` 转角柱与大门双岗哨柱压盖接缝；布局上对正交院落掩码先做 `4x4` 宏栅格量化并强制直壁中段开洞，可 100% 根绝 1~2 格锯齿台阶与门柱贴角错位。
- **标准解法 (`ZedNemesis v0.4.0`)**：见 [`NemesisCitadelLayout.cs`](../mods/ZedNemesis/src/NemesisCitadelLayout.cs)、[`NemesisIronCitadel.cs`](../mods/ZedNemesis/src/NemesisIronCitadel.cs)、[`NemesisTacticalProps.cs`](../mods/ZedNemesis/src/NemesisTacticalProps.cs)、[`ZedNemesisPlugin.cs`](../mods/ZedNemesis/src/ZedNemesisPlugin.cs#L1527-L1566) 与 `build_iron_walls_from_hd.py`。

### 15.55 `MilitoryFactory`（`BuildingAttr 23` + `Sign_2` 捆绑巨型铁路/龙门吊/烟囱）污染、`StirlingGenerator (120)` 静态空 key 红字与 2.5D 竖墙高程错位陷阱 (`ZedNemesis v0.4.0`, `resources.assets` + `GameAssembly.dll` 实证 · 2026-11-23)
- **实证来源**：排查《天谴强敌》钢铁秩序前哨实测中"侧面竖墙连接不对且有隔断"与"基地凭空出现大铁轨、绿龙门吊、红白烟囱"以及 `LogOutput.log` 报错，通过检查 `-6_5.chunk`（Protobuf 解析 `Bld[2]/[5]` 命中 `attrId=23` 与 `Door_Factory=271`）、`resources.assets` / `sharedassets0.assets`（检索 `Sign_Factory_Railway` / `GantryCrane_0` / `industrialChimney_0` 与 `TerrainObjectAttr` 二进制记录）及 `LibCpp2IL + Iced` 反汇编 `TerrainObject.CreateProductionDataWithExistingId` (`0x1805C07E0`) 与 `BasicBuilding.<InitBuilding>d__97` 所得一手依据。
- **三大核心实战铁律**：
  1. **`ChunkType.MilitoryFactory` 下的 `BuildingAttr 23` 会通过 `BuildingData.signId` 连带生成巨型铁路/龙门吊/红白烟囱**：原版工厂建筑模板（`BuildingAttr.buildingAttrId == 23`，含 `Door_Factory=271`、`Lifter_Factory_Front=661`）自带 `signIds` 工业看板 Prefab，实例化 `BasicBuilding` 时会把跨整块厂区的 `Sign_Factory_Railway` 环形铁轨、`GantryCrane_0` 绿龙门吊与 `industrialChimney_0` 工业烟囱作为一个整体看板挂到基地楼旁（并不会单独出现在 `ChunkData.terrainObjectList` 中）。凡需要借用原版随机建筑造纯军营的模组，必须在选址与建筑模板筛选中剔除 `MilitoryFactory` / `EngineFactory` / `BuildingAttr 23`，并在 `GenerateNativeBuilding` 后强制置 **`bd.signId = -1;`** 及清扫 `bd.outsideTerrainObjectList` 内的 `85/358/255/270/661`。
  2. **原版 `ProductionObjectType` 无 `None` 枚举，`StirlingGenerator (120)` 等 `isProductionObject == true` 物件静态置入必崩 `AddProductionData`**：`Assembly-CSharp.dll` 中 `ProductionObjectType` 最小值即为 `StoneFurnace = 0`，是否进入 `ProductionManager` 注册流程由 **`attr.isProductionObject`** 决定。若静态放入 `id=120`（`StirlingGenerator`）却仅赋 `terrainObejctGUID` 而未配置 `productionDataId`，`TerrainObject.CreateProductionDataWithExistingId` (`+0x73`) 会读取 `null` 的 `productionDataId` 并触发 `ProductionManager.AddProductionData` `ArgumentNullException: key`。筛选纯装饰/可爆破静态电力目标必须强制判定 **`!attr.isProductionObject && attr.destructible`**（如 `469 HordeCampGenerator` / `629 I2ArmoryGenset` / `628 I2ArmoryTransformer` / `371 UtilityCabinet`）。
  3. **2.5D 侧面竖墙必须仅保留纯连续铁丝网中段并抬升子物体 `localPosition.y`**：高清竖墙立绘下半截若包含秃面灰板及端帽黑板（`>58%`），直接拉伸会让每 2m 墙体出现“车厢节段感”；且若 `pivotY=0.50` 竖墙保留在 `localY=0` 地面中心，其北沿无法够到北角柱钢帽下方（`cy + 1.30m`）而裂开白缝。应先将纯铁丝网核心段（`0.220..0.580`）按 `tile_h=64px` 周期自融合裁成 `38x82` 无黑边直脊，再保持 `BoxCollider2D` 与地面锚点不动、将 `Sprite` 子物体在完好/破损态抬升 **`+1.45m`**（1m 段 `localScale.y = 0.60f`，废墟态回落 `+0.15m`），方能在凸角、凹转角与侧门柱处实现无缝 2.5D 立体咬合。
- **标准解法 (`ZedNemesis v0.4.0` · `Citadel Rev 4`)**：见 `build_iron_walls_from_hd.py`、[`NemesisTacticalProps.cs`](../mods/ZedNemesis/src/NemesisTacticalProps.cs#L447-L535)、[`NemesisCitadelLayout.cs`](../mods/ZedNemesis/src/NemesisCitadelLayout.cs#L115-L135) 与 [`NemesisIronCitadel.cs`](../mods/ZedNemesis/src/NemesisIronCitadel.cs#L1276-L1845)。

### 15.56 `InteractManager.UpdateInteract` 对 `inSightInteractFlag == false` 仍强发 `SolidCast2D.Raycast` 并仅豁免 `IsChildOf` 兄弟/子节点陷阱 (`ZedRV v1.3.4`, `GameAssembly.dll` 反汇编实证 · 2026-11-23)
- **实证来源**：排查《房车与移动小家》“靠近车尾梯子不显示爬上车顶”实机问题期间，通过 `LibCpp2IL + Iced` 反汇编 `InteractManager.UpdateInteract` (`0x180995450`) 所获一手依据。
- **核心实战铁律**：
  1. **设置 `inSightInteractFlag = false` 并不能关闭交互视线射线检测**：`InteractManager.UpdateInteract` 虽然在 `+0x182E` 分支检查 `InteractObjectData.inSightInteractFlag`，但无论该字段是 `true` 还是 `false`，随后都在 **`+0x1AA8`** 强制从玩家中心向候选 `interactObject` 发射 `SolidCast2D.Raycast`。当射线命中任何实心障碍碰撞体，且仅当 **`hitCollider.transform.IsChildOf(interactGO.transform)`** 时才会跳过阻挡，否则直接吞掉该交互物使其在靠近时完全不弹出 `[F]` 提示卡。
  2. **多组件可步入载具/建筑的兄弟碰撞节点会截断同父级交互点**：当外墙、关门碰撞板与尾梯/终端/舱门各自作为兄弟节点挂在同一个载体根物体下（墙体并非交互 `GameObject` 的子节点）时，任何放在墙体像素内部、墙沿边线或关门门缝正中的交互锚点都会被自家外墙 `BoxCollider2D` 截断。
  3. **标准工程解法**：把尾梯（贴外墙 `4~6px` 外侧空气并沿墙宽动态对齐玩家方位 + 仅室外 `!_localPlayerInside` 启用）、壁挂终端（置于北墙地板内侧脚边 `5px` 纯空气而非画框原墙内）和关门舱门（按玩家处于门内外侧偏置 `5px` 纯空气）全部放在实心碰撞箱之外的纯空气区。
- **标准解法 (`ZedRV v1.3.4`)**：见 [`RvParkedEnclosure.cs`](../mods/ZedRV/src/RvParkedEnclosure.cs)。

### 15.57 `CharacterStatusData.fatigue` 正向语义、`GameController.weaponTestMode` 只读、`Fire_LiquidWeapon` ICF 空桩与 `MapPanel.IsMarkerWidget` 防误收弹窗 (`ZedDevToolkit v1.0.0`, `Mono.Cecil` + `LibCpp2IL` + `Iced` 实证 · 2026-11-23)
- **实证来源**：开发《废土测试调试台》(ZedDevToolkit) 期间，通过 `Mono.Cecil` 与 `LibCpp2IL + Iced` 审计 `Assembly-CSharp.dll` 与 `GameAssembly.dll`（含 70 个 Harmony 目标入口扫描）以及 Roslyn `0` 警告编译校验所得一手依据。
- **四大核心实战铁律**：
  1. **`CharacterStatusData.fatigue` 为正向满值语义而非负面累积量**：`maxFatigue` 代表精力充沛满值，原版 `CostFatigue` 向下扣减并钳位 `>= 0`。编写回满/锁满状态逻辑时必须赋值 `st.fatigue = st.maxFatigue`（切勿清 `0`）。
  2. **`GameController.weaponTestMode` 为只读 Getter、部分易误写字段细节**：`weaponTestMode` 无 Setter，直接改写会编译失败；实测 `get_weaponTestMode`（`VA=0x181218610, shares=1`，入口 `+0x0: push rbx; +0x2: sub rsp,20h; +0x6: cmp byte ptr [184A5E64Fh],0`）完全可安全 Harmony Postfix，配合 `[ThreadStatic]` 作用域计数可在本地玩家开火/装弹期间临时生效无限弹药与防卡弹。另实证 `HumanCharacterController.fogDamageFloat` 为 `static` 字段、`TerrainObjectData` 中建筑属性 ID 字段名为 `objectAttrId`（而非 `terrainObjectId`）。
  3. **`BasicRangedWeapon.Fire_LiquidWeapon()` 1901 处 ICF 共享空桩与 `TimeController.AddTime` 尾跳桩**：`Fire_LiquidWeapon()` 在 `GameAssembly.dll` 中被 MSVC ICF 折叠至 `VA=0x1803fcea0`（`shares=1901, ret6=True`），严禁挂钩；`TimeController.AddTime` 为 11 字节尾跳桩，加速/跳转时间应改钩真实执行体 `TimeController.AdvanceWorldTime(Single, Boolean)`。
  4. **`MapPanel` 无 `_instance` 静态字段且左键弹窗必须联动 `IsMarkerWidget`**：`MapPanel` 缺乏 `_instance`，需通过 `MapPanel.Init` / `MapPanel.OnDestroy` 追踪活跃窗口；在左键 `waypointPopup` / `addMarkerPopup` 或 `markerCard` 中动态注入自定义 uGUI 按钮（如「传送至此」）后，必须同步给 `MapPanel.IsMarkerWidget` 挂载 Postfix 返回 `true`，否则鼠标点击新增按钮会被 `OnPointerClick` 判作点击空白并立即收起弹窗。
- **标准解法 (`ZedDevToolkit v1.0.0`)**：见 [`DevStateAndCombatPatches.cs`](../mods/ZedDevToolkit/src/DevStateAndCombatPatches.cs)、[`DevMapTeleportPatches.cs`](../mods/ZedDevToolkit/src/DevMapTeleportPatches.cs) 与 [`DevBuildCraftWorldPatches.cs`](../mods/ZedDevToolkit/src/DevBuildCraftWorldPatches.cs)。

### 15.58 自爆无人机拦截命中与 `HitMarkerKind` 顶层枚举、人类 NPC 战术蹲姿控制与 `BasicMeleeWeapon` 伤害字段实证 (`ZedNemesis v0.4.0`, `Assembly-CSharp.dll` + `Iced` 实证 · 2026-11-23)
- **实证来源**：为《天谴强敌》接入敌方自爆无人机可被击落、飞手停步蹲姿遥控与阵亡自毁，以及《钢铁秩序》K9 战犬 (`ZombieController` 宿主中立化与基地定点训练) 时，通过 `Mono.Cecil`、`LibCpp2IL + Iced` 审计 `BasicMeleeWeapon`、`HitMarkerFX`、`HitMarkerKind`、`HumanCharacterController.HumanMeleeAttackExecute`、`CharacterFactionMarker` 与 `HumanCharacterController.NetSetAidVisual` 所得一手依据。
- **三大核心实战铁律**：
  1. **`HitMarkerKind` 为全局顶层枚举、`BasicMeleeWeapon` 伤害存储在 `weaponAttr.damage`**：调用原版准星命中反馈 `HitMarkerFX.Spawn(Vector2, HitMarkerKind)` 时，`HitMarkerKind` (`Crit = 0, Kill = 1`) 属于顶层全局符号，**并非** `HitMarkerFX` 的嵌套类；对挥刀命中无实体碰撞体的自定义空中无人机进行近战扇区判定时，`BasicMeleeWeapon` 并无 `damageFloat` 字段，须通过 `attacker.meleeWeapon?.weaponAttr?.damage` 读取基础近战伤害并结合 `HumanCharacterController.HumanMeleeAttackExecute(float)`（首 6 字节干净、`Danger=False`）进行扇区检测。
  2. **人类 NPC 战术蹲跪姿态操控 (`NetSetAidVisual(true)` + `stealthFlag` + `PauseGOAP`) 及退场复原链**：让原版 `HumanCharacterController` 进入类似玩家战地救护/潜行蹲姿时，同时设置 `host.stealthFlag = true; host.weaponHolsteredByAid = true; host.NetSetAidVisual(true);` 并 `agent.PauseGOAP()` + 速度归零；需注意 `NetSetAidVisual(true)` 内部会强制收枪、`NetSetAidVisual(false)` 会重置动画触发器，因此退出操控态必须先重置三项标志并依次调用 **`host.PullOutWeapon(); host.FinishEquipWeaponDraw();`** 与 `agent.ResumeGOAP()`；飞手在 `OnBeforeVanillaDeath`、眩晕打断及宿主 `OnDestroy` 均须全路径调用 `DestroyAllOwnedBy` 使名下无人机凌空自毁。
  3. **以 `ZombieController` 宿主制作中立/友军非人生物（军犬）须全链隔离丧尸 AI 并复用 `CharacterFactionMarker` 原版指标**：原生 `ZombieController` 缺乏 `GOAPAgent`，不会自动挂载 `CharacterFactionMarker` 且易被中立人类 GOAP 当成普通丧尸射击；构建中立/秩序军犬必须在自定义控制器行为分发入口率先分流（严禁落入搜寻玩家的 `ResolveMutantTarget`），在 `ShouldAllowGoapThreat` 对 `CampIronOrder` 军犬放行非强盗单位（如幸存者/和平雇佣兵），并利用公开的 **`CharacterFactionMarker.ResolveSprite() ?? BuildFallbackSprite()`**、**`s_material`**、**`petHeight`**、**`sortingLayer`/`sortingOrder`** 与 **`colHostile`/`colNeutral`** 自挂按世界宽度 (`0.30f / spr.bounds.size.x`) 归一化缩放的头顶阵营三角标。另在零 UnityEngine 依赖的纯布局文件（如 `NemesisCitadelLayout`）中，不得引入 `UnityEngine.Vector2`，应定义纯 C# 坐标结构（如 `LocalPoint2D`）保持离线测试兼容性。
- **标准解法 (`ZedNemesis v0.4.0`)**：见 [`NemesisCombatEffects.cs`](../mods/ZedNemesis/src/NemesisCombatEffects.cs)、[`NemesisHumanUnit.cs`](../mods/ZedNemesis/src/NemesisHumanUnit.cs)、[`NemesisUnitController.cs`](../mods/ZedNemesis/src/NemesisUnitController.cs)、[`NemesisFactionDiplomacy.cs`](../mods/ZedNemesis/src/NemesisFactionDiplomacy.cs) 与 [`NemesisCitadelLayout.cs`](../mods/ZedNemesis/src/NemesisCitadelLayout.cs)。

### 15.59 跨模组零依赖测试收口协议 (`GetDevToolkitActionSpecs` / `InvokeDevToolkitAction`) 与免 SDK Roslyn 版本属性注入 (`ZedDevToolkit v1.0.0`, 实证 · 2026-11-23)
- **实证来源**：将 `ZedArsenal`、`ZedIndustry`、`ZedNemesis`、`ZedRV`、`ZedTitanMech` 与 `ZedRoadFix` 的测试热键、作弊配置开关、角标及全图测试入口统一收口到《废土测试调试台》(ZedDevToolkit) 第 6 页签【模组测试】，以及在本机仅安装 `.NET Runtime`（无 `.NET SDK`）下为 `ZedArsenal` 补建免 SDK 构建脚本期间的工程实践。
- **核心架构与规范**：
  1. **跨程序集零耦合字符串契约（禁用跨 Mod DLL 硬引用与 `ValueTuple`）**：任何业务模组若需将内部发包、刷怪、刷车、切换涂装或打开专属领料面板的测试功能安全暴露给 `ZedDevToolkit`，严禁在自身保留独立 `KeyCode` 监听、屏幕角标或 `Config.Bind` 作弊开关；只需提供一个零依赖的公开静态类，暴露以下签名：
     - `public static string DevToolkitGroupName => "...";` / `DevToolkitGroupDesc => "...";` / `DevToolkitSortOrder => 10;`
     - `public static string[] GetDevToolkitActionSpecs()`（每项以 `|` 分隔：`"actionId|按钮标题|简短说明|closePanel(1或0)|style(normal/primary/accent/danger)"`）；
     - `public static void InvokeDevToolkitAction(string actionId)`。
  2. **运行时自动枚举与安全隔离**：`DevModTestHub` 通过 `AppDomain.CurrentDomain.GetAssemblies()` 扫描非系统/非引擎程序集，以 `try { asm.GetTypes(); } catch (ReflectionTypeLoadException ex) { types = ex.Types; }` 容错捕获，仅在进入游戏后执行反射调用并在 `closePanel=1` 时先安全收起调试台及屏蔽同帧世界输入；未安装 `ZedDevToolkit` 的正式发布环境中，各业务模组自身彻底无测试热键和作弊后门，发布免改代码。
  3. **免 SDK Roslyn 构建如何保真原有 `.csproj` 程序集版本**：在本机无 `.NET SDK`（`dotnet build` 报 `No SDKs were found`）但原本仅有 `.csproj`（无 `.ps1`）的模组（如 `ZedArsenal`）中，使用 `pwsh.exe` 内置 `Microsoft.CodeAnalysis.CSharp` 编译时应额外解析一段包含 `[assembly: System.Reflection.AssemblyVersion("...")]` 与 `AssemblyFileVersion(...)` 的合成语法树，并用 `WithSpecificDiagnosticOptions` 抑制 `CS0436`/`CS1701`/`CS1702` 对齐 `Directory.Build.props`，再接 `Mono.Cecil` + `LibCpp2IL + Iced` 门禁。
- **标准解法**：见 [`DevModTestHub.cs`](../mods/ZedDevToolkit/src/DevModTestHub.cs)、[`DevToolkitPanelUI.cs`](../mods/ZedDevToolkit/src/DevToolkitPanelUI.cs)、[`build_zed_arsenal.ps1`](../mods/ZedArsenal/src/build_zed_arsenal.ps1) 与各模组 `*DevBridge.cs`。

### 15.60 自制 2.5D 可步入军事建筑替代 `BasicBuilding` 的非对称屋顶防压墙与 Interop 类型核实 (`ZedNemesis v0.4.0`, `Mono.Cecil` + `NemesisCitadelLayout` 40 种子实证 · 2026-11-23)
- **实证来源**：在《天谴强敌》第 1 期将钢铁秩序园区全量替换为 6 种全自制 2.5D 可步入建筑时，通过 `Mono.Cecil` 扫描 `UnityEngine.CoreModule` / `Assembly-CSharp` 以及 40 种子内存 Roslyn 布局压测所得一手依据。
- **三大核心实战铁律**：
  1. **固定长宽自制 2.5D 建筑必须采用非对称北延保护核 (`BuildingClearanceMask`) 防围墙压屋顶**：由于 2.5D 建筑屋顶贴图需在北碰撞墙之外再向北视觉挑高 `RoofNorthExtra = 2~3` 格（而轮廓围墙会紧贴 `YardMask` 最外沿格生成），若只对建筑占地做等距外扩极易造成围墙横穿北檐或紧贴后墙。必须对占地东西南扩 `4` 格、北扩 `Max(6, RoofNorthExtra + 4)` 格构筑 `BuildingClearanceMask`，并在写入 `YardMask` 时附带 1 格安全外环，同时在宏栅格量化与直墙修剪中全程锁定保护核；实测 40 个随机 `1×1`/`2×2` 种子实现围墙距建筑东西南 `>= 5` 格、北 `>= 7` 格且零压墙。
  2. **`ItemManager.itemAttrDic` ID 取值与自建系统类名/字段校验**：遍历 `ItemManager.instance.itemAttrDic` 查找安全家具战利品时，`ItemAttr` 并无小写 `id` 属性，须直接读取字典键 **`kv.Key`**（并强校验 `> 0` 避开木材 `0`）；另在跨类遍历驻军/战犬触发建筑感应门时，`NemesisHumanUnit` 阵营位于 **`hu.Def.Faction`**，而继承 `MonoBehaviour` 的 `NemesisUnitController` 本体即挂载在宿主物体上，位置直接取 **`u.transform.position`**（非 `_host`）。
  3. **`SortingGroup` 与 `CircleTransparencyHole` 原版穿透组合无需挂钩原版 `BasicBuilding`**：`UnityEngine.Rendering.SortingGroup` 直接内置于 `UnityEngine.CoreModule.dll`；将 `Floor`（`order=-20`）、南墙+门组（`SortingGroup` 锚定南墙脚线）、屋顶组（`SortingGroup` + 进屋平滑 `alpha -> 0`）与 `GameController.foregroundTransparentMaterial` + `CircleTransparencyHole.SetHole` 组合后，即可在零调用 `GenerateNativeBuilding` / `BasicBuilding` 的前提下完整复刻原生 2.5D 穿插与屋北透视，且兼容 `MapController.GenerateMapTexture`（前置判 `tex.isReadable`）重绘大地图建筑轮廓。
- **标准解法 (`ZedNemesis v0.4.0` · `Citadel Rev 5`)**：见 [`NemesisCitadelLayout.cs`](../mods/ZedNemesis/src/NemesisCitadelLayout.cs)、[`NemesisCitadelBuildings.cs`](../mods/ZedNemesis/src/NemesisCitadelBuildings.cs) 与 [`NemesisIronCitadel.cs`](../mods/ZedNemesis/src/NemesisIronCitadel.cs)。

### 15.61 模块化 2.5D 合图、`ItemFeature_Battery` 静态签名、`CharacterStatusData` 满值方向与耐久上限实证 (`ZedNemesis v0.4.0` · `Citadel Rev 6`, `Mono.Cecil` + Interop 全扫实证 · 2026-11-23)
- **实证来源**：在《天谴强敌》开发模块化随机建筑合图与 9 大可交互室内军事设备时，核查 `Assembly-CSharp.dll` 与 `UnityEngine.CoreModule.dll` 导出元数据及对照现网模组源码所得一手依据。
- **核心实战铁律**：
  1. **`ItemFeature_Battery.GetChargeFraction` 与 `ChargeBattery` 为静态方法，而 `batteryCapacityFloat` 为实例属性**：不可在 `ItemFeature_Battery` 实例 `bat` 上调用 `bat.ChargeBattery(item, wh)`（直接报 `CS0176` 编译错误）；必须先用 `attr.GetItemFeatureByFeatureType(ItemFeatureType.Battery)?.TryCast<ItemFeature_Battery>()` 判空并读取容量 `bat.batteryCapacityFloat`，随后使用静态调用 **`ItemFeature_Battery.GetChargeFraction(item)`** 与 **`ItemFeature_Battery.ChargeBattery(item, wh)`**（`ItemFeatureType.Battery = 10`）。
  2. **`CharacterStatusData` 全状态量统一「正向满值」（Max 即健康饱满）与耐久上限常数**：`hp -> maxhp`、`energy -> maxEnergy`、`fatigue -> maxFatigue`、`hunger -> maxHunger`、`thirst -> maxThirst`、`bloodVolume -> CharacterStatusData.maxBloodVolume`、`casEnergy` 可补充至 `100f`（切忌把 `fatigue` / `hunger` / `thirst` 误作“压力/饥饿累加值”而清 `0`）；武器耐久满值为静态属性 **`InventoryData.MAX_ITEM_DURABILITY`**（兜底 `100f`），载具部件损坏度字段为 `VehiclePartData.durability`（满值 `100f`）与 `hp`/`maxhp`。
  3. **IL2CPP 下动态拼合模块化 2.5D 建筑应使用托管 `Color32[]` + `GetPixels32()` / `SetPixels32()` 缓存合并为单套精灵**：先在初始化时调用 `tex.GetPixels32()` 拷贝为托管 `Color32[]` 缓存；拼装新尺寸建筑时纯在托管数组完成全层像素块拷贝（统一 bottom-up Unity 坐标、清理顶部左角 `2×2` 像素并保持二进制 Alpha），最后仅调用一次 **`tex.SetPixels32((Il2CppStructArray<Color32>)px)` + `Apply(false, false)`** 生成固定大小 5 图层精灵集并缓存，零运行时 DrawCall 膨胀且原生 `CircleTransparencyHole` 与屋顶淡出全通用。
- **标准解法 (`ZedNemesis v0.4.0` · `Citadel Rev 6`)**：见 [`NemesisAssets.cs`](../mods/ZedNemesis/src/NemesisAssets.cs) 与 [`NemesisInteriorDevices.cs`](../mods/ZedNemesis/src/NemesisInteriorDevices.cs)。

### 15.62 原生搜刮容器持久化、IL2CPP 静态成员误判、家具 `[R]` 防抢换弹转向与展示架图层同步 (`ZedNemesis v0.4.0`, 实证 · 2026-11-23)
- **实证来源**：在《天谴强敌》第 1.6 期实现全部室内家具四向旋转、14 类室内容器原生 `[F]` 搜刮与世界级持久化、以及 4 类空置展示架实时渲染 `InventoryData.itemList` 道具期间踩中并验证的引擎与 Interop 规律。
- **三大核心实战铁律**：
  1. **`LootInventoryPanel.CurrentOpenInventoryData` 与 `ItemDecalData.builtinPrefix` 均为 IL2CPP 静态成员**：在挂载 Harmony 钩子或持久化序列化逻辑时，绝不能通过面板或贴花实例访问这两个成员（编译器会直接报 `CS0176`）；必须通过类型名直接访问 **`LootInventoryPanel.CurrentOpenInventoryData`** 与 **`ItemDecalData.builtinPrefix`**。此外容器物品反序列化/保留时严禁把 `ItemId <= 0` 当空槽跳过——`ItemId == 0` 在原版中是合法物品（木材），必须连同 `properties`、`itemPropertyPairs`、`paintTextureDataID`、`decalDataList`、自定义名称、液体/气压与嵌套 `SubInventory` 完整保存，并在 `SerializeToUtf8Bytes` + `File.WriteAllBytes` 下直接写盘（避免残留 `.tmp` 垃圾文件）。
  2. **家具 `[R]` 随时转向必须复用 `GameConfigs.terrainObjectInteractKey2` 并开启双防抢换弹标志**：为 `[F]` 可搜刮箱柜或功能设备外挂次级转向按钮时，不要硬编码覆盖按键事件，应绑定 `GameConfigs.terrainObjectInteractKey2`（兜底 `"R"`）并同时启用 **`yieldToReload = true`** 与 **`yieldOnSharedKeycode = true`**，防止玩家在家具旁边按 `R` 换弹时被意外触发家具旋转；旋转时须同步切换四向贴图（`"" / "_n" / "_e" / "_w"`）、刷新 `BoxCollider2D` 旋转后宽高、保留设备特殊外观（如拉闸断电红灯）并保存朝向至 `world_plans\<planKey>_containers.json`。
  3. **自定义可掀顶建筑内展示架实时摆物须挂靠于各家具 `SortingGroup` 下并同步 `SyncLayers`**：枪架、甲架、储物格与机甲整备架上的动态物品 `SpriteRenderer` 必须以各家具自身的 **`SortingGroup`（`pr.Sg.transform`）** 为父节点并配置有序 `sortingOrder = 1 + i`（而非散落独立挂载到世界根下），才能在 `SyncLayers` 同步进屋掀顶与角色前后穿插遮挡时严格随架体一起显隐、不被屋顶或地砖错遮；同时配合 64 位 FNV-1a `ComputeInventoryFingerprint` 只在库存实质变化时重建子精灵，结合 `GetSpriteContentRect` 内容居中、长枪 90° 竖放规则以及北向背板遮挡（枪架/储物格朝北时隐藏背板内物品），做到零冗余重建且严格贴合原版展示手感和视角遮挡。
- **标准解法 (`ZedNemesis v0.4.0` · `Phase 1.6`)**：见 [`NemesisInteriorContainers.cs`](../mods/ZedNemesis/src/NemesisInteriorContainers.cs)、[`NemesisInteriorDevices.cs`](../mods/ZedNemesis/src/NemesisInteriorDevices.cs)、[`NemesisCitadelLayout.cs`](../mods/ZedNemesis/src/NemesisCitadelLayout.cs) 与 [`NemesisFactionAndGear.cs`](../mods/ZedNemesis/src/NemesisFactionAndGear.cs)。

### 15.63 四方向双层床睡姿枢轴补偿、`sleepTime` 天小数单位与外部角色穿插遮罩分层 (`ZedRV v1.3.5`, `GameAssembly.dll` 反汇编与 IL 实证 · 2026-11-23)
- **实证来源**：在《房车与移动小家》v1.3.5 实装四方向可旋转【紧凑双层上下铺 (`889912`)】期间，通过 `LibCpp2IL + Iced` 与 `Mono.Cecil` 审计 `HumanCharacterController.StartSleeping` (`0x181011400`)、`TimeController.StartSleeping`、`NetSleepVote`、`NetPlayerSync` 及精灵遮罩渲染排序所得一手依据。
- **核心实战铁律**：
  1. **脚底枢轴与原生 `HumanCharacterController.StartSleeping` 固定方向偏移**：`HumanCharacterController.StartSleeping` (`0x181011400`) 仅以角色脚底作锚点，并按内部 `sleepDirection` 开关固定追加偏移与旋转：`dir=2 -> eulerZ=90, pos+=(+0.7, +0.2)`；`dir=3 -> eulerZ=270, pos+=(-0.7, +0.2)`；`dir=0/1 -> pos+=(0, -0.3)`。直接把视觉铺位世界坐标传给 `StartSleeping` 会令角色明显偏出床外（尤以横向 `2/3` 为甚）；必须先做 `vanillaStartSleepPos = visualWorldPos - vanillaOffset` 预抵消，再在 Postfix 精准校正 `transform.position` 与 `eulerAngles`。
  2. **`TimeController.StartSleeping` 的 `sleepTime` 单位陷阱与静态成员边界**：`TimeController.StartSleeping(float sleepTime, ...)` 的首参单位是**游戏天的小数 (`hours / 24f`)** 而非小时数（天亮清晨 `06:00` 对应 `GameData.inGameTime` 小数部分 `0.25f`）。另实证 `TimeController.IsPlayerTooAwakeToSleep()`、`NetSleepVote.IsVoteOpen` 与 `NetSleepVote.HostBusy` 均为静态成员须以类型名调用；`NetPlayerSync.TryGetPlayerIdOf` 为实例方法须通过 `NetPlayerSync.instance` 调用。
  3. **五层三明治穿插遮罩必须仅在实睡/躺卧时临时禁用床父级 `SortingGroup`**：玩家 `behindFillSortingGroup` 与家具 `TerrainObject` 在各自层级竞争排序。若不临时关闭床本体 `m_sortingGroup.enabled = false`，父级 `SortingGroup` 会将床架与上下被窝合并打包，导致角色无法钻入“床架(`+0`) → 下铺玩家(`+1`) → 下被窝(`+2`) → 上铺玩家(`+3`) → 上被窝(`+4`)”的五层夹心排序；必须在有人实际占用（排除投票等待态 `IsPreClaim`）时临时禁用父级 `SortingGroup`，无人占用后立刻复原原始 `enabled` 与 `sortingOrder`。
  4. **联机双人同睡的 `-4.0f` 客机兜底与防抢铺预占状态机**：联机队友点击同意 `NetSleepVote` 若未走双层床入口（如默认打地铺传入 `sleepBodyTemperature <= -1f` 如 `-4.0f`），需在 `StartSleeping` Prefix 截获并按房主优先上铺、客机优先下铺自动分派同车或附近空铺且暖床修正为 `sleepBodyTemperature = +2.0f`。同时发起睡眠投票瞬间发送 `IsPreClaim` 预占（`stateFlag = 2`），在不误渲染空床被窝遮罩的前提下提前锁定提示与防抢铺，若 4 秒超时且 `!NetSleepVote.IsVoteOpen && !NetSleepVote.HostBusy` 则自动解锁释放；且 `TerrainObject.OnPlayerEnterRange` 若未见已有 `InteractObjectData` 应主动 `new InteractObjectData()` 并调用 `InteractManager.AddInteractObjectData` 补齐注册。
- **标准实现 (`ZedRV v1.3.5`)**：见 [`RvBunkBedSystem.cs`](../mods/ZedRV/src/RvBunkBedSystem.cs)。

### 15.64 基地静态箱柜 `productionObjectId` 空键红字、防爆墙/掩体破甲 `9.12×` 一枪碎、原版机甲全链路刷怪、建筑比例尺 `96px` 与 `BuildingOcc` Layer `27` AI 防穿墙规范 (`ZedNemesis v0.4.0` · `Citadel Rev 7`, `GameAssembly.dll` + `globalgamemanagers` + `Mono.Cecil` 实证 · 2026-11-23)
- **实证来源**：在《天谴强敌》实机反馈修复过程中，结合 `TagManager`（`globalgamemanagers`）、`Assembly-CSharp.dll` 元数据、`LibCpp2IL + Iced` 反汇编 `BasicBullet.HitTerrainObject` (`0x183B92AEC`) / `TerrainObject.OnHit` (`0x183B92BCC`)、`BasicBuilding..ctor` (`houseHeight = 3`)、原版贴图像素量测及 `122` 项 Harmony 二进制审计所得一手依据。
- **六大核心实战铁律**：
  1. **`TerrainObjectData.productionObjectId` 为 `null` 触发 `ProductionManager.AddProductionData ArgumentNullException`**：模组向分块 `terrainObjectList` 静态放置储物柜/金库箱时，若目标 `TerrainObjectAttr.isProductionObject == true` 而未赋非空 `productionObjectId`，游戏在区块绑定加载期会抛字典 `key=null` 异常；静态装配箱柜必须强制赋唯一非空字符串（如 `tod.productionObjectId = guid`）并对旧档执行 `RepairMissingProductionIds` 补全。
  2. **防爆围墙/掩体“一枪碎”双元凶（口径倍数落入 AM 陷阱 ＋ 兜底直射双倍叠加）**：反汇编实测原版 `BasicBullet.HitTerrainObject` 与 `TerrainObject.OnHit` 对建筑实体固定乘以 `0.20f` 基础伤。此前 `ComputeCaliberDamage` 将步枪/机枪按 `baseDmg >= 92f` 误归入 `AM` 档（`3.80×`）并在 `ApplyBulletDamageToProp` 对墙再乘 `2.40×`（高达 **`9.12×`**！），叠加 `TryInterceptEnemyFallbackRay` 对 `baseDamage * 2.2f` 的兜底结算，造成 `950~1250` HP 围墙一枪碎；必须严格划分口径档位（`AM >= 165f && speed >= 52f`），按原版 `0.05..0.55` 对齐防爆墙乘数并施以单发百分比封顶，同时将墙体/角柱/掩体/油桶基础血量拔高至原版之上（墙 `3,200/4,800`、柱 `4,800/6,800`、沙袋 `1,200`、哨塔 `2,200`、雷达 `2,600`、金库/机箱 `2,600/1,200`）。
  3. **钢铁秩序基地禁绝一切原版刷怪与机甲/Boss（不仅限于 `ZombieController`）**：`MechController`、`SpiderRobotController`、`FactoryMechController`、`GiantZombieController`、`HordeZombieController`、`CarrionBossController` 与 `HumanCharacterController_ExoBoss` 均不继承自 `ZombieController`，仅扫 `TryCast<ZombieController>()` 会放跑全部军事基地原版机甲！此外选取底板分块不得选用/保留 `ChunkType.MilitaryBase / Fortress / Armory / WeaponTestingGround`（改严选 `ChunkType.Field` 并强置 `cd.chunkType = ChunkType.Field`），并全链路拦截 `InGameController.CreateHumanNPC`、`BasicChunk.SpawnLocationBoss` / `TrySpawnTestingGroundSpiderRobot`、`ChunkData.InitMonsters`、`CharacterSpawner.SpawnImmediate`、`SecondIslandNukeGarrison.Attach`、`MilitaryBaseIsland2View.Attach`、`TerrainObject_BossArena.SpawnBoss`、`TerrainObject_MonsterTrigger.TriggerTrap` 与 `HordeZombieManager.CheckSpawnClearance`，配合按周期全敌对类清扫 `SweepAllVanillaHostilesInsideSite`（剔除外围中立 NPC，保留模组兵种与 K9）。
  4. **对齐原版 `BasicBuilding` 尺度与 2.5D 竖墙无断节/无门洞遮挡原则**：原版 `BasicBuilding..ctor` 默认 `houseHeight = 3`（前墙 `96px`、`Wall_Inside_Back_0 = 64px`、`Wall_Inside_Front_0 = 76px`、`Door_Out_0 = 96px`）。自制建筑应匹配该真实比例并用中间条带平铺避免图案拉伸；横向与纵向内隔墙须以 `ChooseSafeVerticalSplitX` 严避南侧大门区间，纵向 `mod_inner_wall_v`（`14px` 画布内包 `10px` 墙脊以保护 `tl2x2` 透明区不被咬出缺角）从南外墙或门上方暴露端（仅在 `segStart > 1 && visTop - segStart >= 2` 处挂 `mod_inner_wall_v_cap.png`）连续接至北壁顶线（绝不可把贴靠南墙的南段整体上移 `+1.75m` 而堵死 2 格横向门洞）。
  5. **AI、狙击红线与无人机物理/视线隔墙拦截须同步挂载 Layer `27` (`BuildingOcc`)**：`TagManager` 中原版视线阻挡不仅看 Layer `16` (`Building`) 与 Layer `22` (`Doors`)，更专设 **Layer `27` (`BuildingOcc`)**。自制建筑须给外墙、门（随开闭切换 `DoorOccCollider`）及室内隔墙双挂 `BuildingOcc` 碰撞体；`HasLineOfSight` 须收窄盲区至 `dist - 0.08f`；狙击红线与无人机信号线须走 `TraceSightWallHit` 截断或屏蔽，并禁止隔封闭建筑投放手雷/EMP；`NemesisKamikazeDrone` 必须执行 `Physics2D.CircleCastAll` 碰墙切线滑行绕门、受阻 `2.2s` 墙外爆破，并对其 AoE 伤害叠加 `HasLineOfSight` 校验。
  6. **空心结构家具去白底需在 HD 原图阶段配合“白名单区域护栏”**：在像素降采缩微之前先于 HD 裁片对受限白名单（行军床架/梯格、机甲零件架、食堂长桌凳下、折叠椅腿、枪械工作台脚架、调试台机械臂、监视器支架管道、手术台左架）清净内部闭合纯白纸孔及 1px 亮毛边，而显式绕过白医疗桌面 (`prop_med_triage`)、白色输液袋抽屉 (`prop_med_iv_cart`)、白色床垫枕头 (`prop_med_cot`)、灭火器白标签 (`prop_fire_safety`) 与桌面图纸 (`prop_officer_desk`)，方能实现彻底透底而零误伤细节。
- **标准实现 (`ZedNemesis v0.4.0` · `Citadel Rev 7`)**：见 `build_iron_walls_from_hd.py`、`build_iron_buildings_from_hd.py`、`build_iron_interiors_from_hd.py`、[`NemesisTacticalProps.cs`](../mods/ZedNemesis/src/NemesisTacticalProps.cs)、[`NemesisIronCitadel.cs`](../mods/ZedNemesis/src/NemesisIronCitadel.cs)、[`NemesisCitadelBuildings.cs`](../mods/ZedNemesis/src/NemesisCitadelBuildings.cs)、[`NemesisCombatEffects.cs`](../mods/ZedNemesis/src/NemesisCombatEffects.cs) 与 [`ZedNemesisPlugin.cs`](../mods/ZedNemesis/src/ZedNemesisPlugin.cs)。

### 15.65 原版枪械 `perk_gunDamageGain=1.0` 天然双倍白字、人类部位倍率晚于 `OnHit` Prefix、铁壁盾卫冲量单位错配、非感染体误吃灾变弱点补偿与跨模组穿甲封顶同步 (`ZedNemesis v0.4.0` + `ZedArsenal v2.0.0`, `GameAssembly.dll` 反汇编 + `resources.assets` 解析实证 · 2026-11-24)
- **实证来源**：在排查“RPK/PKM 打钢铁秩序正规军一枪一个、铁壁盾卫正面枪击第一发立刻破盾、部分人类敌人极脆而野生土匪却异常耐打”期间，通过 `LibCpp2IL + Iced` 逐指令反汇编 `CharacterData::RefreshAllPerkEffects` (`0x1810D1A90`)、`BasicRangedWeapon::InitWepaonAttrs` (`0x181571280`)、`BasicRangedWeapon::get_damage` (`0x18157E850`)、`BasicRangedWeapon::Fire_Cartridge` (`0x181569350`)、`BasicBullet::get_realDamage` (`0x181400BB0`)、`BasicBullet::HitCharacter` (`0x1813FD1D0`)、`BasicCharacterController::OnHit` (`0x180D8D210`) 与 `HumanCharacterController::OnHit` (`0x180FFA6B0`)，并结合 `resources.assets` 人类预制体组件解析与跨模组代码审计所得一手依据。
- **五大核心实战铁律**：
  1. **原版 `perk_gunDamageGain` 初始化为 `1.0f` 叠加 `1 + perk_gunDamageGain`，全游戏枪械真实白字天然起步 `×2.0`**：
     - `CharacterData::RefreshAllPerkEffects (+0x0268)` 将 `perk_gunDamageGain (+0x1EC)` 初始化为 `1.0f`（`3F800000h`），而非 `0f`；特质循环直接在此基础上叠加增益。随后 `BasicRangedWeapon::InitWepaonAttrs (+0x0A0B..+0x0A2E)` 执行 `weapon.damageFloat *= (1.0f + cd.perk_gunDamageGain)`，再连乘专精特质 `1.25x`（`HasCustomPerk(6112/6110/6111/6113)`）× 步枪技能系数 `skillProperty_RifleDamageFloat (+0x2A4)` 与词条伤害（`+0x0D05..+0x0D33`）。最终 `get_damage` 输出 `attr.damage * weapon.damageFloat * durabilityFactor`，`Fire_Cartridge` 乘 `Random(0.8, 1.2)`，`get_realDamage` 暴击再乘 `1.8f`。
     - 实测零词条零特质基线：`RPK (290)` 白字起步即 `580`（暴击爆头 **`1566`**）、`PKM (345)` 白字起步 `690`（暴击爆头 **`1863`**）、`HK416 (232)` 白字起步 `464`（含腐蚀词条 `1.2x` 为 `557`）。给强敌核定 `BaseHp` 与护甲减伤系数时**必须直接按 `×2.0` 起步真实出伤反推**，切忌误按面板原值推算导致血量虚低。
  2. **人类 `CharacterBodyPart.damageFloat` (`1.50 / 1.00 / 0.70`) 在 `BasicCharacterController.OnHit (+0x8EC)` 晚于 Harmony Prefix 生效，单发上限必须按最终扣血折算**：
     - 经 `resources.assets` 实测所有人类预制体（`Human` / `Looter` / `Survivor`）部位倍率：头部 (`Head` / `HeadSprite`, `bpId=0`) = **`1.50f`**、躯干 (`bpId=1`) = **`1.00f`**、四肢 (`bpId=2/3/4/5`) = **`0.70f`**。
     - `HumanCharacterController.OnHit` Prefix 修改的伤害变量将在后续进入 `BasicCharacterController.OnHit (+0x8EC)` 时再乘 `bodyPart.damageFloat`（同时 `+0x6D8` 会除以 `bodyPart.defenseFloat`）。若在 Prefix 内粗暴执行 `Mathf.Min(dmg, maxHP * 0.50f)`，打头后仍会被放大至 **`75%`**；若改在原处强压固定绝对上限，则打头与打腿扣同一点数导致爆头收益归零。
     - **标准解法 (`ApplyPostPartDamageCap`)**：在 `OnHumanHitPrefix` 提前读出 `partDmgFloat = (__3 != null && __3.damageFloat > 0.05f) ? __3.damageFloat : 1.0f`，在内部按 `actualDmg = prePartDamage * pMul` 对比分化阈值 `capRatio`（区分头部与非头部），超限则以 **`actualCap / pMul`** 折算传回（且位于抵消 `defenseFloat` 乘法之前）；若存在内部能源护盾吸收（如 `IronCommanderBoss._exoShieldHp`），须先将 `cappedPrePart * pMul` 记作等效破盾冲击再以 `overflowPostPart / pMul` 传回，确保打头享受到爆头破盾收益且溢伤不突破封顶。
  3. **`BasicBullet::HitCharacter` 传给 `OnDirectedHit` 的 `force.magnitude` 等于 `bullet.bulletForce`，盾卫破盾门槛切忌设为 `9.5f`**：
     - `BasicBullet::HitCharacter (+0x03DE..+0x03FB)` 直接以标量冲量 `bullet.bulletForce` 构造 `force` 向量（而非真实物理速度跌落值）；在 `ZedArsenal` 中 `.22 LR` 为 `20~30`、9mm 为 `42~58`、5.56 为 `85~115`、`RPK` 为 `155`、`PKM` 为 `215`、`M82A1` 为 `680`。
     - 将盾卫破盾条件误写为 `force.magnitude >= 9.5f` 会导致全游戏任何手枪/步枪正面打盾第一发瞬间触发【破盾硬直】并直接返回穿甲倍率结果（跳过格挡与封顶）。应将正面强破门槛拉高至 **`armorPenetration >= 4 || force.magnitude >= 340f`**（仅反器材重狙、轨道炮或重爆炸），并通过 `BasicExplosion.ExplodeEffect` Postfix 联动 `NemesisHumanUnit.ApplyExplosionGuardBreak` 确保手雷/油桶稳定震裂 4 秒，同时破盾当发伤害一样经过 `ApplyPostPartDamageCap`。
  4. **`GetWeakpointCataclysmComp()`（最高 `1.85x`）仅适用于吃 `CataclysmLevel.DamageTakenFloat` 减伤的非人类感染体，严禁乘给非感染人类**：
     - 原版 `BasicCharacterController.OnHit` 仅对 `IsCataclysmInfected`（`ZombieController` 感染体/异形）施加最高 60% 的灾变减伤（`0.40f`）；基于 `HumanCharacterController` 的非感染人类单元（`NemesisHumanUnit`）不受此减伤。在人类强敌的破盾、背击或弱点分支中误乘 `NemesisCombatEffects.GetWeakpointCataclysmComp()` 会在高灾变期白送最高 `1.85x`（叠加可达 `2.13x~2.87x`）异常倍率，必须仅保留于异形生物单位 (`NemesisUnitController`) 而从 `NemesisHumanUnit` 全部移除。
  5. **跨模组穿透词条「最多跨升 +1 档」零耦合同步与多目标穿透丢记录、以及 `VanillaHumanHpMultiplier` 倒挂避坑**：
     - 原 `ZedArsenal` 将 `effectiveAp = basePen + Math.Min(extraPen, 1)` 仅存于内部 `_bulletPenMap` 且在 `PushBulletHitContext` 首次命中即 `Remove`：一方面穿透第 1 个敌人后命中第 2 个敌人会丢失记录，另一方面 `ZedNemesis` 在 `OnDirectedHitPrefix` 读取原版 `bullet.penetrateTime` 会放行满 `+2` 穿透词条与「钨芯破甲」特技令普通 `AP=2` 步枪直达 `AP=4`。应在 `ArsenalArmorSystem` 放宽 `OnBulletInit` 对所有武器记账并延后至 `BasicBullet.DestroyBullet -> OnBulletDestroy` 再清理字典，对外暴露零依赖 `public static int GetActiveBulletEffectiveAp()` 供 `ZedNemesis` 缓存委托截断；同步将 `NemesisVoxelStyleEngine.VoxelStyleDef.HudIconSprite` 改为 `{ get; set; }` 以维持 Roslyn `0 warnings` 硬门禁；调低 `CfgVanillaHumanHpMultiplier`（如由旧值 `5.2` 调至 `2.2`）并取消 `AP < 4` 硬锁 `95f` 时须同步刷新已落盘的 `BepInEx\config\*.cfg`，避免旧配置文件继续锁死高倍率造成野生土匪比钢铁秩序正规军更硬的倒挂。
- **标准解法 (`ZedNemesis v0.4.0` + `ZedArsenal v2.0.0`)**：见 [`ArsenalArmorSystem.cs`](../mods/ZedArsenal/src/ArsenalArmorSystem.cs)、[`ZedArsenalPlugin.cs`](../mods/ZedArsenal/src/ZedArsenalPlugin.cs)、[`ZedNemesisPlugin.cs`](../mods/ZedNemesis/src/ZedNemesisPlugin.cs)、[`NemesisHumanUnit.cs`](../mods/ZedNemesis/src/NemesisHumanUnit.cs)、[`NemesisCatalog.cs`](../mods/ZedNemesis/src/NemesisCatalog.cs)、[`NemesisCombatEffects.cs`](../mods/ZedNemesis/src/NemesisCombatEffects.cs) 与 [`NemesisVoxelStyleEngine.cs`](../mods/ZedNemesis/src/NemesisVoxelStyleEngine.cs)。

### 15.66 定制真多层体素建筑闭区间体素规则、`VoxelMaterialAtlas` 动态扩展、`VoxelGrid.BindStorage/ExportTo` 共享指针自清零陷阱、2F 地面碰撞体分离、`BasicBullet.OnHit` 丢弹道与 `IsHostileCamp` Dobby 陷阱 (`ZedNemesis v0.5.0~v0.5.1` · `Citadel Rev 8~9`, `GameAssembly.dll` + `LibCpp2IL + Iced` 实证 · 2026-11-24)
- **实证来源**：在实装 5 栋定制体素真多层钢铁秩序要塞并排查“子弹打中沙袋/围墙后弹道消失”与“实机建筑全透明仅家具/门窗悬空”问题时，通过 `LibCpp2IL + Iced` 反汇编 `VoxelGrid::SetColumnRange` (`0x18070D170`)、`VoxelGrid::BindStorage` (`0x18070A730`)、`VoxelGrid::ExportTo` (`0x18070B350`)、`VoxelViewWindow::GetSummary` (`0x180896FA0`)、`VoxelStandLogic::MaxFeetVz` (`0x180891A90`)、`VoxelSurfaceAnchor::UseRoofSorting` (`0x180894630`) / `IsSameLevel` (`0x180893E20`)、`VoxelMaterialAtlas::SlotOf` (`0x18071C860`) / `CreateSharedMaterial` (`0x1807152F0`)、`VoxelMeshBuilder::BuildRow` (`0x180887fd0`) / `EmitQuad` (`0x18088A3A0`) 及 `BasicCharacterController::IsHostileCamp` (`0x180d87d70`) 所得一手依据。
- **六大核心实战铁律**：
  1. **截断 `BasicBullet.OnHit` 前置返 `false` 直接调用 `DestroyBullet()` 会吞掉末端弹道与命中火花**：
     - 模组 Prefix 拦截子弹击中自定义遮挡物（沙袋、围墙、防爆门、窗户、自爆无人机等）并跳过原版 `OnHit` 时，原版函数尾部的 `BulletTrailEffect(prevPos, hit.point)` 与 `EmitHitParticles(hit)` 不会执行，造成子弹在空中半途“直接消失”。
     - **标准解法 (`FinalizeBulletImpactVisuals`)**：必须在销毁子弹前先用原 `bullet.positionTemp`（或 `startPos`）作起点、`exactHitPt` 作终点强制调用 `bullet.BulletTrailEffect(prev2, exactHitPt)`，并将 `bullet.transform.position` 推进至落点、校正 `hit.point = exactHitPt` 后调用 `bullet.EmitHitParticles(adjHit)`，最后再调用 `DestroyBullet()`。
  2. **`VoxelMaterialAtlas` 扩展须保留原版 25 槽位原位并仅修改 `BuildRow` 网格 `uv1.z`（零坏档配方）**：
     - 严禁向 `ChunkData.voxelRunMaterials` 写入原版枚举之外的材质 ID（否则游戏读档反序列化或原版建造回收易崩）。标准做法是将定制体素依然写为合法原版材质（`Stone=2` / `Metal=3` / `Glass=4`），将高清 `128×128` 皮肤纵向追加在 `VoxelMaterialAtlas.s_atlas` 原版 25 槽位之后（如 `128×7680` 共 60 槽），并在 `EnsureAtlas` / `CreateSharedMaterial` Postfix 同步写入 `_MainTex` 与 `_AtlasSlots`，仅在 `VoxelMeshBuilder.BuildRow` Postfix 对自定义区域账本 (`_voxel_styles.json`) 原地改写 `uv1.z`（混合网格则按 `(0,2,1),(0,3,2)` 绕序与双线性插值沿着体素边精准拆分合批 Quad）。注册表箱尽量做 2D 最大矩形与 1D 连续边段合并，避免单建筑生成数百个 `2×2` 碎片。
  3. **`VoxelGrid.SetColumnRange` 为闭区间 `[zMin, zMax]` 且原生楼梯步进上限严格为 `1 VZ`**：
     - 反汇编实测 `VoxelStandLogic.MaxFeetVz(standVz) == standVz + 1`、`VoxelClimbRoute.CanStep` 同样校验 `sTo - sFrom <= 1`，`VoxelSurfaceAnchor.UseRoofSorting(vz) == (vz >= 6)`。因此 2F 楼板必须铺在 **`vz = 5..5`**（顶面站在 `standVz = 6`，即 `3.0m`，且为 1F 下方保留 `vz = 0..4` 共 `2.5m` 净空），5 级楼梯顶层 `vz = 0..4` 递增恰好形成 `0→1→2→3→4→5→6` 无卡顿阶梯；同时必须清挖楼梯本体上方 `step+1..10` 穿破 `vz=5` 楼板防止 `BodyBlocked` 撞头，打通 2F 闭室往露台/格栅天桥的门洞，对凹角外挂楼梯顶部缺失 `0.5m` 跨距处铺设接驳 `vz=5` 钢桥板。
  4. **2F 门窗、露台沙袋与家具必须严格执行「地面碰撞体 + 视觉节点垂直抬升 + 同层门禁 + 掀顶同步」**：
     - 《隔离区》2D 物理碰撞器与交互检测全在世界 XY 地平面执行（角色碰撞盒也在地上，高处依靠 `player.standVz` 决定高度）。因此 2F 家具（含展示架子物体）、门窗与露台沙袋的 `BoxCollider2D` 与 `InteractAnchor` 必须留在真实 `2D` 脚印 `(worldX, worldY)` 上，而将 `SortingGroup` 与精灵子节点垂直抬升 `+VoxelSurfaceAnchor.HeightToWorld(standVz)`（嵌入式 `32×48` 窗再加 `+0.5f` 窗台避开顶棚穿帮），切入 `VoxelSurfaceAnchor.roofSortingLayerName` + `+VoxelSurfaceAnchor.roofSortingOrderOffset (200)`；并在每帧用 `VoxelSurfaceAnchor.IsSameLevel(player.standVz, standVz)` 开关同层碰撞和交互（防 1F 隔空撞 2F 物/隔空开箱），用 `VoxelSurfaceAnchor.IsHiddenByRoofFade` 在 1F 室内掀顶时隐藏 2F 物品与屋顶件。
  5. **`BasicCharacterController.IsHostileCamp` 前 6 字节含 `je short -> int 3` 严禁 Dobby 挂钩 ＋ 机库 `18m` 前坪必须录入 `BuildingClearanceMask`**：
     - `BasicCharacterController.IsHostileCamp` (`@ 0x180d87d70`) 首 5 字节即含 `+0x03: je short`（短跳直指 `int 3` 填充区），在 `build_nemesis.ps1` 引入 Stage-3 `LibCpp2IL + Iced` Binary Harmony 门禁后暴露该隐蔽闪退风险；现彻底移除该钩子并替换为 `DOBBY_SAFE` 的 `CombatDrone.AcquireTarget` Postfix + `CharacterData.IsHostileCamp`。另外 2×2 据点中 `Voxel_HeavyHangar` 南向 `18m` 载具进车坪若仅加入 `reserved` 而不刷入 `BuildingClearanceMask`，外围正交围墙仍会在空闲象限内缩穿过进车坪；将该区刷入 `BuildingClearanceMask` 与 `RoadMask` 后经 40 种子全向压测实现 100% 净空零穿墙。
  6. **`VoxelGrid.BindStorage` 与 `ExportTo` 共享底层 List 指针导致 `cd.voxelRuns.Clear(); grid.ExportTo(...)` 当场自清零全部体素的致命坑 (`v0.5.1` 实证)**：
     - 反汇编实测 `VoxelGrid.BindStorage` (`0x18070A730`) 直接将传入的 `cd.voxelRuns` / `cd.voxelRunMaterials` 指针存为 `this.m_runKeys (+0x10)` / `this.m_runMats (+0x18)` 并递增版本（并非拷贝）；而 `VoxelGrid.ExportTo(keys, materials)` (`0x18070B350`) 函数开头直接将目标列表 `keys._size = 0; materials._size = 0` 清零后再从 `this.m_runKeys` / `this.m_runMats` 拷贝！
     - 当 `grid` 已经通过 `BindGridToChunkData` 或 `BindStorage` 绑定到 `ChunkData` 后，写入完毕若再调用 `cd.voxelRuns.Clear(); grid.ExportTo(cd.voxelRuns, cd.voxelRunMaterials);`，相当于把与 `cd.voxelRuns` 指向同一对象的 `grid.m_runKeys` 当场归零，导致整座城塞零报错变成全透明（只剩门窗/家具/2F沙袋悬空）。**标准守卫**：导出前必须校对 `grid.m_runKeys.Pointer == cd.voxelRuns.Pointer`，共享同一对象指针时严禁 `Clear()` 与 `ExportTo`；同时更新体素后须清理 `vc.m_window.m_summaries?.Remove(coord)` 再调用 `InvalidateChunk(coord)`，并在旧存档升版时附带 `voxelRuns.Count == 0` 空体素自动自愈守卫。
- **标准实现 (`ZedNemesis v0.5.1` · `Citadel Rev 9`)**：见 [`NemesisVoxelStyleEngine.cs`](../mods/ZedNemesis/src/NemesisVoxelStyleEngine.cs)、[`NemesisVoxelFortressBuilder.cs`](../mods/ZedNemesis/src/NemesisVoxelFortressBuilder.cs)、[`NemesisCitadelLayout.cs`](../mods/ZedNemesis/src/NemesisCitadelLayout.cs)、[`NemesisIronCitadel.cs`](../mods/ZedNemesis/src/NemesisIronCitadel.cs)、[`NemesisInteriorDevices.cs`](../mods/ZedNemesis/src/NemesisInteriorDevices.cs)、[`NemesisTacticalProps.cs`](../mods/ZedNemesis/src/NemesisTacticalProps.cs) 与 [`ZedNemesisPlugin.cs`](../mods/ZedNemesis/src/ZedNemesisPlugin.cs)。

### 15.67 体素建筑 `lower(-1)/upper(100)` 与角色 `0/200` 层级遮蔽规律、门窗过梁防掀顶竖沟 (`UploadCoverMask`)、2F 地面 `SortingGroup` 齐平与踢脚线 `vz==0` 铁律 (`ZedNemesis v0.5.2`, `GameAssembly.dll` + `LibCpp2IL + Iced` 实证 · 2026-11-24)
- **实证来源**：排查《天谴强敌》实机体素要塞“室外及二楼透视一楼家具、进屋掀顶门窗上方出现 4 条竖直切沟、防爆门窗反压玩家角色以及窗眉冒出黄黑踢脚线”期间，通过 `LibCpp2IL + Iced` 反汇编 `VoxelRowMesh.SetupRenderer` (`0x180890A10`) / `.ctor` (`0x180890D30`)、`VoxelMeshBuilder.EmitTopAndShadowFaces` (`0x18088B140`)、`BasicCharacterController.ApplySortingGroupOrder` (`0x180D70830`)、`VoxelIndoorDetector.EvaluateCoverRegion` (`0x18070F910`) / `TryGetRoofCutAt` (`0x180711220`) / `UploadCoverMask` (`0x180711440`) 所得一手依据。
- **四大核心实战铁律**：
  1. **静态/自定义家具 `sortingOrder >= 0` 在体素屋顶外必穿透显示，必须联动 `TryGetSolidCoverAboveWorld` + `TryGetRoofCutAt` 遮蔽**：
     - `VoxelMeshBuilder.EmitTopAndShadowFaces (+0x129)` 以 `vz < 6` 归入 `lower`（`Default` 层，`sortingOrder = -1`）、`vz >= 6` 归入 `upper`（`roofSortingLayerName` 层，`sortingOrder = 100`）。因此一切未随屋顶自动隐去的 `1F` 自建家具、`SpriteRenderer` 激光、`nemesis_furn_*/vault_*` 原生静态箱柜以及屋顶上层件都会以 `order >= 0` 直接透穿 `vz=5` (`1F` 屋顶 / `2F` 露台底板)。
     - 必须在每帧检查 `VoxelController.TryGetSolidCoverAboveWorld(samplePos.x, samplePos.y, itemStandVz + 2, out coverZMin)`（贴墙家具须朝室内回退 `0.55m` 采样）：若玩家已在楼上（`playerStandVz >= coverZMin`，严禁从 2F 看穿脚下 1F），或头顶楼板/屋顶未被 `VoxelIndoorDetector.TryGetRoofCutAt` 切至 `<= coverZMin * 0.5f + 0.20f`，即刻隐藏其视觉根节点与子精灵（原生箱柜调 `SetStandHidden(true)`）。另外 **静态方法边界注意**：`VoxelController.TryGetMaterialWorld` 与 `TryGetSolidCoverAboveWorld` 均为**静态方法**，仅能通过类型名调用而不可用 `vc.` 实例访问。
  2. **1F/2F 角色精确位于 `Default (0)` 与 `roofSortingLayerName (200)`，门窗/家具/2F 沙袋 `SortingGroup` 必须同放地面脚印并精确对齐 `0 / 200`**：
     - `BasicCharacterController.ApplySortingGroupOrder (+0x1C6..+0x1FF)` 实证：1F 角色位于 `Default`、`sortingOrder = 0`；2F 角色（`standRoofLayerFlag == true`）位于 `roofSortingLayerName`、`sortingOrder = sortingGroupOrder + 200`。
     - 若将防爆门/窗户额外设为 `+1/+2` 或 `210/212`，或把 `SortingGroup` 误加到垂直抬升 `+HeightToWorld(standVz)` 后的视觉子节点上，就会造成门窗死压站南侧的玩家、或 2F 家具因排序基准 Y 虚高 `+3.0m` 而反向错遮角色。正确做法是在地面真实 `(worldX, worldY)` 锚点挂载 `SortingGroup`（1F=`0`、2F=`200`），视觉子物体 `VisualNode` 做垂直抬升 `+liftY` 且内部 `SpriteRenderer` 置 `sortingOrder = 0`（展示架子精灵亦须挂载于 `VisualNode` 下随同抬升与显隐）。
  3. **`VoxelIndoorDetector.UploadCoverMask` 前缀须在外墙门窗处清零 `s_coverCut`，且不可在首帧用 `s_coverValid` 跳过**：
     - `VoxelIndoorDetector.EvaluateCoverRegion` 室内洪水填充遇 1F 敞开窗框 (`vz=1..3`) 与门洞 (`vz=0..4`) 会误跨进外墙实体列，写入非零 `s_coverCut`（编码为 `(byte)(coverZMin + 1)`，而 **`0`** 表示不切），使门窗正上方过梁直至 `6m` 檐顶被切出竖直空沟；且该函数在 `+0x708` 先调 `UploadCoverMask()` 才在 `+0x71B` 置 `s_coverValid = true`。
     - 挂接 `VoxelIndoorDetector.UploadCoverMask` Prefix（`0x180711440` 前 6 字节为 `push rbx; sub rsp, 40h`，`DOBBY_SAFE`），仅校对 `s_coverCut != null && coverMaskSide > 0`（不先挡 `!s_coverValid`），当邻近实体外墙列 `s_coverCut == 0` 时将同片 `bp.Doors` / `bp.Windows` 所占半米体素列置 `0`，即可 100% 保留完整外墙过梁与檐顶。
  4. **体素立面地脚踢脚线（黄黑警戒带）仅允许贴在 `vz == 0` 真实墙根**：
     - 反汇编/采样实证若用 `vz == 0 || !grid.IsSolid(vx, vy, vz - 1)` 判定底檐，门洞顶过梁 (`vz=5`/`vz=10`) 与窗洞上沿 (`vz=4`/`vz=10`) 正因下方是空气而被误贴成黄黑踢脚线；收窄为严格的 **`if (vz == 0)`** 即可彻底消除悬空过梁错条。
- **标准实现 (`ZedNemesis v0.5.2`)**：见 [`NemesisInteriorDevices.cs`](../mods/ZedNemesis/src/NemesisInteriorDevices.cs)、[`NemesisVoxelFortressBuilder.cs`](../mods/ZedNemesis/src/NemesisVoxelFortressBuilder.cs)、[`NemesisVoxelStyleEngine.cs`](../mods/ZedNemesis/src/NemesisVoxelStyleEngine.cs) 与 [`ZedNemesisPlugin.cs`](../mods/ZedNemesis/src/ZedNemesisPlugin.cs)。

### 15.68 1F 北/侧墙门窗穿透 2F、破窗翻越子弹放行、`SetStandHidden` 不禁 `m_collider` 与体素内墙 `1-voxel` 竖缝咬合法则 (`ZedNemesis v0.5.3`, 实证 · 2026-11-24)
- **实证来源**：结合 `v0.5.2` 实机多图验收（1F 北墙窗穿透 2F 天桥格栅与 2F 监控大屏、破窗可直接走穿且空洞不透、门窗遮挡角色不半透、主控楼内横墙与外墙间出现 1 体素竖缝、1F 贴南墙家具画上窗台、2F 鼠标划过地板弹出 1F 原生零件箱「超出交互距离」）与 `LibCpp2IL + Iced` 对 `TerrainObject.SetStandHidden` (`0x1805D1C80`) / `ApplyStandHiddenState` (`0x1805BE7A0`) / `SetLowerLevelHidden` (`0x1805D1940`) 的反汇编核实。
- **四大关键实战经验**：
  1. **1F 北/东西侧门窗不能无条件显示，必须按 `playerVz >= 5` + 室内回退 `IsVoxelInteriorOccluded` 遮蔽**：
     - 1F 外南墙 (`Side == "south"`) 面向玩家视线始终可见；而 1F 北墙/东墙/西墙门窗同样画在 `Default (0)`（高于 `vz=5` 的 `lower -1` 地板/天桥），若未隐藏，上到 2F 后会在 2F 钢格栅或房间地板之上逆向穿透显形。因此当 `ap.StandVz == 0 && ap.Side != "south"` 时，`playerVz >= 5` 必须直接隐藏，平时朝室内偏移 `0.65m` 调用 `IsVoxelInteriorOccluded` 同步屋顶剖切；同时角色站至门窗北侧投影区（`dy > 0.05f && dy < visH + 0.95f`）时平滑淡化精灵 Alpha 至 `0.28f`，与周围变半透明的体素墙保持一致。
  2. **防弹窗打破/打开必须“常驻 `DoorCol` 挡人翻越 + 子弹拦截网显式放行”**：
     - 若打破窗户时将 `DoorCol.enabled` 设为 `false`，玩家可直接当门走穿；保留 `DoorCol.enabled = true` 仅关闭 `OccCol` 则能强制玩家按 `[F]` 翻越，但同时必须在 **`FilterUpdateHitCheckResult`（初判与 `RaycastAll` 循环两处）** 与 `HandleBulletOnHit` 放行 `ShouldBulletPassApertureCollider`，且 `TryHandleBulletHit` 对已开/已碎窗户返回 **`false`**（绝不可返回 `true` 吞弹）。
  3. **`TerrainObject.SetStandHidden(bool)` 与 `SetLowerLevelHidden(bool)` 均不禁用 `m_collider`**：
     - 反汇编证实二者仅更新渲染器显隐与灯光；若仅设 `SetStandHidden(true)`，玩家站在 2F 时鼠标射线仍可击中脚下 1F 隐藏箱柜的 `BoxCollider2D` (`m_collider`) 弹出「超出交互距离」。必须在隐藏期间同步关闭 `vb.m_collider.enabled = false`（并于取消隐藏与 `ClearAll()` 时恢复 `true`）。
  4. **体素内隔墙与 `2×2` 外墙天然差 `1` 体素缝隙 + `1F` 南墙北侧 `2.8m` 投影盲区**：
     - 外墙落在边界瓦片外半格（`vx = 0` 或 `vx = W*2 - 1`），若内横墙按瓦片索引 `x = 1..W-1` 书写，起止体素 `vx = 2` 与 `vx = W*2 - 2` 会分别与外墙 `vx = 0` / `W*2 - 1` 空出 **`1` 个 `0.5m` 竖缝**。筑造内墙须分“先竖墙、后横墙”两遍并在非门洞端头检测 `1` 格外邻居有实墙时自动补齐该体素柱；同时 `voxelGlassPanels` 顶沿应收敛至 `vz1 <= 10` 留出 `vz=11` 屋檐，且 `1F` 墙体南沿 (`vz=0..4`) 向北透视占 `2.0~2.5m`，非地面家具须保持北距 `>= 2.85m`（或加贴墙脚印南侧 `1.0m/1.9m` 检测动态设 `SortingGroup.sortingOrder = -2`）。
- **标准实现 (`ZedNemesis v0.5.3` · `Citadel Rev 10`)**：见 [`NemesisVoxelFortressBuilder.cs`](../mods/ZedNemesis/src/NemesisVoxelFortressBuilder.cs)、[`NemesisTacticalProps.cs`](../mods/ZedNemesis/src/NemesisTacticalProps.cs)、[`NemesisInteriorDevices.cs`](../mods/ZedNemesis/src/NemesisInteriorDevices.cs) 与 `iron_voxel_blueprints.json`。

### 15.69 2F 以上角色 `SetVoxelStandExclusion` 排斥掩码 (`0x80758000`) 与 `Layer 0 Default` 2F 实体解耦、及 `MapController` 表层瓷砖 ID 实证 (`ZedNemesis v0.5.4`, 实证 · 2026-11-24)
- **实证来源**：结合 `v0.5.3` 实机验收问题（2F 家具/露台沙袋/2F 门窗无实体可直接穿走、大院路面与地砖灰成一片、1×1 基地轮廓方方正正），联合 `globalgamemanagers` TagManager + Physics2D 碰撞矩阵 (`@ 0x390AAC`)、`BasicCharacterController.SetVoxelStandExclusion` (`0x180D9AF20`) 反汇编，以及 `MapController` 静态瓷砖常量实证。
- **三大关键实战经验**：
  1. **`standVz >= 4` 角色自动屏蔽 `Layer 15/16/18/20/21/22/31`，2F 实体碰撞体必须用 `Layer 0 (Default)` 并解耦子弹打击 `HitCol`**：
     - 反汇编实证角色走上 2F（`standVz >= 4`）会向自身 `Collider2D.excludeLayers` OR 入位掩码 **`0x80758000`**，一口气屏蔽 `15 (SurfaceObject)`、`16 (Building)`、`18 (Vehicle)`、`20 (Hollow)`、`21 (DeployedItem)`、`22 (Doors)`、`31 (VoxelGlass)`；且 `Layer 9 (Character)` 在 Physics2D 矩阵中完全不碰撞 `Layer 10 (CharacterCollider)`；唯独 **`Layer 0 (Default)`**（仅碰撞 `[10 CharacterCollider, 30 Pet]`）与 `Layer 8 (Window)` 未被屏蔽。
     - 因此：**1F 家具**应放 `Layer 15 (SurfaceObject)`；**2F 家具 (`StandVz >= 4`) 与 2F 露台沙袋 (`Col` 子物体)** 必须置于 `Layer 0 (Default)`（同时在 `ClearAll()` 中必须通过 `RootGo` 销毁根物体）；**2F 门窗 (`standVz >= 6`)** 必须将主体行走阻挡 `AnchorGo` 放 `Layer 0`，再另挂同尺寸子物体 `HitCol` 置于 `physLayer (16/22)` 专门负责拦截与击碎子弹并在开/破时同步置 `enabled = false`。
  2. **`MapController` 原版地面瓷砖 ID 对比 & 旧版 `Rev` 升版清退残砖与旧体素安全清理**：
     - `MapController.ParkingLotSurfaceTileId (= 3)` 实为普通灰水泥，与 `hordeCampSlabTileId (= 12)` 色彩接近无法体现道路网；原版深炭黑柏油公路是 **`tileId = 1`**，浅色人行步砖为 `FrontPathTileId (= 2)`，整洁草坪为 `LawnDirtTileId (= 11)`。
     - 当 `Citadel Rev` 升级导致围墙从方形大框向内缩进时，在 `RepaintCompoundSurfaceTiles` 必须先倒序清理 `CleanGroundMask` 内、既不在新 `RoadMask` 也不在新 `YardMask` 且 `tileId` 属于基地用砖（`slabId/12/13/3/2/11`，**绝不删野外 `tileId == 1` 原生公路**）的 `cd.surfaceTileDataList` 陈旧条目；清空旧体素网格时**不可假设存在无参 `grid.Clear()`**，应逐格调 `grid.SetColumnRange(vx, vy, 0, 40, 0)` 并调用 `NemesisVoxelStyleEngine.ClearStylesInVoxelRect(coord, 0, 0, 191, 191)`。
  3. **`CitadelOrganicLayout` 的 `GateSide` 方位与机库 18m 停机坪跨模块保护红线**：
     - 布局引擎实际约定 `GateSide` 为 **`0=South, 1=North, 2=West, 3=East`**（`2` 与 `3` 不可按常规东南西北顺序反写）。此外一旦为体现“中间黑柏油道 + 两侧灰混凝土翼”而把 `HeavyHangar` 南向 18m 停机坪外缘从 `RoadMask` 退让给 `YardMask`，必须在 `PlaceFixturesAndGarrison` 开头的 `propTaken` 初始化里显式 `ReserveRect(b.X + 3, b.Y - 19, b.X + 14, b.Y)` 覆盖整片停机坪，防止沙袋/道具因 `RoadMask == false` 误占停机坪引发压测失败。
- **标准实现 (`ZedNemesis v0.5.4` · `Citadel Rev 11`)**：见 [`NemesisCitadelLayout.cs`](../mods/ZedNemesis/src/NemesisCitadelLayout.cs)、[`NemesisIronCitadel.cs`](../mods/ZedNemesis/src/NemesisIronCitadel.cs)、[`NemesisCitadelBuildings.cs`](../mods/ZedNemesis/src/NemesisCitadelBuildings.cs)、[`NemesisInteriorDevices.cs`](../mods/ZedNemesis/src/NemesisInteriorDevices.cs) 与 [`NemesisVoxelFortressBuilder.cs`](../mods/ZedNemesis/src/NemesisVoxelFortressBuilder.cs)。

### 15.70 `InteractManager.UpdateInteract` 对 `standVz`、`IsChildOf` 自遮挡豁免、`footprintAnchor` 与原版 `lootKeyHodingTime` 长按转短按实证 (`ZedNemesis v0.5.5`, `GameAssembly.dll` 反汇编实证 · 2026-11-24)
- **实证来源**：排查《天谴强敌》基地内可搜索家具“靠近偶尔不触发按键提示”及“需还原原版长按 `[F]` 搜索读条”问题期间，通过 `LibCpp2IL + Iced` 反汇编 `InteractObjectData..ctor` (`0x1809AC7C0`)、`InteractManager.UpdateInteract` (`0x180995450`)、`TerrainObject_Furniture_Inventory..ctor` (`0x18063E200`) 及 `OnPlayerEnterRange_Inventory` (`0x180636FB0`) 所得一手依据。
- **四大关键实战铁律**：
  1. **`InteractObjectData.standVz` 决定二楼交互能否通过层高检验，默认 `0` 会使所有 2F+ 物体静默失效**：
     - `InteractManager.UpdateInteract` 在 `+0x12E8..+0x12F4` 强制调用 `VoxelSurfaceAnchor.IsSameLevel(playerStandVz, iod.standVz)`，与物体外层是否启用无关；自定义二楼家具与二楼门窗必须在构造 `InteractObjectData` 时显式赋值 `iod.standVz = standVz; iod.anchorIncludesStandHeight = false;`。
  2. **多组件家具的 `interactObject` 必须选“容纳碰撞箱 `ColGo` 的根物体”，切勿拆成兄弟节点**：
     - `+0x1AA8..+0x1B4F` 对 `SolidCast2D.Raycast` 仅在 `hitCollider.transform.IsChildOf(iod.interactObject.transform)` 时豁免自遮挡。若为了绕过射线而在 `Go` 下另建同级子物体 `InteractAnchor_*`，扩大实体箱后射线仍会被兄弟 `ColGo` 截断；直接设 `iod.interactObject = pr.Go` 并令 `iod.footprintAnchor = pr.ColGo.transform`（`+0x15D9..+0x167B` 原生取脚印锚点与交互锚点两者更近距离），即可永免疫自遮挡。同时绝不可移动该 `InteractGo`（否则整件家具将被拖离原位）。
  3. **对齐原版 `InteractObjectData` 触发阈值并避免纯装饰件抢焦点**：
     - `InteractObjectData..ctor` 默认 `interactRange = 3.0f`，`mouseInteractRange <= 0` 回落 `1.0f`；自建大件家具（宽 1.2~2.1m）须设 `interactRange = 3.0f ~ 3.6f`、`mouseInteractRange = 1.25f ~ 2.0f`、`maxPlayerInteractRange = interactRange + 0.6f` 与适配轮廓的 `cursorClaimHalfExtent`。此外未挂载 `InteractKind` 的纯装饰家具不得向 `InteractManager` 注册仅含 `[R]` 旋转的卡片，否则会抢占邻近可搜索箱柜焦点。
  4. **还原原版 `TerrainObject_Furniture_Inventory` (`lootKeyHodingTime = 1.0f`) 长按搜索与 `inspected` 持久记忆**：
     - 原版开箱逻辑以 `InventoryData.inspected == false` 赋予 `InteractData.holdingTime = lootKeyHodingTime (1.0f)` 触发读条，首次打开后置 `inspected = true` 令后续变为 `0f` 秒开。自建容器存档记录 (`SavedContainerRecord`) 必须持久保存 `Inspected` 字段，首次搜索完成后写入 `inv.inspected = true` 并强刷 `InteractManager` 同步标签与 `holdingTime = 0f`。
- **标准实现 (`ZedNemesis v0.5.5`)**：见 [`NemesisInteriorContainers.cs`](../mods/ZedNemesis/src/NemesisInteriorContainers.cs)、[`NemesisInteriorDevices.cs`](../mods/ZedNemesis/src/NemesisInteriorDevices.cs) 与 [`NemesisVoxelFortressBuilder.cs`](../mods/ZedNemesis/src/NemesisVoxelFortressBuilder.cs)。

### 15.71 自定义路线 B 3D 载具独立车轮滚转/前轮转向符号实证与轮拱避让规则 (`ZedRV v1.4.1`, `GameAssembly.dll` 反汇编实证 · 2026-11-24)
- **实证来源**：排查《房车与移动小家》行驶态 3D 车轮驱动链路期间，通过 `LibCpp2IL + Iced` 反汇编 `CharacterInput.UpdateDrivingInput` (`0x1810B4830`)、`BasicVehicle.get_visualSteer` (`0x180B7E8E0`)、`BasicVehicle.UpdateTires` (`0x180B7D4B0`)、`Tire.RotateTire` (`0x180BCE030`) 与 `Tire.SetSteeringFloat` (`0x180BCE470`) 所获一手依据。
- **三大核心实战经验**：
  1. **`BasicVehicle.visualSteer` 与 `steeringFloat` 符号严格为“右正左负”，与 Unity `OrientTf` 左手系原生对齐**：
     - `CharacterInput.UpdateDrivingInput` 直接把输入向量横分量 `movementInput.x`（`D` 右转 `+1.0f`、`A` 左转 `-1.0f`）原样写入 `BasicVehicle.steeringFloat (+0x1E8)`，而 `get_visualSteer` 在非傀儡本机载具返回 `+0x1E8`、在联机远程傀儡返回 `netVisualSteer (+0xC8)`。
     - 经 `MapPointBpToUnity(-bx, bz, -by)` 换算至 `OrientTf`（`+X=右, +Y=上, +Z=前`）后：`Quaternion.AngleAxis(_currentSteerDeg, Vector3.up)` 的正角即向右摆轮，`Quaternion.AngleAxis(SpinDeg, Vector3.right)` 的正角即轮顶往前滚，联合姿态写为 `w.Tf.localRotation = w.Steerable ? (steerQ * spinQ) : spinQ`。
  2. **先整车坐标 UV/战损烘焙后平移归零导出 + 前后立体轮拱防穿模**：
     - 独立车轮 `.tmesh`（如 `wheel_fl / wheel_fr / wheel_rl / wheel_rr`）必须保留与车身同一世界尺度下的坐标参与 `pack_rv_uv_atlas` 与 PBR 战损烘焙，再在写出 `.tmesh` 瞬间减各自 `pivot_bp` 归零并将 `pivots_bp` / `wheels` 数组写入 `manifest.json`。若车轮打满 `±24°~±26°` 转向而前裙/斜甲/底裙未掏出真轮拱凹槽与高净空斜缘，转向角边会切穿车头板件；须同时加装越野凸耳胎块或 120° 轮毂定位辐条以保证 48° 俯视下旋转清晰可辨。
  3. **真实世界位移投影 + 离屏渲染按需刷脏**：
     - 位移投影用 `Vector2.Dot(curPos - _lastWheelWorldPos, GetLiveWorldForward2D())` 并滤除 `delta.sqrMagnitude > 25f` 的传送/展开跳变；按 1:1 展开尺度校准轮径滚动周长，仅当产生滚动或转向步进时调用 `_vehicle.MarkVehicleVisualDirty(2)` 唤醒离屏 3D 相机，车辆静止回正后零额外 GPU 开销。
- **标准实现 (`ZedRV v1.4.1`)**：见 `build_rv_hd_assets.py`、[`Rv3DMeshBuilder.cs`](../mods/ZedRV/src/Rv3DMeshBuilder.cs) 与 [`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs)。

### 15.72 Unity 2023 IL2CPP 音频滤镜与 `AudioSource.get_time` 裁剪边界、Biquad 数字低通拦截链暨原版 `LightOnAndOff` / `NightVision.Request` 直控实证 (`ZedArsenal v2.0.0`, `Mono.Cecil` + `LibCpp2IL + Iced` 实证 · 2026-11-25)
- **实证来源**：在修复《废土军械 v2.0.0》GPNVG-18 四目夜视头盔按 `L` 无响应及实现 Altyn 电焊盔“放下护面罩时外界枪声/爆炸/雨声低通变闷、UI 与头盔呼吸声清晰”期间，扫描 `UnityEngine.AudioModule.dll` 与 `Assembly-CSharp.dll` 原生方法表，并反汇编 `HumanCharacterController::LightOnAndOff` (`0x180FF19E0`)、`RequestNightVisionIfOn` (`0x18100D240`)、`NightVision::Request` (`0x1813C1C80`)、`AudioController::PlayAt` (`0x1811E8EC0`)、`PlayScaled` (`0x1811E9260`)、`BasicExplosion::PlayExplosionAudio` (`0x181531FA0`) 与 `WeatherController::FadeRainSourceTowardTarget` (`0x181393770`) 所得一手依据。
- **三大核心实战铁律**：
  1. **全系 Unity 音频滤波器与 `AudioSource.get_time` 被 IL2CPP 零裁剪，低通闷音必须走 `AudioClip.GetData/Create/SetData` 离线 Biquad 缓存与 `timeSamples`**：
     - `Mono.Cecil` 扫描 `UnityEngine.AudioModule.dll` 证实：`AudioLowPassFilter`、`AudioHighPassFilter`、`AudioDistortionFilter`、`AudioEchoFilter`、`AudioChorusFilter`、`AudioReverbFilter`、`AudioMixer`、`AudioMixerSnapshot` 的原生方法数均为 **`0`**（包括 **`AudioSource.get_time`** 同样被裁剪！）；而 `AudioClip.GetData` / `SetData` / `Create` / `LoadAudioData` 与 `AudioSource.get_timeSamples` / `set_timeSamples` / `PlayOneShot`、`GameController.soundVolume`、`GameController.isSoftPaused` 均有完整 `NativeMethodInfoPtr_`。
     - 绕行标准架构：截获 `AudioController.PlayAt(..., AudioCategory)`、`AudioController.PlayScaled`（跳过 `AudioCategory.UI` 与 `ctrl.IsUIClip` 及内生音效白名单）、`BasicRangedWeapon.Fire`（须排在换弹随机枪声后压栈暂换 `w.fireClip` 并于 `Finalizer` 还原 `w.fireClip`，切忌替换正在 `Play()` 的 `audioSource.clip` 导致截断）、`PlayReloadStartSoundOnly / FinishSoundOnly`、`BasicExplosion.PlayExplosionAudio`（保留对象池原 clip 还原表）与 `WeatherController.FadeRainSourceTowardTarget`（用 `timeSamples` 保持雨声进度切换低通副本）；对首次命中的非超长音效（普通 SFX 限 `<= 14s`，持续雨声放宽至 `<= 90s`）做一次 `fc=720 Hz, Q=0.7071` 二阶巴特沃斯低通 + `Math.Tanh` 软限幅后按 `IntPtr` 缓存，零掉帧零爆音。
     - **持续环境音/雨声 `Postfix` 严禁每帧执行 `rainSrc.volume *= k`**：`WeatherController.FadeRainSourceTowardTarget` 本身每帧将音量向 `RainTargetVolume` 逼近，若在其后缀里每帧累乘系数（如 `* 0.42f`），连续几帧的几何叠乘会把雨声直接压成近乎静音！正确做法是以 `wc.RainTargetVolume * 0.48f` 计算目标上限封顶（仅当 `rainSrc.volume > cap` 时钳制为 `cap`）。
  2. **头盔夜视直控游戏原生灯光键 `L` 须优先接管 `LightOnAndOff` 并配 `LateUpdate` + 双向同帧防重入守卫 (`_lastLightHandledFrame`)**：
     - 仅靠 `Update` 监听 `Shift+L` 时，玩家单按原版灯光快捷键 `L`（尤其收枪状态或装有下挂枪灯时）会直接落入原版空手电分支而无响应；更隐蔽的坑在于：`DontDestroyOnLoad` 的模组热键宿主的 `Update()` 往往先于场景内 `HumanCharacterController.Update()` 执行——若仅在热键 `Update()` 单向判定 `_lastLightHandledFrame` 而不作双向守卫，按键帧内先由模组切换一次夜视，紧接着角色同帧触发 `LightOnAndOff` 又切换一次，结果开完秒关直接归零！
     - **标准解法**：在 `ZedArsenalPatches.OnBeforeLightOnAndOff` 首行先判 `!ArsenalArmorSystem.OnBeforeLightOnAndOff(__instance)`，其内部在戴有耐久 GPNVG-18 时先检查 `if (Time.frameCount == _lastLightHandledFrame) return false;` 作双向同帧防重入锁，未按 `Shift` 时直控夜视并 `return false` 阻断空电/枪灯冲突；同时清除 `UnderbarrelSystem.OnBeforeLightOnAndOff` 里的历史过时拦截冲突，把收枪兜底与 `Shift+L` 随身手电旁路放进宿主的 **`LateUpdate()`**（保证角色 `Update()` 跑完后再补救），并在 `RequestNightVisionIfOn` 后缀补调一次 `NightVision.Request`。
  3. **头盔全屏光学/面罩遮罩须严守零穿透与主 HUD 之下排序法则 (`sortingOrder <= -100`)**：
     - 原版手表、血条、快捷栏、地图等主 HUD 位于 `ScreenSpaceOverlay` 的 `sortingOrder = 0`；全屏遮罩即使只设 `sortingOrder = 1` 也会把全部 HUD 严严实实盖在背后！必须初始设为 `sortingOrder = -100` 且取 `Math.Min(-100, PlayerPanelMainCanvas.sortingOrder - 50)` 自适应压在主 HUD 之下（切忌调用已被 IL2CPP 裁剪的 `Canvas.set_worldCamera / planeDistance`）；同时严禁挂载 `GraphicRaycaster`、所有图层 `Image.raycastTarget = false`，并在开启背包/改造台时隐去，头部硬抗跳弹音叠加 `>= 0.12s` 节流防爆音。
  4. **纯内存注册自定义头盔 (`ModHeadDecorationRegistry`) 须拆独立 `32×32` 贴图并手动执行 `human.BindMainTex(sr)`**：
     - `BasicCharacterSpecialAttachment.Init` 会强行把头饰 `SpriteRenderer.material` 替换为角色 `defaultBodyPartMaterial`（依赖 `MaterialPropertyBlock` `_MainTex` 而非只读取 `sr.sprite.texture`），然而原版 `ModHeadDecorationRegistry.BuildTemplate` 与 `HumanCharacterController.RefreshWornHeadDecorationSprites` 本身均未调用 `human.BindMainTex(sr)`；且 `ModHandler_HeadDecoration` 官方是先用 `CropRegion` 拆分出独立贴图再建 `Sprite`。因此自建头盔必须先用 `Texture2D.GetPixels/SetPixels` 拆出正背面独立 `32×32` `Texture2D` 再建 `Sprite` 注册，并在 `RefreshWornHeadDecorationSprites` 后缀与正背面切换帧调用 `human.BindMainTex(sr)`，同时保证 `sr.sortingOrder >= human.HeadgearTopSortingOrder`。
- **标准解法 (`ZedArsenal v2.0.0`)**：见 [`ArsenalArmorAudio.cs`](../mods/ZedArsenal/src/ArsenalArmorAudio.cs)、[`ArsenalArmorSystem.cs`](../mods/ZedArsenal/src/ArsenalArmorSystem.cs)、[`ArsenalArmorModifyUI.cs`](../mods/ZedArsenal/src/ArsenalArmorModifyUI.cs)、[`ArsenalAttachmentsAndUnderbarrel.cs`](../mods/ZedArsenal/src/ArsenalAttachmentsAndUnderbarrel.cs) 与 [`ZedArsenalPlugin.cs`](../mods/ZedArsenal/src/ZedArsenalPlugin.cs)。

### 15.73 `PowerCut` 断电阻断二次通缉死锁、9 米 2D 高架与 3D 灯头混合校准及 6.4m 小屋大狙无空气墙抑弹规则 (`ZedNemesis v0.5.6`, 源码实证 · 2026-11-25)
- **实证来源**：排查《钢铁秩序》基地进入后通缉只触发一次问题、对标原版 `Watchtower.png` (`109×397`, 32 PPU) 重构高架哨塔及分析 `iron_voxel_blueprints.json` 全 5 栋建筑各层屋顶遮蔽分布所得一手依据。
- **四大核心设计铁律**：
  1. **`PowerCut` 与未清理 `site.AlarmActive` 是造成基地通缉一次性永久失效的直接根因**：
     - 此前 `TickBaseTrespassCheck` 在遍历基地时直接执行 `if (s.PowerCut) continue;` 且 `TriggerSiteAlarm` 首行亦有 `if (site.PowerCut) return;`——玩家只要拉闸一次配电房，此后无论多久后再带武器踏入基地，即使守卫脸贴脸也不再报通缉与报警；此外 `ClearWantedStars` 仅清空了 `WantedStars` 而未复位各个基地的 `site.AlarmActive = false`，留下残留状态。
     - **标准解法**：停电 (`PowerCut`) 仅禁用探照灯、电子警笛与自爆无人机群；活体守军、K9 战犬与塔顶狙击手时刻保持独立潜行目击计算，并支持 `TriggerSiteAlarm(..., allowWhenPowerCut: true, reportCrime: false)` 在不重复计两次通缉热度的前提下唤醒全区交战；消星 `ClearWantedStars` 时遍历复位全部 `site.AlarmActive = false` 与哨塔激怒态。
  2. **2D 高架塔身与屋顶独立 3D 灯头混合渲染须校准 `WorldQuadSize` 缩放投影且不得互斥关闭 `Sr`**：
     - `32 PPU` 高架 `112×288` (`9.0m`) 负责钢桁架与瞭望屋锐利轮廓，独立 `128×128` 离线 RT 专画屋顶 `1.16x` 旋转灯头（`MountOffsetY = 7.812f`、`OrthoHalfSize = 1.15f`、`WorldQuadSize = 2.12f`）；计算 3D 灯口到世界平面的 `ComputeLampMouthOffset2D` 须显式乘以比例 `WorldQuadSize / (2f * OrthoHalfSize)`；同时须保持 `rt.Sr.enabled = true` 与 `Tower3D` 共存排序（2D 塔身 `0`、狙击手 `1..2`、3D 灯头 `+3`），北侧遮挡半透同步调低 `rt.Tower3D.SetAlpha`。
  3. **6.4m 瞭望小屋狙击手严禁挂实体 `Collider2D`（零空气墙），且从塔南仰射须允许跳过塔脚底座**：
     - 高架窗口在视觉偏移 `+6.40m` 处，若在此高度挂非 Trigger 碰撞盒会在塔北侧制造错位空气墙；正确做法是沿用空中无人机无碰撞体线段求交 (`TryInterceptBulletHitWatchtowerSniper`)。同时在 `FilterUpdateHitCheckResult` 与 `HandleBulletOnHit` 中检测若子弹朝上 (`dir.y > 0.12f`) 且延长线穿透小屋窗口圆，立刻放行跳过塔基底座 `BoxCollider2D`，确保玩家站哨塔南侧对狙不被塔脚拦截，而水平横射打塔基依然正常扣血拆塔。
  4. **高空俯视屋顶盲区判定与禁止混用黑曜雇佣兵定身状态**：
     - 实测全 5 栋体素建筑在 `standVz <= 4` 的 `FloorCells` 上全数铺有 `vz=5/12` 封顶板，仅 `2F` 的 `Terrace2FCells` 为露天区域；高空探照灯与塔顶大狙须调用 `IsPointUnderBuildingRoof` + `AreSeparatedByVoxelBuildingWall` 阻止穿屋顶发现与击中室内玩家。另外，钢铁秩序守卫进入 `Yellow_Suspicious` 时不可调用会置 `_isMercStandoffHold = true` 原地定死的 `ShowYellowSuspiciousStandoff`，应改用轻量化 `LookSuspiciouslyAtCitadelIntruder`。
- **标准实现 (`ZedNemesis v0.5.6`)**：见 `build_watchtower_2d_highframe.py`、[`NemesisWatchtower3D.cs`](../mods/ZedNemesis/src/NemesisWatchtower3D.cs)、[`NemesisTacticalProps.cs`](../mods/ZedNemesis/src/NemesisTacticalProps.cs)、[`NemesisCitadelSystems.cs`](../mods/ZedNemesis/src/NemesisCitadelSystems.cs)、[`NemesisFactionDiplomacy.cs`](../mods/ZedNemesis/src/NemesisFactionDiplomacy.cs) 与 [`NemesisVoxelFortressBuilder.cs`](../mods/ZedNemesis/src/NemesisVoxelFortressBuilder.cs)。

### 15.74 URP 2D 受光材质防亮盲、体素防枪械拆墙与爆炸解耦、1F 精装室内地板层次及门窗家具爆破掉物持久化 (`ZedNemesis v0.5.7`, `GameAssembly.dll` 反汇编实证 · 2026-11-25)
- **实证来源**：结合 `v0.5.6` 实机验收（门窗家具夜晚不吃昼夜光暗呈高亮、1F 室内露原版水泥与雪花、竖向内隔墙门洞难辨、重武器可打烂墙体与楼梯、门窗家具无法炸拆）以及 `LibCpp2IL + Iced` 对 `VoxelDamageSystem` (`TryHitWall` / `ApplyDamageAtFootprint` / `ApplyExplosion`) 的反汇编实证。
- **四大关键实战经验**：
  1. **动态创建 `SpriteRenderer` 默认使用 `Sprites/Default (Unlit)`，必须显式绑定经过滤的原版 2D 受光材质**：
     - 直接 `AddComponent<SpriteRenderer>()` 会在全黑夜晚、室内暗光与探照灯锥中依然保持 100% 自发光惨白。须通过 `GetLitSpriteMaterial()` 从 `GameController.defaultMaterial` / `characterDefaultMaterial` / 角色或 `defaultTerrainObjectPrefab` 挑选**名称含 `"Lit"`、不含 `"Unlit"` 且未开启 `CircleTransparencyHole`** 的共享材质（兜底 `Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default")`）统一赋给门窗、室内地板、家具、展示架子精灵与外围设施；同时不可漏掉在 `NemesisCitadelBuildings.Tick` 对 `IsVoxelFortress` 建筑更新 `InteriorLightGo`（此前 `continue` 跳过导致体素建筑室内灯永不触发），并限制其仅在未断电且玩家身处建筑室内范围时以紧凑半径亮起。
  2. **`VoxelDamageSystem.TryHitWall` (`0x180700300`) / `ApplyDamageAtFootprint` (`0x1806FD400`) 与 `ApplyExplosion` (`0x1806FDE70`) 原生解耦，`ICF=1` 且前 6 字节全安全**：
     - 字节反汇编实证 `TryHitWall` 内部调用 `ApplyDamageAtFootprint` 处理子弹/近战单点体素损毁，而 `ApplyExplosion` 全程 **不调用 (`callsFootprint=False`)** `ApplyDamageAtFootprint`。因此在两方法前缀判定 `IsProtectedCitadelVoxelPos`（仅对 `mat == 4` 防弹玻璃幕墙放行 `TryHitWall`）并返回 `false`（`TryHitWall` 置 `__result = true` 保子弹撞停、播跳弹火花；`ApplyDamageAtFootprint` 置 `__result = 0`），即可零误伤禁止枪械与近战破坏基地墙体/楼板/楼梯，同时 100% 保留手雷/炸弹/油桶的爆破拆墙能力。
  3. **1F 专属精装室内地板 (`order = -12`)、通道指引垫 (`-8`) 与 1F 地板道具 (`-6`) 层次严禁倒置**：
     - 此前 `IsFloorLayer` 地板道具设于 `sortingOrder = -18`，若后补的 1F 精装室内地板铺于 `-12` 会反盖掉地板贴花。须将 1F `IsFloorLayer` 道具调升至 `-6`、1F 室内通道地垫置 `-8`、1F 精装拼贴地板置 `-12`（全部压在体素下层 `-1` 与角色/家具 `0` 下方并在 `playerVz >= 5` 时隐藏）；并在 `RepaintCompoundSurfaceTiles` 优先对 `BuildingMask` 刷入 `fortressFloorTileId`，升级 `CURRENT_CITADEL_REV = "12"` 自动翻新旧档。
  4. **门窗与室内家具爆破毁坏须同步清窗台体素、先导出未搜战利品并持久化防复活**：
     - 炸毁窗户时除禁用碰撞体与交互外，须用 `VoxelController.instance.SetColumnWorld(wx, wy, sillZ, sillZ, 0)` + `RebuildDirtyColliders()` 清空下方 `0.5m` 窗台体素（1F `vz=0`、2F `vz=6`）确保玩家可直走穿越破口；炸毁储物柜或展示架前必须调用 `EnsurePropInventory(pr)` 确保未曾交互的箱柜也能提取出全部物品（严守 `itemId < 0` 跳过、`itemId == 0` 木材有效保留），经 `VoxelDamageSystem.DropLootItemData` 散落地面并安全关闭对应 `LootInventoryPanel`，随后将 Key 记入 `DestroyedProps` / `DestroyedApertures` 持久跳过生成。
- **标准实现 (`ZedNemesis v0.5.7` · `Citadel Rev 12`)**：见 [`NemesisAssets.cs`](../mods/ZedNemesis/src/NemesisAssets.cs)、[`NemesisInteriorContainers.cs`](../mods/ZedNemesis/src/NemesisInteriorContainers.cs)、[`NemesisVoxelFortressBuilder.cs`](../mods/ZedNemesis/src/NemesisVoxelFortressBuilder.cs)、[`NemesisInteriorDevices.cs`](../mods/ZedNemesis/src/NemesisInteriorDevices.cs)、[`NemesisTacticalProps.cs`](../mods/ZedNemesis/src/NemesisTacticalProps.cs)、[`NemesisCitadelBuildings.cs`](../mods/ZedNemesis/src/NemesisCitadelBuildings.cs)、[`NemesisIronCitadel.cs`](../mods/ZedNemesis/src/NemesisIronCitadel.cs) 与 [`ZedNemesisPlugin.cs`](../mods/ZedNemesis/src/ZedNemesisPlugin.cs)。

### 15.75 `BuildPanel` 直启绕过与同帧热键自关、`vehicleQuadObj` 金色穿透轮廓、车顶防穿帮与拓展舱可行走缝隙 (`ZedRV v2.0.0`, 实机截图定位与源码实证 · 2026-11-25)
- **实证来源**：结合 `v2.0.0` 实机验收截图（车内按 `[B]` 弹出原版建造提示、角色在车内呈半透金色剪影、上车顶图层异常、拓展舱走不过去）及 `BasicVehicle.vehicleQuadObj`、`BuildPanel` 行为查证所得一手依据。
- **四大核心实战经验**：
  1. **原版 `BuildPanel` 绕过 `OpenPanel` 直启与同帧按 `[B]` 秒关陷阱**：
     - 玩家按 `[B]` 时原版可能直接激活 `BuildPanel._instance ?? BuildPanel.instance` 而绕过 `BuildPanel.OpenPanel` Prefix（点「开始建造」才触发后续拦截）。同时在 `Update` 监听 `KeyCode.B` 打开模组 `IMGUI` 装修模式后，若 `Tick()` 同帧立刻检测 `KeyCode.B` 关闭，会造成按一下“开即关”。
     - **正确解法**：在全局 `Update` 于 `blocking` 前检测已激活的原版 `BuildPanel` 实例直接关闭并切换为 3D 装修模式，同时直接响应 `Input.GetKeyDown(KeyCode.B)`；并在 3D 装修模式记录 `_openedFrame = Time.frameCount`，在 `Tick()` 中严格限定 `Time.frameCount > _openedFrame` 才允许按 `[B]` 退出。
  2. **`BasicVehicle.vehicleQuadObj` 自带金色穿透 Shader 与硬编码 `"Character"` SortingLayer 错误**：
     - `BasicVehicle.vehicleQuadObj` 原生携带车辆穿透轮廓材质，继续在其上覆盖 3D `RenderTexture` 会让站在车厢内的角色被原版透视特效染成半透金色剪影；此外使用写死的字符串 `"Character"` 设置 `sortingLayerName` 并不匹配原版真实角色图层的 `sortingLayerID`。
     - **正确解法**：双层渲染开启期间必须在 `EnforceRendererState` 与 `RenderDualLayerSandwich` 中禁用原版 `vehicleQuadObj` 的 `MeshRenderer`，新建两张使用纯净 `Sprites/Default` 材质的独立顶层 Quad（`_bgQuadObj` `sortingOrder = -20`，`_fgQuadObj` `sortingOrder = +25`），并直接对齐 `player.foot1SR.sortingLayerID` 与 `player.foot1SR.gameObject.layer`；退出车厢/车顶后再恢复原版单一 `MeshRenderer`。
  3. **车顶露台 (`IsLocalOnRoofDeck`) 须保底实面并隔离舱内家具渲染**：
     - 玩家站在车顶时若沿用舱内“掀屋顶”逻辑会把脚下车顶隐藏且让舱内高大家具透穿进前景 Pass。须在 `onRoof == true` 时传 `hideRoof = false` 且 `hideSolarAndRailings = false` 保持车顶实面处于背景层（护栏与车顶家具按深度分前后），同时在 `Rv3DFurnitureManager.ApplyDualPassVisibility` 中当 `onRoof == true` 时强制隐藏所有 `Zone != 3`（室内）家具渲染器。
  4. **主舱与拓展舱可行走边界内缩切口导致 `0.28m` 空气墙缝隙**：
     - 主舱内缩 `0.16m`（止于 `0.95m`）而左右拓展舱内缩 `0.12m`（始于 `1.23m`），两者之间残留 `0.28m` 真空死区挡住玩家。拓展舱判定区（`IsPointWalkableInCabin`）必须向主舱内侧重叠 `0.25m` 才能彻底连通。
- **标准实现 (`ZedRV v2.0.0` 修复补丁)**：见 [`RvManager.cs`](../mods/ZedRV/src/RvManager.cs)、[`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs)、[`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs)、[`Rv3DFurnitureManager.cs`](../mods/ZedRV/src/Rv3DFurnitureManager.cs)、[`Rv3DDecorateMode.cs`](../mods/ZedRV/src/Rv3DDecorateMode.cs) 与 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs)。

### 15.76 现代原版建造主入口为 `ConstructionPanel`、切忌触碰 `BuildPanel.instance` 与 `SetActive(false)`、拓展舱地板/立墙须拆体及 IMGUI 字体与右侧避让法则 (`ZedRV v2.0.0`, 实机排查与 Cecil 实证 · 2026-11-25)
- **实证来源**：结合 `v2.0.0` 二次实机验收反馈（车顶前半区过不去、拓展舱人物压在外墙前、全局按建造失效、IMGUI 中文呈 `口口` 且与左上角 F4 调试条重叠）以及 `Mono.Cecil` 扫描 `BuildPanel` / `ConstructionPanel` 所获一手依据。
- **四大核心实战铁律**：
  1. **《隔离区》现代建造系统主面板是 `ConstructionPanel`（非 `BuildPanel`），绝对禁调 `BuildPanel.instance` 与 `SetActive(false)`**：
     - 在全局变量轮询里读取 `BuildPanel.instance` 会瞬间触发懒加载实例化（详见 `10.1`），把未初始化的旧版空白全屏面板激活并锁死 `IsBlockedByUI()`；再紧接着对其 `gameObject.SetActive(false)` 则会把原生状态彻底搞残，导致随后无论是 `BuildPanel` 还是新版 `ConstructionPanel` 均无法正常开闭，全局所有地面建造瞬间失效！
     - **正确解法**：正式挂载 `ConstructionPanel.OpenPanel` 与 `BuildPanel.OpenPanel` Prefix，在车内/车顶返回 `false` 切自制 3D 装修，地面 100% 放行；全局轮询只读取静态底层字段 `ConstructionPanel._instance`（需同时判 `built && activeInHierarchy`）与 `BuildPanel._instance`，关闭只允许调用 `ClosePanel()`。
  2. **3D 拓展舱（带独立木地板 + 三面立墙）必须拆分节点做逐墙深度分拣**：
     - 若把拓展舱木地板和前/后/外 3 面立墙合进同一 `.tmesh`，整个拓展舱只能被死锁在 Pass 1 背景层——一旦人物走进拓展舱，靠近镜头的拓展舱外墙与端墙就会沉在人物脚后被角色踩穿。
     - **正确解法**：建模导出时拆出 `*_floor`（不进墙表，永驻 Pass 1 脚底）与 `*_wall_front` / `*_wall_back` / `*_wall_outer`（与 `shutters_sl/sr` 一起登记各自中心 BP 坐标与所属 `Zone`），在 `RenderDualLayerSandwich` 中调用 `GetCameraDepthForBp(w.CenterBp, w.Zone)` 实时参与深度分拣。
  3. **多级落差 3D 车顶须按纵向分段返回地板高度，3D 网格须对齐角色 `sortingLayerID`**：
     - 重型房车尾部花纹平台 (`z=1.90`) 与主顶平顶 (`z=1.99`) 存在 `9cm` 落差，须提供 `GetRoofFloorZAtBpY(bpY)` 供角色落足、射线拾取与 3D 家具/网格共同对齐；半透家具虚影 (`Sprites/Default`) 在离线 RT 中必须绑定 1×1 白贴图防渲染缺失。
  4. **自制 `IMGUI` 面板必须绑定 `ToolSelectPanel.GetFont()` 且右侧中部停靠**：
     - Unity 默认 `GUI.skin` 不含中文字库，不绑定 `ToolSelectPanel.GetFont()` 汉字全显示为 `口口`（若初始化早于字体就绪须在拿到非空字体后回填刷新各 `GUIStyle`）；此外面板停靠左上角会直接撞上 `ZedDevToolkit` 的 `[F4 测试调试台]` 悬浮条，应统一靠右中部停靠 (`Screen.width - panelW - 38f`)。
- **标准实现 (`ZedRV v2.0.0` Stage 4.0.2)**：见 `build_rv_hd_assets.py`、[`Rv3DMeshBuilder.cs`](../mods/ZedRV/src/Rv3DMeshBuilder.cs)、[`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs)、[`Rv3DFurnitureManager.cs`](../mods/ZedRV/src/Rv3DFurnitureManager.cs)、[`RvManager.cs`](../mods/ZedRV/src/RvManager.cs)、[`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs) 与 [`Rv3DDecorateMode.cs`](../mods/ZedRV/src/Rv3DDecorateMode.cs)。

### 15.77 IL2CPP 下 `HarmonyPrefix` 禁配 `ref <Il2CppObject> __result` 吞返回值陷阱、与大型 3D 载具 `Layer 0` 动态外廓碰撞壳 + 360° 景深排序解法 (`ZedRV v2.0.0`, 实机视频定位与 Cecil 实证 · 2026-11-25)
- **实证来源**：结合 `v2.0.0` 实机录像与截图反馈（地上点击任意 2D 建筑【开始建造】后蓝图虚影瞬间消失、人从车外会直接走穿进车头引擎盖、车外前后遮挡排序反向），以及 `Mono.Cecil` 对 `BasicVehicle` 碰撞/渲染字段核查所得一手依据。
- **三大核心实战铁律**：
  1. **IL2CPP HarmonyX 下绝对禁止对返回 `Il2CppObject`（引用类型）的原生方法挂载带 `ref T __result` 的 `HarmonyPrefix`**：
     - 即使 Prefix 逻辑完全返回 `true` 不做任何拦截，在返回引用类型（如 `TerrainObject GameController.BuildTerrainObject(int)`）的 `HarmonyPrefix` 参数列表中声明 `ref TerrainObject __result`，会导致 HarmonyX IL2CPP 跳板在回传原生返回值时把 `__result` 吞成 `null`——从而让游戏内所有 2D 家具点【开始建造】后虚影直接消失！
     - **正确解法**：禁止 `ref <Il2CppObject> __result` 出现在任何可能 `return true` 的 Prefix 中（全仓检查同理规避）；入口拦截交给 `ConstructionPanel.OpenPanel` / `BuildPanel.OpenPanel`（`void`）Prefix，落位禁止由 `TerrainObject.CanPlace`（返回 `bool` 值类型）Postfix + `PlaceTerrainObject` 无 `__result` Prefix 处理。
  2. **大型长体 3D 载具的真实外廓碰撞须挂 `Layer 0 (Default)` 动态 `BoxCollider2D`，不可撑大原版载具行走胶囊**：
     - 若直接把原版 `BasicVehicle.vehicleCollider2D`（处于载具层，会与树木/围墙/路面障碍物理碰撞）拉大到 6.4 米重卡全长，开车极易在林间路口卡死；但若保留小胶囊，车头/车尾外廓全是空气墙，玩家站车外能走穿车头。
     - **正确解法**：保持原版小型驾驶碰撞胶囊不变，在载具下挂载 `Layer 0 (Default)` 子物体 `BoxCollider2D`（依据实证 Physics2D 矩阵，Layer 0 仅阻挡 `CharacterCollider` Layer 10 与 `Pet` Layer 30，绝不撞树撞墙）；每帧由 `CabinBpToWorld2D` 动态测算出当前朝向与真实 2D 世界宽高和旋转角（同步重型展开态左右拓展舱双翼碰撞箱），并在玩家进舱/上车顶时执行 `Physics2D.IgnoreCollision`。
  3. **车外 360° 遮挡与半透不能只靠单一中心 `Y` 坐标判断，应按 3D 脚印最近点相机深度动态切 `sortingOrder = ±18`**：
     - 长车身（尤其斜向 48° 停放时）只对比 `player.y > vehicle.y` 会让站在车头/车尾前方的角色反被车体挡住或错发半透。正确做法是通过 `TryWorld2DToCabinBp` 将玩家坐标投影回车身 BP 平面，钳位到车身（含展开拓展舱）脚印矩形得到最近点 `(cx, cy)`，对比玩家与 `(cx, cy)` 的 `GetCameraDepthForBp`：玩家在车后方（深度更大）时置车体 `sortingOrder = +18` 并在距边 `<= 2.4m` 时开 `CircleTransparencyHole`；玩家在车前侧时置 `sortingOrder = -18` 确保人永远露在车身前。
- **标准实现 (`ZedRV v2.0.0` Stage 4.0.3)**：见 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs)、[`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs) 与 [`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs)。

### 15.78 URP 2D 禁止裸 `AddComponent<Light2D>()`：缺少 `m_ApplyToSortingLayers` 会在 `Render2DLightingPass` 每帧空引用冻结画面（2026-11-25 实锤）
- **实机故障现象**：玩家在房车摆放 3D 探照灯 / 琥珀壁灯或载入含灯存档后，游戏画面彻底卡死定格（不闪退，但主相机不再刷新画面）；检查 `Player.log` 可见从首个有灯帧起连续抛出 **4,022 次** `NullReferenceException` at `UnityEngine.Rendering.Universal.Light2D.GetTopMostLitLayer ()` → `RendererLighting.CanCastVolumetricShadows` → `Render2DLightingPass.Execute`。
- **根本原因**：`new GameObject().AddComponent<Light2D>()` 生成的裸灯光组件默认 `m_ApplyToSortingLayers == null`（或空数组）。一旦 `Light2D` 激活进入 URP 2D 光照渲染管线，`GetTopMostLitLayer()` 直接因空引用中断当前帧整个 `Render2DLightingPass`，表现为全屏死锁卡住。若模板灯（如 `player.handFlashLight`）在读档初始化瞬间尚未就绪时盲目回退到裸 `AddComponent<Light2D>()`，也会触发同等卡死。
- **工程避坑规范**：
  1. **严禁直接裸 `AddComponent<Light2D>()`**：必须从合法在役模板灯（`playerCharacter.handFlashLight` 或场上 `BasicVehicle.headlight_Left/Right` 的 `Light2D`）克隆；克隆条件必须严格校验 `m_ApplyToSortingLayers != null && m_ApplyToSortingLayers.Length > 0`。
  2. **先失活再清组件与子树**：`Instantiate(refL.gameObject)` 后第一时间 `SetActive(false)`，剥离多余子物体和非 `Transform/Light2D` 组件，显式同步 `blendStyleIndex`、`lightOrder` 与 `m_ApplyToSortingLayers`；对全向壁灯还需显式把 `pointLightInnerAngle / pointLightOuterAngle` 重置为 `360f`（防继承手电筒光锥角）。
  3. **延迟补建 + 启用前防呆**：初始化瞬间若所有模板灯都未就绪，直接 `return` 暂不创建，等待每帧 `Tick` / `SyncAllVisualsAndAnchors` 轮询到模板灯就绪后再补建；每次激活灯光前若检测到 `m_ApplyToSortingLayers == null || Length == 0` 必须强迫关停并销毁。
- **标准实现 (`ZedRV v2.0.0` Stage 4.0.4)**：见 [`Rv3DFurnitureManager.cs`](../mods/ZedRV/src/Rv3DFurnitureManager.cs) 与 [`RvFurnitureSystem.cs`](../mods/ZedRV/src/RvFurnitureSystem.cs)。

### 15.79 禁止对 `MapController.GenerateChunk(Vector2Int)` 挂 Harmony 补丁 + 自然生成体必须用有符号区块中心局部坐标（2026-11-25 实锤）
- **实机故障现象**：玩家在地面打开建造面板点击【开始建造】任何建筑/蓝图（如 `889550` 重装泰坦总装龙门架、原版木墙等）时，建造蓝图刚拿在手里就会瞬间消失无法放置；`Player.log` 同时报错 `地形物体没有对应的地块 TerrainObjectAttr ID : ...` 与 `添加物体时出现错误 没有对应的chunk`，`BepInEx\LogOutput.log` 连续抛出 `COMException (0x80004005): 未指定的错误` at `InterfaceMarshaler.ConvertToManaged` ← `DMD<MapController::GenerateChunk>`。
- **根本原因（二进制 + 日志双实锤）**：
  1. 在 Unity 2023 IL2CPP 下，对返回原生/托管混淆类型且含复杂返回链路的 `MapController.GenerateChunk(Vector2Int)` 挂载 Harmony Postfix 时，HarmonyX 生成的 `DMD<MapController::GenerateChunk>` 跳板会在 `InterfaceMarshaler.ConvertToManaged` 抛出 `0x80004005`（`E_FAIL`），导致新区块生成被中断、内存中与磁盘 `Chunks\` 上缺失对应 `.chunk` 文件（如玩家站位 `(7, 1)` 缺 `7_1.chunk`）。
  2. 反汇编 `GameController::BuildTerrainObject` (`0x1811FDD80`) 与 `TerrainObject::LiftTerrainObject` (`0x1805C9990`) 证实：刚点击建造生成蓝图虚影时，引擎立即以角色位置查询 `MapController.GetChunkCoordinateByPosition` → `ChunkDataManager.LoadChunkData(coord)`；一旦当前站位区块因 `GenerateChunk` 崩溃而返回 `null`，`LiftTerrainObject` 在 `0x1805CA48C` 报错并直接 `UnityEngine.Object.Destroy(gameObject)` 销毁手中蓝图！
  3. **次生连锁坑**：在世界自然物生成逻辑中若仍沿用 `[2 .. chunkWidth - 2]` 正数局部坐标（而非 Pitfall 15.34 实证的以区块中心为原点的有符号整数 `[-halfW + 1 .. +halfW]`），会产生越界落入未生成邻块的世界坐标，刷爆 `添加地形物体时出现错误 不存在的地块`。
- **工程避坑规范**：
  1. **严禁 Harmony Patch `MapController.GenerateChunk(Vector2Int)`**：全仓所有模组均不得对该方法挂载前缀/后缀；按区块触发的新内容生成统一放在 `ChunkDataManager.LoadChunkData`（仅限已落盘/合法返回途径）、`BasicChunk.Init` Prefix 或主线程对 `mc.currentChunkList` 中 `bc.initCompleted && bc.chunkData != null` 区块的幂等扫描（通过 `cd.GetProperty(...)` 幂等锁防重）。
  2. **区块内自然物局部坐标必须使用有符号中心坐标**：随机采样范围须以 `halfW = cw / 2`、`halfH = ch / 2` 为界，采样 `[-halfW + 3 .. +halfW - 3]`，确保 `wx = chunk.coordinateX * cw + lx + 0.5f` 与 `tod.localCoordinateX = lx` 始终严格落在本区块境内。
- **标准实现 (`ZedIndustry v1.0.12` / `ZedNemesis v0.5.6`)**：见 [`ZedIndustryPlugin.cs`](../mods/ZedIndustry/src/ZedIndustryPlugin.cs)、[`IndustryWorldGen.cs`](../mods/ZedIndustry/src/IndustryWorldGen.cs) 与 [`ZedNemesisPlugin.cs`](../mods/ZedNemesis/src/ZedNemesisPlugin.cs)。

### 15.80 严禁对含精确 `Il2CppObjectBase` / 接口参数目标挂 Harmony 补丁：绕过 `IntPtr` 映射触发 `InterfaceMarshaler` 硬闪退（2026-11-25 实锤）
- **实机故障现象**：移除 `MapController.GenerateChunk` 阻塞后，读档生成首个缺失区块瞬间进程直接硬闪退，无托管日志与 Unity Crash 目录；Windows 应用程序日志 `EventID 1026` 实锤抛出未处理异常 `System.Runtime.InteropServices.COMException (0x80004005)` at `System.StubHelpers.InterfaceMarshaler.ConvertToManaged`（`0xe0434352`）。
- **根本原因（IL2CPP 源码级反汇编实锤）**：
  1. 对 `BepInEx\core\Il2CppInterop.Runtime.dll` 的 `TrampolineHelpers.NativeType(Type)` 检查可见，其仅使用 **`type.IsSubclassOf(typeof(Il2CppObjectBase))`** 判定是否把原生对象参数/返回值降级为 `IntPtr`；而 C# 中 `typeof(Il2CppObjectBase).IsSubclassOf(typeof(Il2CppObjectBase)) == false`！
  2. 因此，当目标原生方法在 `Interop` 中的参数或返回值类型**精确等于 `Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase`**（典型如 `MapController.GenerateMainRoadWrecks(ChunkData, Il2CppObjectBase surf, Il2CppObjectBase crossing, ...)` 的 `surf` 与 `crossing`）、`System.Object`、`Il2CppSystem.ValueType` / `System.ValueType` 或接口类型时，HarmonyX Reverse P/Invoke 跳板委托会直接把未转化的基类/接口类型暴露给 CoreCLR COM `InterfaceMarshaler`，原生一进入该方法就在任何托管 `try/catch` 之前直接 `E_FAIL` 杀进程。
  3. **遮蔽与引爆链条**：此前 `MapController.GenerateChunk` 被 `ZedIndustry` / `ZedNemesis` 钩炸而从未执行到内部的 `GenerateMainRoadWrecks`，该定时炸弹一直被掩盖；Stage 4.0.5 放行 `GenerateChunk` 后首次执行 `GenerateMainRoadWrecks` 立即引爆闪退。
- **工程避坑规范与永久门禁解法**：
  1. **严禁对含 `Il2CppObjectBase` / `System.Object` / `Il2CppSystem.ValueType` / 接口参数或返回值的目标方法挂 Harmony Patch**：对全仓 11 个在役 Mod DLL 扫描证实其余模组均无此问题；原 `GenerateMainRoadWrecks` 的路中废车清理/让道逻辑改用纯 C# 幂等方法 [`RoadDrivingComfortPatches.ThinRoadWrecksInChunk`](../mods/ZedRoadFix/src/RoadDrivingComfortPatches.cs)，挂载到 0 参数安全的 `BasicChunk.Init` Prefix 中按 `zrf_wreck_v1` 属性锁与 `GetRoadIDByPosition` 精准清洗路中废车残骸；同步将 `OnGenerateRoadV2AccidentPointsPrefix(ref List<Vector2> __result)` 改为无 `ref` 的 `Postfix`（遵循 `15.77`）。
  2. **永久构建门禁**：在 [`build_roadfix.ps1`](../mods/ZedRoadFix/src/build_roadfix.ps1) Stage-2 Mono.Cecil 检查中新增 `EXACT_BASE_MARSHAL_TARGETS` 硬拦截规则，编译期自动拒绝任何含精确 `Il2CppObjectBase` / `System.Object` / `ValueType` / Interface 参数或返回值的 `[HarmonyPatch]` 目标。
- **标准实现 (`ZedRoadFix` Stage 4.0.6)**：见 [`RoadDrivingComfortPatches.cs`](../mods/ZedRoadFix/src/RoadDrivingComfortPatches.cs)、[`RoadLegacyAndNemesisBridge.cs`](../mods/ZedRoadFix/src/RoadLegacyAndNemesisBridge.cs) 与 [`build_roadfix.ps1`](../mods/ZedRoadFix/src/build_roadfix.ps1)。

### 15.81 原版 `BasicVehicle` 独立 `vehicleQuadObj` 与 `interactAnchor` 未清理导致拆解后残留洋红方块与幽灵登舱卡死 (`ZedTitanMech`, 实机截图与源核实证 · 2026-11-26)
- **实机故障现象**：在龙门架对机甲点击【整机拆解】回收模块后，地面保留一大块纯洋红色（`#FF00FF`）正方形贴图错误块，且仍弹出 `[F] 登舱驾驶 / [Y] 检视机甲 / [Q] 战术货舱` 菜单；玩家点击 `[F] 登舱驾驶` 后进入半销毁幽灵载具导致操作卡死无法下车。
- **根本原因**：
  1. 原版 `BasicVehicle` 的呈现面片 `v.vehicleQuadObj`、交互锚点 `v.interactAnchor`（`InteractManager` 注册的载具菜单绑定在此锚点而非 `v.gameObject` 上）与 `v.vehicleModel` 可能以独立或同级外挂形式存在，且 `RemoveInteract(v.gameObject)` 不会注销挂在 `v.interactAnchor` 上的交互条目。
  2. 直接调用 `Destroy(v.gameObject)` 会先触发 `TitanMechAttachment.OnDestroy()` 销毁自定义 `_quadMat` 与 `_mechRt`，若 `v.vehicleQuadObj` 渲染器未提前关停/销毁，它仍带着已销毁的材质继续绘制从而表现为大块洋红色错误着色块；同时交互锚点残留引起幽灵登舱卡死。
- **工程避坑规范**：
  1. **标准载具清除顺序（逐项 `try/catch` 隔离，禁止单一大 `try` 一错全跳）**：先加入会话黑名单 `_disassembledVehiclePtrs` 并调 `v.OnPlayerExitRange()` → 从 `InteractManager` 清理 `v.interactAnchor`、`v.gameObject` 与扫描 `interactObjectDataList` 中所有 `BasicVehicle.FindByInteractAnchor` 归属条目 → 关闭 `v.vehicleCamera`（置空 `targetTexture` 并从 `s_vehicleCameraOwner` 移除）→ 在材质释放前禁用并销毁独立的 `v.vehicleQuadObj`、`v.vehicleModel`、`v.interactAnchor` 与碰撞器 → 从 `playersVehicles`、`currentChunk` 及全活跃 `BasicChunk` 移除 `VehicleData` 并从 `s_liveVehicles` 移除 → `RestoreHiddenVehicleRenderers()` → `SetActive(false)` 后再 `Destroy(v.gameObject)`。
  2. **双向销毁与进入兜底**：`TitanMechAttachment.OnDestroy()` 释放 `_quadMat`/`_mechRt` 前须先置空相机 `targetTexture`、关闭 `GetQuadMeshRenderer()` 并隐藏 `vehicleQuadObj`；同时在 `HumanCharacterController.GetInVehicle` Prefix 拦截已拆解或零血/失活载体。
- **标准实现 (`ZedTitanMech Stage 2B-18`)**：见 [`TitanMechManager.cs`](../mods/ZedTitanMech/src/TitanMechManager.cs)、[`TitanMechAttachment.cs`](../mods/ZedTitanMech/src/TitanMechAttachment.cs)、[`TitanFactoryUI.cs`](../mods/ZedTitanMech/src/TitanFactoryUI.cs) 与 [`ZedTitanMechPlugin.cs`](../mods/ZedTitanMech/src/ZedTitanMechPlugin.cs)。

### 15.82 `CapsuleCollider2D.direction` 被 Unity 2023.1.18f1 IL2CPP 裁剪，以及载具 3D 外壳动态贴合原版碰撞层的规范（ZedRV Stage 5.0 实证）
- **症状 / 门禁拦截**：在同步原版 `BaseVehicle.vehicleCollider2D`（`CapsuleCollider2D`）尺寸时，直接读取 `cap.direction == CapsuleDirection2D.Horizontal` 会在 Mono.Cecil 安全门禁触发 `STRIPPED_UNITY_CALLS=1`（`UnityEngine.CapsuleCollider2D::get_direction()`），因为官方游戏在发布裁剪中保留了 `size`、`offset`、`enabled` 等成员而裁掉了 `get_direction()`，运行到该分支会在 IL2CPP 下直接抛异常或闪退。
- **正确做法**：直接读取 `Vector2 curCap = cap.size; bool horiz = curCap.x >= curCap.y;`，根据现有胶囊长宽比判定主轴朝向后再回写 `cap.size = horiz ? new Vector2(cl, cw) : new Vector2(cw, cl);`，完全绕开 `CapsuleCollider2D.direction` 裁剪属性。
- **外围 3D 碰撞参与原版物理撞击**：自建 3D 外壳 `BoxCollider2D`（如 `_hullColGo`、`_slideColLeftGo`、`_slideColRightGo`）如果停留在默认 `Layer 0`，不会触发原版 `VehicleCollisionHandler` 撞击判定。必须赋予与原版载具一致的物理层（`ResolveVehiclePhysicsLayer()`），并把碰撞尺寸与中心严格对齐真实 3D 建模长度（含重型加长、防撞杠/尖刺伸出与拓展舱左右展开偏移），同时对进舱/上顶/坐炮塔状态下的本车玩家开启忽略碰撞。
- **标准实现 (`ZedRV` Stage 5.0)**：见 [`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs)（`EnsureAndSyncExteriorHullColliders`）、[`RvRoofTurretSystem.cs`](../mods/ZedRV/src/RvRoofTurretSystem.cs) 与 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs)（`OnRvHitTerrainObjectPostfix`、`HumanCharacterController.OnHit` Prefix、`GOAPAgent` 威胁感知过滤）。

### 15.83 自定义速度/步进载具撞毁原版物与《废土重工》原版树需走 `OnHitTerrainObject` 通道（`ZedTitanMech Stage 2B-20` 实证 · 2026-11-26）
- **实测依据（`Assembly-CSharp.dll` Cecil + `ZedIndustry` / `ZedRV` / `ZedTitanMech` 源码核验）**：
  1. `BasicVehicle.realVelocity` 具 `get/set`，而 `BasicVehicle.speedFloat` / `displaySpeedFloat` / `rigidVelocity` 为只读属性（切勿写入，否则编译报错）。若自定义动力学载具（如双足/履带机甲）跳过原版 `UpdateDynamics` 而仅改 `rb.velocity`，需同时回写 `_vehicle.realVelocity`，否则草地压平判断和外部速度读取会落空。
  2. 《废土重工》(`ZedIndustryPlugin.cs` L814–840、`IndustryHarvestOverhaul.cs` L509–520) 在 `VehicleCollisionHandler.OnHitTerrainObject` 上挂载了 `Prefix (BeginVehicleTerrainHit -> _vehicleHitDepth++)` 与 `Finalizer (EndVehicleTerrainHit -> _vehicleHitDepth--)`，并在 `TerrainObject.OnHit` Prefix (`OnTreeHitPrefix`) 规定**仅当 `_vehicleHitDepth > 0 && !IndustryCatalog.TreesById.ContainsKey(attrId)` 时才放行载具整发撞击伤害**（避免被砍树百分比规则压成每次 `6.5%` 刮痧）。
- **标准解法**：
  - 严禁在 `FixedUpdate`/外部单独直接对树调用 `to.OnHit(...)` 绕开 `VehicleCollisionHandler.OnHitTerrainObject`。
  - 在 `VehicleCollisionHandler.OnHitTerrainObject` Prefix 护住 `TerrainObject_Ore` 矿脉，在其 Postfix 内按 `ZedRV` 同款白名单（排除 `isPlayerBuilt`、`objectAttrId >= 800000`、`isProductionObject` 与矿脉）放行对原版自然树与 `destructible && defaultHP <= maxCrushHp` 物体的摧毁伤害；对步进/履带等低速载具，在 `OnCollisionEnter2D`/`OnCollisionStay2D` Postfix 内做前向点积与冷却防抖后，通过加递归锁的 `handler.OnHitTerrainObject(col, pushForce, pushMag)` 正式走通原版及《废土重工》联合链路。
- **标准实现 (`ZedTitanMech Stage 2B-20`)**：见 [`TitanMechAttachment.cs`](../mods/ZedTitanMech/src/TitanMechAttachment.cs)（`ApplyStepperPhysics` / `TryGetActivePushVelocity` / `HasHeavyRamChassis` / `OnCrushedTerrainObstacle`）与 [`ZedTitanMechPlugin.cs`](../mods/ZedTitanMech/src/ZedTitanMechPlugin.cs)（`OnMechHitTerrainObjectPrefix/Postfix`、`TrySyntheticMechTerrainCrush`）。

### 15.84 原版“普通石头” (`id=49`, `Rock`) 同样挂载 `TerrainObject_Ore`，车辆撞击放行时必须区分矿脉与钳制 `curHp`（`ZedIndustry` + `ZedRV` + `ZedTitanMech` · 2026-11-26）
- **资产与源码实证（`resources.assets` + `TerrainObject_Ore.OnHit`）**：
  1. 原版野外大石头在 `resources.assets` 中的属性为 **`id=49`, `chineseName="石头"`, `englishName="rock"`, `spriteName="Rock"`, `defaultHP=1600`**，在场景里实际同样挂有 `TerrainObject_Ore` 组件（`oreItemIdAry` 只含 `2` 号石块），与五大矿脉（铁 `50` / 铜 `51` / 硝 `52` / 硫 `650` / 盐 `651`）及工业矿脉（`889601..889606`）共享 `TerrainObject_Ore` 类型。若只用 `TryCast<TerrainObject_Ore>() != null` 护矿，会把普通石头一并锁死导致所有载具都撞不动石头。
  2. 放行普通石头给载具撞碎时，仍会走入原版 `TerrainObject_Ore.OnHit`；受限于第 `4` 章已实锤的负血量溢出刷矿机制，如果撞击直接传入 `curHp + 80f` 这类超额伤害，`oldHp - m_damage` 为负会凭空多喷额外石块。
- **工程避坑规范**：
  - 使用细粒度 `IsVanillaPlainRock` 精确匹配 `id == 49` / `Rock*` / `石头` / 纯石块 `oreItemIdAry == {2}`，且显式排除 `isPlayerBuilt`、`objectAttrId >= 800000`、`isProductionObject`、`Ore_*` 与原版 5 大矿脉（`50/51/52/650/651`）；矿脉拦截统一使用 `IsProtectedOreObject = IsAnyOre && !IsVanillaPlainRock`。
  - 对普通石头一撞即碎时，`to.OnHit(...)` 与 `OnOreHitPrefix` 均必须将 `m_damage` 严格对齐并钳制在 **`<= to.objectData.hp`**（`curHp`），确保干净碎石不触发负血刷石块。
- **标准实现 (`Stage 2B-21`)**：见 [`IndustryHarvestOverhaul.cs`](../mods/ZedIndustry/src/IndustryHarvestOverhaul.cs)、[`ZedIndustryPlugin.cs`](../mods/ZedIndustry/src/ZedIndustryPlugin.cs)、[`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs) 与 [`ZedTitanMechPlugin.cs`](../mods/ZedTitanMech/src/ZedTitanMechPlugin.cs)。

### 15.85 IL2CPP `Il2CppSystem.Nullable<T>` 引用判空铁律 & 严禁每帧用视觉投影修改 `Rigidbody2D` 碰撞体引发抽搐死循环（ZedRV Stage 5.1.1 实证）
- **实机故障现象**：坐进房车驾驶座瞬间，车身持续高速左右前后高频抽搐乱晃、游戏掉至 30 帧卡顿，且新仪表盘右下区域不刷新。
- **双根因实证**：
  1. **IL2CPP `Nullable<T>` 空引用刷爆日志掉帧**：在 `Il2CppInterop` 中，原版 `Il2CppSystem.Nullable<Vector2>`（如 `VehicleAutopilot.destination`）是托管**引用包装类型**而非 C# 值类型！当尚未在地图设标点时，`ap.destination == null`。直接写 `ap.destination.HasValue` 必抛 `NullReferenceException`；在每帧 `Update` 里抛异常并无节流写入 `BepInEx\LogOutput.log`（数秒内连刷 3,000+ 行），直接把主线程 I/O 拖到 30 帧，同时打断同一函数后续 UI 刷新逻辑。
  2. **刚体子级每帧随视觉晃动反哺物理碰撞体引发 Box2D 震荡**：`BasicVehicle` 自身视觉投影（`vehicleQuadObj` / `vehicleCamera`）会叠加原版车体悬挂晃动 `bodySway`。若在 `LateUpdate` 中每帧把包含 `bodySway` 偏移的世界投影框写入挂在 `Rigidbody2D` 节点上的物理碰撞器（还设到了载具碰撞层）或每帧修改 `vehicleCollider2D.size`，Box2D 每帧重算惯量/重构 fixture 并将碰撞反作用力传回车身，又被 `bodySway` 放大并再次传回，形成高频剧烈抽搐死循环。
- **工程避坑铁律**：
  1. **读取任何 IL2CPP `Nullable<T>` 属性前必须判非空**：一律写成 `nullableObj != null && nullableObj.HasValue` 搭配异常守卫；高频每帧轮询函数必须做**单次或 ≥5 秒的日志打印节流**，绝不允许未节流的每帧 `LogWarn`/`LogError`。
  2. **载具主物理碰撞体稳态一次定型 + 辅助围挡脱离 `Rigidbody2D`**：主 `CapsuleCollider2D`（`vehicleCollider2D`）与 `vehicleSize` 只在初始化与装备改动时按固定比例一次写入，行驶中禁止每帧改写尺寸；自建外围防穿墙 `BoxCollider2D` 必须脱离 `Rigidbody2D` 父节点并保持在 `Layer 0`（Default 仅挡步行人物），一旦上车、发动引擎或车辆移动中即自动停用，仅在停稳熄火时开启。
- **标准实现 (`ZedRV` Stage 5.1.1)**：见 [`RvDashboardHud.cs`](../mods/ZedRV/src/RvDashboardHud.cs)、[`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs)（`SyncPrimaryVehicleColliderIfNeeded` 与 `EnsureAndSyncExteriorHullColliders`）、[`RvManager.cs`](../mods/ZedRV/src/RvManager.cs) 与 [`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs)。

### 15.86 `InventoryData.RemoveItems(int, float, List<InventoryData>)` 静态签名陷阱与 `ItemAttr.ItemName_EN` 只读属性避坑（`AETerminal v2.1.0` Cecil 实证 · 2026-11-26）
- **实证来源（`Assembly-CSharp.dll` Mono.Cecil + Roslyn 构建校验）**：
  1. **`InventoryData.RemoveItems` 存在实例与静态两套同名重载**：`RemoveItems(int, float)` 为实例方法，而 3 参数重载 `RemoveItems(int, float, Il2CppSystem.Collections.Generic.List<InventoryData>)` 为 **`static` 静态方法**。若为后者编写 Harmony 补丁并习惯性传入 `InventoryData __instance`，Cecil/Harmony 审计会触发 `[STATIC HAS __instance]` 失败并导致补丁挂载报错。应去除 `__instance`，改用参数槽位 `Il2CppSystem.Collections.Generic.List<InventoryData> __2` 遍历受影响的容器列表。
  2. **`ItemAttr` 英文属性仅提供只读 Getter**：`ItemAttr.ItemName_EN` 与 `ItemAttr.ItemDescription_EN` 仅有 `get_*`（而只有 `TerrainObjectAttr` 才提供可写的 `chineseName`/`englishName` 字段）。模组在运行时动态构建自定义 `ItemAttr` 时，切勿赋值 `.chineseName`、`.ItemName_EN` 或 `.ItemDescription_EN`，而应写入可读写的 `itemName`、`modLocaleName`、`itemName_Runtime` 与 `itemDescription`、`modLocaleDescription`、`itemDescription_WithLanguage`。
- **标准实现 (`AETerminal v2.1.0`)**：见 [`AETerminalStorageCells.cs`](../mods/AETerminal/src/AETerminalStorageCells.cs)（`OnMeCellRemoveItemsListPostfix` 与 `EnsureStorageCellsInjectedImmediate`）。

### 15.88 终端影子窗口内拖放换弹匣 / 装弹 / 装配件 / 换电池的“原件状态回写”陷阱（`AETerminal v2.1.0` `LibCpp2IL` 反汇编实证 · 2026-11-26）
- **实机故障现象（玩家 `星绪夜` 反馈）**：在智能终端窗口内，把终端里的弹匣直接拖到终端里的一把枪上更换弹匣时，仓库里的弹匣消失、枪没换上新弹匣，而玩家背包多出一个原枪上的旧弹匣。
- **反汇编根因实证（`BasicItemUI::DropOn_Default` `+0x38E8..+0x3C83` / `TryReloadWeaponByDraggingAmmo` / `TryInstallAttachmentOnWeaponSlot`）**：
  1. 原版拖放更换弹匣、拖弹上膛、拖放配件或电池时，会在原地直接修改目标 `ItemData` 影子副本的内部属性（`properties` / `itemPropertyPairs` / 涂装贴花 / 液体 / 耐久等），同时从 `_windowInv` 移除被拖入的弹匣/配件，并调用 `GameController.TryAddItemToCharacter` 把卸下的旧弹匣放进玩家背包。
  2. 若终端影子窗口的 `ReconcileWindow()` 只追踪“整格消失”、“数量变化”与“子背包内容”，而不对影子物品自身的属性指纹做单机+联机全量检测，就会只删掉真实箱子里的弹匣、漏掉枪械本身已更改的属性，在下一帧 `RebuildWindow()` 时重新克隆未被修改的原枪，表现为“更换失败 + 新弹匣消失 + 旧弹匣被复制到背包”。
  3. 同时注意：**严禁**在同步影子物品副本（`SyncWindowEntryFromOriginal`）时把容器本身 `_windowInv` 错赋给 `entry.Copy.inventoryData`（物品的子背包字段），否则会把扁平武器误当成带子容器条目。
- **标准解法**：在 `RebuildWindow()` 中无论单机还是联机都初始化 `LastSyncedFp = ComputeItemInstanceFingerprint(copy)`（覆盖枪械/载具/ME卡全部单件），并在 `ReconcileWindow()` 检测到指纹变动时调用 `SyncShadowCopyStateBackToReal` 将 `CopyDataFrom` 状态无损写回真实容器原件并同步联机端；同时保留目标原件的 `inventoryCoorAry`、`rotateFlag`、`itemNumberFloat` 与 `inventoryData`。
- **标准实现 (`AETerminal v2.1.0`)**：见 [`AETerminalPlugin.cs`](../mods/AETerminal/src/AETerminalPlugin.cs)（`SyncShadowCopyStateBackToReal`、`SyncWindowEntryFromOriginal` 与 `ComputeItemInstanceFingerprint`）。

### 15.88 纯玩家自建 `TerrainObject` 蓝图 `isPlayerBuilt == false` 漏洞 & 原版工业/人物真实世界比例 PPU 标尺（`ZedIndustry v1.0.13` 实证 · 2026-11-26）
- **实机现象与双根因**：
  1. **未建造蓝图阶段提前弹出 `[F] 操作` / `[Z] 无损打包` 并吞掉原版 `[F] 建造`**：按 `[B]` 拍下纯玩家自建建筑蓝图时，`TerrainObject.objectData.isPlayerBuilt` 初始常为 **`false`**，`craftFinishFlag` 与 `IsBuildFinishApplied` 也为 `false`。若从混合型野生家具照搬 `if (obj.objectData.isPlayerBuilt && !obj.objectData.craftFinishFlag && !obj.IsBuildFinishApplied)`（或取反 `!isPlayerBuilt || craftFinishFlag`），未完工蓝图会因 `isPlayerBuilt == false` **直接绕过拦截**：`InteractManager.AddInteractObjectData` 注入会被提前激活把原版 `[F] 建造` 覆写掉，甚至在未花材料建造前即可拆包退全额造价、并网通电与运行动效。
  2. **重工设备在世界里“矮过玩家腰际”**：64×64 像素硬编码 `PPU = 32f` 后仅 `2.0×2.0 wu`（去留白实际可见高度仅 `1.34~1.81 wu`），而从 `sharedassets0.assets` 实测原版参照物高度为：**玩家身高约 `2.45~2.60 wu`**、原版小工作台 `2.0×2.0 wu`、灯塔发电机 `3.0×2.0 wu`、生化大柜 `I2BioCabinet_0` `2.0×3.81 wu`（`64×122 @ PPU=32`）、大型生物培养罐 `BioLab_Tank_0` `4.0×5.0 wu`（`128×160 @ PPU=32`）、大储油罐 `OilTank_0` `5.33×5.33 wu`（`64×64 @ PPU=12`）、天然椰树/松树 `6.40×12.80 wu`（`128×256 @ PPU=20`）。
- **工程铁律**：
  1. **纯玩家自建建筑（非野外野生刷新物）严禁把 `isPlayerBuilt` 当蓝图守门前提**：统一使用唯一权威函数 `IsMachineBuiltAndReady(TerrainObject obj)`：排除 `!isInUse`、`isDestroyed`、`destroyedFlag`、`isNetUnplacedBlueprint` 与 `isLifted`，再判断 `objectData.craftFinishFlag || IsBuildFinishApplied || objectData.GetProperty(0) == "<MOD_BUILT_TAG>"`；并且在 `OnBuildFinish` Postfix 写入持久化标记后，先调用 `InteractManager.instance?.RemoveInteract(go)` 清掉蓝图旧交互条缓存，再重新注册完工交互与动效。所有 Tick、Automation、Grid/Wire、UI 打开、LosslessPackUp 均须同源走该门禁。
  2. **像素贴图世界比例缩放须“底图 + 分层动效 + 位移步长 + Pivot + 碰撞箱”五位一体同步**：不能只改主图 `PPU` 而把三明治动效层继续硬编码 `32f` 或 `const float px = 1f / 32f;`（否则动效与底图大小错位或悬浮飘出窗框）。推荐按体量分配 `WorldPpu = 15~21`、`PivotY = 0.20~0.26` 对齐接地底边，动画位移使用 `px = 1f / def.WorldPpu`，并同步放大 `colliderSize` 与 `interactRange`。
- **标准实现 (`ZedIndustry v1.0.13`)**：见 [`IndustryCatalog.cs`](../mods/ZedIndustry/src/IndustryCatalog.cs)、[`IndustryMachineRuntime.cs`](../mods/ZedIndustry/src/IndustryMachineRuntime.cs)（`IsMachineBuiltAndReady` / `MarkMachineBuilt`）、[`IndustryMachineAnimator.cs`](../mods/ZedIndustry/src/IndustryMachineAnimator.cs) 与 [`ZedIndustryPlugin.cs`](../mods/ZedIndustry/src/ZedIndustryPlugin.cs)。

### 15.89 原版电熔炉真实 UI 架构 (`MultipleInventoryPanel`)、全工业 UI `Tab` 键防弹出背包铁律 & 2D 动效“静态底图+动件”双影穿帮避坑（`ZedIndustry v1.0.14` 实证 · 2026-11-26）
- **实证来源（`GameAssembly.dll` 反汇编 + `Audit` 极端姿态逐帧审图）**：
  1. **原版电熔炉页面并不是 `FurnacePanel`**：反汇编 `TerrainObject_Production_ElectricFurnace.OpenFurnaceMenu` 与 `TerrainObject_Production_Furnace.OpenFurnaceMenu` 证实，两者均调用 `PlayerPanel.instance.OpenPanel()`（左侧玩家背包）+ `MultipleInventoryPanel.instance.OpenPanel(List<InventoryData>, null)`（右侧上下双/三容器），并在运行中通过 `CommonInventoryPanel.RefreshTitle()` 更新实时进度标题。自定义工业机器可直接使用原生 `TerrainObjectData.inventoryData` / `inventoryData2` 并挂载侧边 IMGUI 控制小窗口，同时用 `MultipleInventoryPanel._instance`（切勿在热路径访问 `.instance`）检测同开同关。
  2. **仅在 `OnGUI` 拦 `KeyCode.Tab` 无法阻止原版打开背包**：`CharacterInput.UpdateCharacterInput` 会在 UGUI/Input 阶段调用 `TryOpenPlayerPanel()`。独占 IMGUI 模态窗若只做 `TryClosePanels` 补丁并在 `OnGUI` 消耗 `Tab`，原版依然会在当帧打开 `PlayerPanel` 背包。必须同步补丁 `CharacterInput.TryOpenPlayerPanel`（`Priority.First` Prefix）与 `CharacterInput.UpdateCharacterInput`（Prefix 中直截 `KeyCode.Tab`/`Escape` 关闭界面并置入短时防抖窗口 `TabSuppressUntil`），而在“伴随原版双容器开启的侧边小窗口”模式下则必须**放行**射线与 `TryOpenPlayerPanel`，只对小窗口自身矩形 (`IsScreenPointOverUI`) 屏蔽点穿，以免锁死原版背包/熔炉拖拽与 `Tab` 一键关闭。
  3. **2D 动效层缺内腔擦除或前后框必现“双排零件重影穿帮”**：只要活动图层存在平移位移 (`dx`/`dy != 0`)，底图原有静态部件就会在部件移开后原样露在背后（形成“背后一个不动的、前面一个在动的”双图穿帮）。
- **工程铁律**：
  1. 凡带有平移动件的机器，**必须具备完整“三明治结构”**：`Base 底图` → `Cavity/Chamber_BG 内腔衬底`（尺寸全覆盖底图静态件移动包络域）→ `Moving 动件`（只向遮挡框内部做单向或限幅移动，连杆需多预留 2~3px 插进遮挡框里）→ `Front_Frame 前景遮罩`（锁死入口/出口/金属框架边界）→ `Glow 开机发光层`（严禁把非移动部件如附属玻璃瓶并入移动图层）。
  2. 交付动效前必须写脚本按**真实 C# 代码里的最大正/负极端位移公式**合成 4x 极端对照图并逐台目视核验，绝不只看静帧或仅看几台样本。
- **标准实现 (`ZedIndustry v1.0.14`)**：见 [`IndustryMachineUI.cs`](../mods/ZedIndustry/src/IndustryMachineUI.cs)、[`IndustryMachineRuntime.cs`](../mods/ZedIndustry/src/IndustryMachineRuntime.cs)、[`IndustryAutomationEngine.cs`](../mods/ZedIndustry/src/IndustryAutomationEngine.cs)、[`ZedIndustryPlugin.cs`](../mods/ZedIndustry/src/ZedIndustryPlugin.cs) 与 `build_machine_anim_layers.py`。

### 15.90 `front_frame` 子串 `"ram"` 误匹配双图撕裂陷阱 & `InventoryFillPicker.IsListable` 内联隔离避坑（`ZedIndustry v1.0.15` 实证 · 2026-11-26）
- **实证来源（实机运行录像复现 + `GameAssembly.dll` 反汇编 + 4 态合成图排查）**：
  1. **文件名关键字子串误伤 `"fRAMe"` 导致整机外壳上下乱跳穿帮**：若 `AnimateRig` 通过 `IndexOf("ram", OrdinalIgnoreCase)` 给液压冲头图层施加位移，而未提前跳过静态遮罩层，所有名为 `anim_*_front_frame.png` 的前景固定外框图层都会因单词 `front_frame` 中恰好包含 `r-a-m` 三字母而被当作冲头上下跳动（与此同时底层 `obj.spriteRenderer` 停在原地，整台机器被撕成双层重影）；且若 `ZInd_AnimRoot` 挂在 `obj.transform` 而非 `obj.spriteRenderer.transform`，遇到原生子节点局部偏移或镜像时会再度整层错位。
  2. **原版 `InventoryFillPicker.IsListable` 未调用 `MatchesSlot`**：反汇编 `GameAssembly.dll` 证实，`InventoryFillPicker` 在弹窗列举候选物品时走 `AddGroupRows -> IsListable(ItemData, InventoryData)`，而 `IsListable` **直接内联重写了 `PassesFeatureLimit + itemFeatureLimit` 检查**，并未转发到 `MatchesSlot`。若仅 Patch `Supports` 与 `MatchesSlot`，自定义工业容器点击空格弹出框依然是空列表；此外已有旧存档序列化过的容器升级到原版 `10×8` 尺寸时，若只在 `needInit` 设 `inventorySizeX/Y`，旧建筑会永久卡死在旧尺寸 `6×4`。
- **工程避坑铁律**：
  1. **动效图层须“锚点紧绑渲染器 + 静态层前置短路 + 下划线精确分词”**：`ZInd_AnimRoot` 必挂 `obj.spriteRenderer.transform` 并每帧同步 `flipX/flipY`；在动画分支开头先显式拦截 `cavity_bg`/`chamber_bg`/`front_frame` 锁死 `localPosition = Vector3.zero`，再以下划线特征 `_jaw`/`_ram`/`_rod` 等匹配活动零件，并在视觉审计时将 **所有图层文件按真实 C# 字符串规则跑四态全量渲染**。
  2. **接管原版点击容器空格筛选必须三件套齐挂 (`Supports` + `IsListable` + `MatchesSlot`)**：用容器 `InventoryData.Pointer` 映射到机器类型后统一走一套输入准入谓词，并在打开 `MultipleInventoryPanel` 后确认 `CommonInventoryPanel.cellGrid` 具备 `InventoryFillPickerTrigger`；容器扩格需在 `!needInit` 分支中检测 `inventorySizeX < targetW || inventorySizeY < targetH` 后立即扩格并调用 `SetOccupyDataDirty()` + `EnsureOccupyData()` 无损扩容老存档。
- **标准实现 (`ZedIndustry v1.0.15`)**：见 [`IndustryMachineAnimator.cs`](../mods/ZedIndustry/src/IndustryMachineAnimator.cs)、[`IndustryMachineRuntime.cs`](../mods/ZedIndustry/src/IndustryMachineRuntime.cs)、[`IndustryMachineUI.cs`](../mods/ZedIndustry/src/IndustryMachineUI.cs) 与 [`ZedIndustryPlugin.cs`](../mods/ZedIndustry/src/ZedIndustryPlugin.cs)。

### 15.91 原版「返回主菜单保存 / 自动保存」绕过 `SaveCurrentGameData` 陷阱 & `TerrainObject` 容器未标脏 `pendingSaveFlag` 丢料避坑（`ZedIndustry v1.0.16` 实证 · 2026-11-26）
- **实证来源（实机存档文件对照 + `GameAssembly.dll` 反汇编）**：
  1. **只 Hook `InGameController.SaveCurrentGameData` 会漏掉 90% 的日常退出保存**：反汇编显示，《隔离区》玩家点“保存并退出到主菜单”走 `InGameController.ReturnToMainMenuWithSave`，自动保存走 `InGameController.AutoSave` / `InGameController.AutoSaveImmediately`，最终存档结构落盘走 `GameDataManager.SaveGameData`，窗口关闭走 `GameController.OnApplicationQuit`（而只有手动选存档列表覆盖时才进 `SaveCurrentGameData`）。若模组外置持久化 `.json` 只挂了 `SaveCurrentGameData`，玩家正常退游重进后文件仍为空或陈旧，导致设备燃烧秒数、加工进度与配置全盘重置。
  2. **外部修改 `TerrainObject` 及其 `InventoryData` 未标脏区块会被区块保存跳过**：若通过自写 Tick 修改非 `TerrainObject_Production` 自建机器的 `inventoryData` / `inventoryData2`、扩格或补写入 `terrainObejctGUID` 而未置位 `obj.currentChunkData.pendingSaveFlag = true`，原版存盘可能跳过未标脏区块，造成物品丢失或与外置 JSON 进度错位（如燃料回档重计）。
- **工程避坑铁律**：
  1. **外置持久化必须“全 6 大保存入口 + `Dirty` 高频定时落盘 + 空世界防覆写守卫”四位一体**：同时 Prefix `SaveCurrentGameData`、`ReturnToMainMenuWithSave`、`AutoSaveImmediately`、`AutoSave`、`GameDataManager.SaveGameData`、`GameController.OnApplicationQuit`；在 `Update()` 每 5 秒 `SaveIfDirty()`；且写入前严格校验 `_loadedWorldKey == GetCurrentWorldKey()` 且非 `"default_world"`，防主菜单空 `_store` 误覆写。
  2. **任何改动 `TerrainObjectData` / 容器内物的时机（含吞料、产料、扩格、关窗、保存前 Flush）均须顺手调用 `currentChunkData.pendingSaveFlag = true`**；同时给状态认领补充 `(AttrId, ZLayer, Pos)` 容错匹配以接回旧档机器。
- **标准实现 (`ZedIndustry v1.0.16`)**：见 [`IndustryPersistence.cs`](../mods/ZedIndustry/src/IndustryPersistence.cs)、[`IndustryMachineRuntime.cs`](../mods/ZedIndustry/src/IndustryMachineRuntime.cs)、[`IndustryMachineUI.cs`](../mods/ZedIndustry/src/IndustryMachineUI.cs) 与 [`ZedIndustryPlugin.cs`](../mods/ZedIndustry/src/ZedIndustryPlugin.cs)。

### 15.92 跨模组后置自然资源生成绕过 `NatVegBuildContext` 占路坑 & `GameController.AddTerrainObject` 源头防刷规范 (`ZedRoadFix v1.0.1`, `GameAssembly.dll` + 跨模组实证 · 2026-11-26)
- **实机故障现象**：已挂载 `ZedRoadFix`（含 `NatVegBuildContext` 路肩退树 + 缝合路面清树），但在主岛游玩时公路中央或路肩上仍不时刷出其他模组（如 `ZedIndustry` 的胶乳松、黑铁木、晶化矿脉）或后置生成树木。
- **根因实证（`ZedIndustry/IndustryWorldGen.cs` + `Assembly-CSharp.dll`）**：
  1. 原版自然树木仅在开图/读档底层管线经 `MapController.NatVegBuildContext` 查静态场 `s_nvRoadDist` 生成，故仅钩 `NatVegBuildContext` **无法约束**其他模组在主线程 `Update` 里按已加载区块执行的后置异步补刷（如 `IndustryWorldGen.TickBackfillScan()` 在 `BasicChunk.initCompleted == true` 后通过 `CanPlaceNaturalObjectAt` 直接调用 **`GameController.AddTerrainObject(TerrainObjectData, Vector3, bool)`**，其仅检查建筑砖块、现有物件、水源、安全区与现有物理碰撞，**从未查询 `MapController.GetRoadIDByPosition`**）；
  2. 此外原版 `ToolType` 枚举实际仅有 `None = 0 / Blunt = 1 / Chop = 2 / Cut = 3 / Dig = 4`（不存在 `Mine`），识别跨模组/原版野生矿石与树障须结合 `terrainObejctGUID` 前缀（注意官方拼写为 `terrainObejctGUID`）、ID 区间、人造物排除词（`Wreck/Car/Crate/Box/Door/Wall/Fence/Sign/...`）及 `spriteName`/`englishName`/`chineseName` 特征词；同时必须保护 `isPlayerBuilt`、带 `inventoryData*` 容器及 `productionData`/`canBeBuilt` 建筑。
- **标准解法 (`ZedRoadFix v1.0.1` · 零改他模双防线)**：
  1. **源头拦刷重抽**：Prefix 拦截 `GameController.AddTerrainObject(TerrainObjectData, Vector3, bool)`（`VA=0x1811FC2A0`, `ICF=1, RET6=False, JCC6=False`），对落在 `GetRoadIDByPosition > 0` 或路肩 `pad` 范围内的非玩家野生树/矿直接返回 `false` 并置 `__result = null`，使上层重抽循环自动把资源改种到路外林地，全图资源零损失；
  2. **存量清理兜底**：在 `BasicChunk.Init` Prefix 幂等清理旧档区块内已占路野生树/矿（玩家基地区块强制 `pad = 0` 且跳过建筑室内格）。见 [`RoadDrivingComfortPatches.cs`](../mods/ZedRoadFix/src/RoadDrivingComfortPatches.cs)（`OnAddTerrainObjectPrefix` 与 `ClearRoadSurfaceNaturalObstaclesInChunk`）。

### 15.93 原版电熔炉 `20×10` 真实容器尺寸、IMGUI 按钮截断防线 & 发电机燃料绿条固定分母锁死陷阱（`ZedIndustry v1.0.17`, `GameAssembly.dll` 反汇编 + 实机截图实证 · 2026-11-26）
- **实证来源（`TerrainObject_Production_ElectricFurnace..ctor` 汇编 `0x1806A47C0` + 实机 UI 截图）**：
  1. **原版电熔炉默认储物格数为 `20 × 10`（非 `10 × 8`）**：反汇编 `TerrainObject_Production_ElectricFurnace..ctor` 显示 `mov dword ptr [rsp+30h], 14h; mov dword ptr [rsp+34h], 0Ah`（即 `defaultInventorySize = (20, 10)`）。自建工业容器若设为 `10 × 8` 会比原版电熔炉窄 ~24%，且挂载在底部的侧边控制小窗宽度随之受限。
  2. **Unity IMGUI `GUI.Button(rect, longText)` 居中裁字与窄栏截断**：当较长多原料配方名直接放进窄居中 `GUI.Button` 时，IMGUI 会直接从左右两端同时切字（如只剩 `i温合炼·军工黄铜...`），甚至隐藏“究竟缺哪种原料”。
  3. **发电机余燃绿条硬编码 `/ 240f` 导致核反应堆（`1800s`）绿条满格假死**：UI 绘制 `Mathf.Clamp01(rec.FuelSec / 240f)` 对 `240s` 柴油/生物质燃料恰好可用，但核反应堆单颗核燃料丸供燃 `1800s`、铀棒 `720s`，从 `1800s` 降到 `240s` 的前 `1560s` 内 `FuelSec / 240f` 始终 `>= 1.0`，画面表现就是数字一直降、绿条却纹丝不动。
- **工程防坑铁律**：
  1. **对齐原版 `20 × 10` 容器 + 扩宽双行左对齐 UI 卡片**：生产机器容器统一采用 `20 × 10`（燃料 `20 × 8`），并在容器正下方展开宽度不低于 `500~540px` 的控制面板；所有含多原料的配方选择器禁止使用居中单行文本 `GUI.Button`，必须改用“空文本 `GUI.Button` 承担点击与高亮底色 + 内部 2 个左对齐 `GUI.Label`（第 1 行配方名、第 2 行带实持数 `have/need` 与缺料标记）”并附带顶部操作指引与失配预警。
  2. **任何倒计时/余燃进度条严禁硬编码单一常量分母**：持久态需同时记录本次加料峰值 `FuelMaxSec`（兼容旧存档通过当前燃料配方表反推 `GetGeneratorMaxFuelSec`），UI 进度比例统一计算 `rec.FuelSec / maxFuel` 并显示 `当前秒/总秒`，确保高能与低能燃料条均严格等比缩减。
- **标准实现 (`ZedIndustry v1.0.17`)**：见 [`IndustryPersistence.cs`](../mods/ZedIndustry/src/IndustryPersistence.cs)、[`IndustryMachineRuntime.cs`](../mods/ZedIndustry/src/IndustryMachineRuntime.cs)、[`IndustryMachineUI.cs`](../mods/ZedIndustry/src/IndustryMachineUI.cs) 与 [`IndustryL10n.cs`](../mods/ZedIndustry/src/IndustryL10n.cs)。

### 15.93.5 `GUI.skin.label` 默认 padding 切腰与被裁 API (`set_clipping`/`get_background`)、图集 `Graphics.Blit` 裁切缓存 & 动效 `base_clean` 代替死黑 `cavity_bg` 避坑（`ZedIndustry v1.0.18` 实证 · 2026-11-26）
- **实机与编译期门禁实证**：
  1. **Unity IMGUI 默认 `GUI.skin.label` 自带上下 `padding/margin` 导致 `18~20px` 高矩形切字“斩腰”**：即便字号仅 `11~12px`，在 `18~20px` 高的标签框里汉字顶部或下半截仍会被切掉；此外 `UnityEngine.GUIStyle::set_clipping` 与 `UnityEngine.GUIStyleState::get_background` 在《隔离区》Unity 2023 IL2CPP `GameAssembly.dll` 中均已被 **Strip（裁剪丢失）**，调用会在 Cecil 门禁中直接拦截或运行期 `MissingMethodException`。
  2. **直接把原版物品 `Sprite.texture` 赋给 `GUIStyle.normal.background` 会画出整张大合图**：原版物品多打包在图集内，且严禁在 IL2CPP 下调用 `GUI.DrawTexture` 传 `texCoords`。若 `sp.textureRect` 小于纹理全尺寸，必须在缓存字典中用 `sp.Pointer` 为键，通过 `RenderTexture.GetTemporary` + `Graphics.Blit(src, rt, scale, offset)` + `RenderTexture.active = rt` + `Texture2D.ReadPixels` + `RenderTexture.ReleaseTemporary` 一次性裁出独立小贴图（已验证上述全部调用在 `GameAssembly.dll` 均未裁剪、`STRIPPED_UNITY_CALLS=0`）。
  3. **2D 动效层 `cavity_bg` 使用不透明深黑块覆盖旧零件会在世界里现“黑框”**：透空钢架类机械应保留原全图供建造预览，另生成挖去旧动件区域并置 `Alpha = 0` 的 `anim_*_base_clean.png` 在建成后替换底图（封闭内腔用机身采样渐变灰铁/半透玻璃），并同步 `lsr.sharedMaterial = hostSr.sharedMaterial` 以匹配游戏昼夜光照。
- **标准实现 (`ZedIndustry v1.0.18`)**：见 [`IndustryMachineUI.cs`](../mods/ZedIndustry/src/IndustryMachineUI.cs)（`ZeroPad` / `GetIconStyle` / `DrawHoverTooltip` / `DrawMasterConsoleModal`）、[`IndustryMachineAnimator.cs`](../mods/ZedIndustry/src/IndustryMachineAnimator.cs)（`base_clean`）与 `rebuild_clean_machine_bases.py`。

### 15.94 原版 `NetSharedInventory.HostNotifyChanged` 仅推送单开箱观察者、`NetChatSync.SendChat` 200 字符截断与客机取物复制 5 重陷阱（`AETerminal v2.1.0`, `GameAssembly.dll` + `LibCpp2IL` 反汇编实证 · 2026-11-26）
- **实机故障现象（玩家 `从前从前O_` 反馈）**：多人联机时队友（客机）从智能仓储终端拿走物品后，物品已进入队友背包，但原仓库内对应物品不消失，形成物品复制漏洞。
- **二进制反汇编与源码 5 重根因实证**：
  1. **`NetSharedInventory.HostNotifyChanged(cKey)` (`0x180D5AD00`) → `HostBroadcast` (`0x180D58D00`) 仅通知正在原版界面打开该箱子的 `HostSession` 观察者**：若队友是通过模组聚合界面或未单独打开对应原版容器面板，`HostNotifyChanged` 对该队友完全不发任何网络包，本地 `TerrainObject.objectData.inventoryData` 永远不会刷新；
  2. **房主容器定位 4 重失配静默丢包**：只依赖 `FindObjectsOfType<TerrainObject>()` + `5s` 全局冷却 + 单一 `G_<terrainObejctGUID>` 键值匹配 + 未用 `CultureInfo.InvariantCulture` 的 `P_` 坐标格式化，只要房主走出基地区块使区块休眠卸载、`5s` 内连拿未缓存新箱、或主客机 `GUID` 与本地化小数点不一致，房主端直接返回 `null` 静默吞掉客机 `TAKE` 请求；
  3. **房主处理完客机 `TAKE`/`ADD`/`VTAKE` 未转发、且 `BeginHostBatchSync()` 吞掉批量广播**：`NotifyContainerOrVehicleModified` 在 `_batchSyncDepth > 0` 时仅将容器记入 `_batchModifiedHostContainers` 提前返回，而 `EndHostBatchSync()` 只调了对未开箱客机无效的 `HostNotifyChanged(cKey)`，导致房主批量存取、拆包与跨箱合并对客机零广播；
  4. **`NetChatSync.SendChat` (`0x180C1E780`) 与 `OnHostReceive` (`0x180C1E3D0`) 存在 `0xC8`（200 字符）硬 `Substring` 截断**：自定义 `__AENET__:` 单包及分片包每条均必须严格控制总长 `<= 190` 字符（推荐单包门限 `<= 186` 字符预留 `H_` 转发头空间）；
  5. **离线区块容器世界坐标换算实证**：反汇编 `NetTerrainSync::FindTodInCachedChunks` (`0x180DC4A20`) 与 `IndexOfMatchingTod` (`0x180DC7430`) 证实，离线区块内物品世界坐标严格等于 `new Vector2(coord.x * MapController.chunkWidth, coord.y * MapController.chunkHeight) + tod.localPosition`，修改离线区块 `TerrainObjectData.inventoryData` 后必须立即调用 `NetTerrainSync.PersistInactiveChunk(chunk)` 落盘，否则下次激活区块时改动丢失。
- **工程避坑铁律**：
  1. 联机容器定位须采用 **`键@精确世界坐标,zLayer` 双键容差地址 + 4 级定位链**（内存卡 → 热缓存 → `NetContainerSync.FindContainer` + 零丢包场景扫描 → `ChunkDataManager.LoadChunkDataFromCache` 离线区块直接扣减并 `PersistInactiveChunk` 落盘）；
  2. 所有端对端消息必须携带短 `originTag`（发包端收到房主转发的 `H_*` / `BSNAP` 时校验 `originTag != EnsureAeNetSessionTag()` 防止自回环双扣），同时补齐 **`TAKE_REJ` 超拿/并发抢拿拒单回收** 与 **Deflate 压缩 `BSNAP` 权威整箱快照 + `NetContainerSync.OnLootPanelClosed` 关箱同步**。
- **标准实现 (`AETerminal v2.1.0`)**：见 [`AETerminalPlugin.cs`](../mods/AETerminal/src/AETerminalPlugin.cs)（`OnNetContainerLootPanelClosedPostfix`、`BuildNetContainerAddress`、`TryResolveContainerByNetAddress`、`RemoveExactAmountFromInventoryForNet`、`EnqueueHostBoxSnapshotBroadcast`、`ApplyRemoteBoxSnapshot`、`HandleAeNetMessage`）与 [`AETerminalStorageCells.cs`](../mods/AETerminal/src/AETerminalStorageCells.cs)。

### 15.95 `TerrainObjectAttr.get_canBeBuilt()` 空 `recipeData` 必炸 NRE、`StampObstacles` 树林失明双盲陷阱与导航跨湾切林根治（`ZedRoadFix v1.0.2`, `GameAssembly.dll` 反汇编 + 真实存档 `445a3af1` 实证 · 2026-11-26）
- **实机故障现象**：已挂载 `ZedRoadFix` 并开启公路优先，但在真实存档区块 `(-12,-15)` 处车辆自动驾驶仍放弃左下方向 16/16 满覆盖公路弯道，垂直向下直切树林导致撞树卡死；且 `BepInEx\LogOutput.log` 连续刷出 400+ 行 `TerrainObjectAttr.get_canBeBuilt()` `NullReferenceException`（`TerrainObjectAttr.cs:215`）。
- **二进制反汇编与真实存档 Protobuf 实证 4 重根因**：
  1. **`TerrainObjectAttr.get_canBeBuilt()` (`0x1805ebb40`) 在 `recipeData == null` 时必抛 `NullReferenceException`**：反汇编证实该方法未做空判断直接解引用 `this.recipeData.recipeItems`。所有野生树木、石块、废车均 `recipeData == null`，只要模组清理逻辑调用 `attr.canBeBuilt` 即当场炸 NRE 跳进 `catch`，使 `ThinRoadWrecksInChunk` 彻底瘫痪，并给区块脏写通行跳过标记（`zrf_wreck_v1`）；
  2. **原版 `AutopilotStreetLayer.StampObstacles` (`0x180B676B0`) 导致“路堵而林盲”双盲陷阱**：解码 `-12_-15.chunk` Protobuf `field#10` 实证，红线弯道正中央横卧 **3 辆 `12,000 HP` 巨型车祸废车**（`attrId=146/130`, `local=(+36,-29)/(+36,-33)/(+8,-2)`）。`StampObstacles` 仅把 `minDim >= 4 || (minDim < 1 && maxDim >= 2)` 的大型废车写入 `obstacleTiles` 乃至直接置位 `buildingCells = 1` 封死红线，却对旁边树林里数百棵普通单株树（碰撞箱小）100% 失明（`obstacleTiles == 0`），于是 A* 认为密林是一马平川、红线已被废车封死，果断弃路切林；
  3. **移车未同步改 `localPositionX/Y` 导致物理与寻路仍在原地**：反汇编与存档实证均表明 `TerrainObjectData` 底层持久化与 `StampObstacles` 坐标读取优先采信 `localPositionX/Y`，仅改 `localCoordinateX/Y` 无法真正挪走废车；此外路表天然清理须加上 `!attr.hasCollision` 守卫，以免误清无碰撞地面装饰小草；
  4. **逐格 Hook `ComputeCell` 与未更新 `chunkMinCost`**：对 `ComputeCell` 挂 Postfix 每次建图触发约 147 万次 IL2CPP 跨界，且不更新 `Grid.chunkMinCost`（由 `BuildBaseGrid` / `RecomputeChunk` 末尾 `UpdateChunkMinCost` 独立维护，`chunkCellMinX/MaxX` 按 `chunkCountX` 一维索引、`chunkCellMinY/MaxY` 按 `chunkCountY` 一维索引），导致区块级粗寻路 `CoarsePath` 感受不到高野地惩罚；同时 `BuildRoute` 调用 `LineAcceptable` 弦拉直时若不加约束仍可能把弯道拉直切穿树林。
- **工程防坑铁律（`ZedRoadFix v1.0.2` 标准解法）**：
  1. **全仓严禁直接访问 `TerrainObjectAttr.canBeBuilt`**：统一改用安全封装 `SafeIsBuildable(attr)`（判 `attr.recipeData != null && attr.recipeData.recipeItems != null && attr.recipeData.recipeItems.Count > 0` 并包 `try/catch`）；
  2. **废车识别须覆盖关键词与高血大体积死障兜底，移车双写 `localPosition` 与 `localCoordinate` 并立即调用 `AutopilotRoutePlanner.InvalidateBaseGrid()`**；
  3. **导航改价改挂 `BuildBaseGrid` Postfix + `GetBaseGrid` 增量 `appliedStamps` Postfix**（纯托管数组计算、零 Unity API、同步更新 `grid.chunkMinCost`，跨界次数从 147 万次降为 1 次；纯野地 `5x`/`12x` + 公路障碍代价封顶保护），并挂 **`LineAcceptable` Prefix**（非徒步模式下若两端含公路格且 Bresenham 连线经过纯野地格则直接返回 `false` 禁止切林拉直）。
- **标准实现 (`ZedRoadFix v1.0.2`)**：见 [`RoadDrivingComfortPatches.cs`](../mods/ZedRoadFix/src/RoadDrivingComfortPatches.cs)、[`RoadLegacyAndNemesisBridge.cs`](../mods/ZedRoadFix/src/RoadLegacyAndNemesisBridge.cs) 与 [`RoadAutopilotPatches.cs`](../mods/ZedRoadFix/src/RoadAutopilotPatches.cs)。

### 15.96 原版弹药 ID `102`/`104` 口径映射陷阱——严禁 UI 手写标签数组，须由 `ItemManager`/`ItemAttr` 同源驱动（`ZedIndustry v1.0.19` 实机截图实证 · 2026-11-26）
- **实机现象与根因**：在 `AutoAmmoPress` 控制面板中硬编码 `choices = { 101, 107, 100, 102, 104, 105, 106 }` 对应 `shortTags = { "9mm", ".45", "12G", "7.62", "5.56", "7.62N", ".50" }` 时，界面高亮按钮 `"5.56"`（实际写入 `AutoAmmoItemId = 104`），上方实时读取的官方名称却显示为 **`7.62x39弹药`**。在《隔离区》原版 `ItemManager` 中，`102` 为 5.56mm、`104` 为 7.62x39mm；且若跨模组挂载 `ZedArsenal` 等新增弹药时，手写数组既容易标错又无法收录联动弹药。
- **工程防坑铁律**：任何涉及原版/跨模组弹药选型、材料配方或枪械工坊清单的 UI，**严禁手写“ID -> 简称标签”并行双数组**，必须以 `ItemManager.instance.FindItemAttrById` / `itemTypeAttrDic[ItemType.Ammo]` 作为唯一真源动态列举并直接展示物品图标与官方名称（或由同名动态虚拟配方驱动缺料诊断与悬浮详图），重弹耗料亦应结合名称关键词与 ID 同源判定。
- **标准实现 (`ZedIndustry v1.0.19`)**：见 [`IndustryAutomationEngine.cs`](../mods/ZedIndustry/src/IndustryAutomationEngine.cs)（`CollectPressAmmoIds`、`IsHeavyAmmoRound`、`BuildVirtualAmmoPressRecipe`）与 [`IndustryMachineUI.cs`](../mods/ZedIndustry/src/IndustryMachineUI.cs)（`AutoAmmoPress` / `DrawArsenalCncModal` / `DrawHoverTooltip`）。

### 15.96 自定义建筑放置蓝图阶段在 `NotifyWorldTopologyChanged` 误传 `justBuilt=true` 与 `IsCompletedPlayerBuiltObject` 野生兜底误放行（`AETerminal v2.1.0` 实证 · 2026-11-26）
- **实机故障现象**：玩家在游戏内按下 `[B]` 拍下 **ME 磁盘驱动器（889529）** 或 **光纤数据中继杆（889530）** 的蓝图虚影后，还没按 `[F]` 施工建造完毕，就能直接按 `[F]` 打开 ME 驱动器界面或查看光纤网络、甚至提前拆除与注册拓扑节点；智能终端（889527）与重型空投调度台（889528）在 `GetDirectionSprites` / 通用 `IsCompletedPlayerBuiltObject` 路径下也存在半成品状态判定污染风险。
- **源码根因实证**：
  1. **`NotifyWorldTopologyChanged` 把普通放地事件与建造完工事件混用**：`PlaceTerrainObject`、`PlaceTerrainObjectWithoutCheck`、`LiftTerrainObject` 等全部调用 `NotifyWorldTopologyChanged(obj, false)`，而 `AETerminalPlugin.cs` 内的 `isMeDrive` / `isFiberPole` 分支无条件写死调用 `OnMeOrFiberBuildFinishedOrInitialized(changedObj, true)`。玩家刚放下蓝图触发 `PlaceTerrainObject` 时，`justBuilt = true` 立刻给未建造对象盖上 `PROP_AE_ME_DRIVE_TAG` / `PROP_AE_FIBER_POLE_TAG` 并借壳替换成原版实体 ID；随后 `IsBuiltMeDrive` / `IsBuiltFiberPole` 又允许仅凭 `PROP_*_TAG` 放行，造成**未建造蓝图瞬间伪装成已完工建筑**；
  2. **`IsCompletedPlayerBuiltObject` 对自定义建筑遗漏拦截**：该函数在检查 `!obj.objectData.isPlayerBuilt => return true` 之前没有把 `IsMeDriveData` / `IsFiberPoleData` 连同终端/空投台一并拦截，也没有让 `IsBuiltAeTerminal` 与 `IsBuiltAirdropPad` 摆脱 `!isPlayerBuilt` 的语义混淆，且 `GetDirectionSprites` 错误地写了 `(__1.isPlayerBuilt && !__1.craftFinishFlag)`；
  3. **UI 打开与安全拆除入口缺少二重校验 & 完工未清旧交互缓存**：`OpenMeDriveWindowForObject`、`DismantleMeDriveSafely`、`DismantleFiberPoleSafely`、`RegisterOrUpdateFiberNodeFromObject`、`DismantleTerminalSafely`、`DismantleAirdropPadSafely` 等入口未再判一次 `IsBuilt*`；完工瞬间也未清除旧蓝图交互缓存。
- **永久四重铁律**：
  1. `NotifyWorldTopologyChanged` 必须通过显式布尔参数 `bool isBuildFinish = false` 区分放置与真正完工，**仅 `TerrainObject.OnBuildFinish` 传 `true`**；
  2. 纯自建建筑在 `IsCompletedPlayerBuiltObject`、`IsBuilt*`、`GetDirectionSprites` 中一律以 `craftFinishFlag || IsBuildFinishApplied` 与 `!isNetUnplacedBlueprint` 作为唯一完工真值，严禁让 `PROP_*_TAG` 或 `!isPlayerBuilt` 绕过门禁；
  3. 对未完工蓝图做旧污点自愈：在 `OnMeOrFiberBuildFinishedOrInitialized` 中若不满足完工条件，立即从活动列表与 LED 中清除并锁定蓝图色调；
  4. 「视觉」「交互卡片/右键菜单」「功能与拆除入口」「工作/联网 Tick」四层共用唯一 `IsBuilt*` 门禁，完工瞬间执行 `InteractManager.instance?.RemoveInteract(go)` 清掉 `[F] 建造` 卡片缓存。
- **标准实现 (`AETerminal v2.1.0`)**：见 [`AETerminalPlugin.cs`](../mods/AETerminal/src/AETerminalPlugin.cs)、[`AETerminalStorageCells.cs`](../mods/AETerminal/src/AETerminalStorageCells.cs)、[`AETerminalFiberNetwork.cs`](../mods/AETerminal/src/AETerminalFiberNetwork.cs) 与 [`AETerminalAirdrop.cs`](../mods/AETerminal/src/AETerminalAirdrop.cs)。

### 15.98 跨模组《废土重工》电网实时状态反射桥接 & 纯 IMGUI 模态窗锁死相机偏移与滚轮缩放铁律（`AETerminal v2.1.0` 实证 · 2026-11-26）
- **实机故障现象**：
  1. ME 磁盘驱动器旁紧挨着正在发电的《废土重工》核反应堆（`889644`），驱动器却始终显示`[未接通电源]`；
  2. 打开纯 IMGUI 绘制的 ME 磁盘驱动器控制台时，只截了 `CharacterInput.UpdateCharacterInput` 与 `TryOpenPlayerPanel`，导致**鼠标在窗内移动时游戏相机视角仍跟着偏移，且滚轮会放大/缩小世界镜头**。
- **源码根因实证**：
  1. **`_storageObjCache` 只收集原生储物箱/家具/熔炉**：`_storageObjCache` 在声明处初始化为非空 `List`，不仅导致旧代码里的 `else FindObjectsOfType` 成了永不执行的死分支，而且工业模组的核反应堆/生物质发电机并不在储物容器缓存中，更没有读取工业模组微电网真实的开启与燃料状态（`ZedIndustry.IndustryManager.GetLiveMachinesSnapshot()` + `IndustryPowerAndGrid.GetCachedStatus(obj).ConnectedToGrid`）；
  2. **`CameraControl.LateUpdate()` 独立查询 `CameraControl.canMoveCamera` 与 `CharacterInput.anyBlockingPanelOpen` / `UpdateCameraZoom()`**：只返回 `CharacterInput.UpdateCharacterInput() => false` 不能阻止相机跟随鼠标偏移，也不能阻止滚轮触发缩放。
- **工程避坑铁律**：
  1. **跨模组电源联动走零硬依赖静态缓存反射桥**：通过 `AppDomain.CurrentDomain.GetAssemblies()` 定位 `ZedIndustry` 程序集并一次性缓存 `IndustryManager.GetLiveMachinesSnapshot`、`IndustryPowerAndGrid.GetCachedStatus`、`GridPowerStatus.ConnectedToGrid` 与 `IndustryCrossoverBridge.SampleNearbyRvWildernessPower`，实现零硬依赖获取实时发电状态（甚至区分“正在发电”与“待机/缺料”）和供电连线源坐标；
  2. **纯 IMGUI 模态弹窗必须补齐 5 件套视角与鼠标锁**：同时挂载 `CameraControl.canMoveCamera`（false）、`CharacterInput.anyBlockingPanelOpen`（true）、`CharacterInput.CanPressMouse`（false）、`CharacterInput.CanControlMouseActions`（false）与 `CharacterInput.UpdateCameraZoom`（Prefix 返回 false），即可与原版大面板完全一致地锁死相机与滚轮。
- **标准实现 (`AETerminal v2.1.0`)**：见 [`AETerminalStorageCells.cs`](../mods/AETerminal/src/AETerminalStorageCells.cs)（`EnsureZedIndustryPowerBridge`、`EvaluateMeDrivePowerOnline`、`UpdateMeDrivePowerWire`、`DrawMeDriveWindow` 及相关视角冻结补丁）。


### 15.97 枪械 5 槽实时拼装（含下挂导轨）、`ChangeGunPart` 真源参数顺序与水培跨模式防串联规则（`ZedIndustry v1.0.20 ~ v1.0.21` 实证 · 2026-11-26）
- **实证要点与防踩坑细则**：
  1. **`ItemAttr_RangedWeapon.ChangeGunPart(ItemData newPart, GunPartType slotType, ItemData weaponData)` 为静态方法且首参是新配件！（`Assembly-CSharp` Cecil 实证）**：
     - 第 1 参数是 `m_gunPartData`（要装上去的配件），第 3 参数才是 `m_rangedWeaponData`（目标枪械）！若写成 `(weaponData, slot, partData)` 会导致原版/联动补丁把枪本身当成配件或静默无反应；
     - 且预览渲染阶段**严禁**调用原生 `ChangeGunPart`（会触发拆件退回背包、刷新主角装备显示与扣件副作用），应先 `EnsureRangedWeaponProperties` 并把 `Barrel/Aimer/Gunstock` 直接写入 `properties[8..13]`、把第 5 槽 `Underbarrel ((GunPartType)4)` 写入与 `ZedArsenal` 同协议的 `za_ub_id` / `za_ub_shots` / `za_ub_dur` / `za_ub_paint` / `za_ub_light` 后再调用 `GetGeneratedGunSprite(data, false, false, null, null)`；仅在最终出货时对 `ShellCollector` 按 `(pData, GunPartType.ShellCollector, weaponData)` 顺序调用 `ChangeGunPart`；
  2. **5 槽兼容性判定与 `ShellCollector` 背包类分流**：
     - 枪械是否可加装前握把/战术灯/两脚架由 `ZedArsenal` 通过 `ItemAttr_RangedWeapon.IsSlotModifiable((GunPartType)4)` 注入，不得只读取死数组 `rw.partModifiable`（长度为 3），须统一调用 `rw.IsSlotModifiable((GunPartType)slotIdx)`；
     - `ShellCollector (3)` 候选不是 `ItemAttr_GunPart`，而是 `ItemType.Backpack` 下 `bp.isShellCollector == true` 的背包道具，配件池需按 `ItemAttr` 基类收集并在界面、悬停与 BOM 计算中兼容处理；
  3. **`ItemManager.GetGeneratedGunSprite` 纹理裁切上限 & `Aggregate` 判空**：拼装带大倍镜与消音器的长步枪/狙击枪生成的复合 Sprite 纹理宽度常超过 `256px`，`GetIconStyle` 的 `RenderTexture` 裁切尺寸上限须放宽至 `512`，并以 `"itemId:p0:p1:p2:p3:p4"` 组合键缓存 `_cncPreviewSprite`；`ItemAttr_GunPart.Aggregate(weaponData)` 须用 `object.Equals(agg, null)` 兼顾值类型安全判空（装有 `ZedArsenal` 时会自动一并聚合 `za_ub_id` 握把加成）；
  4. **水培模式切换进度防白嫖与 `Wood(0)` 槽位白名单**：在 `IsAcceptedInputItemForMachine` 中放行 `itemId == 0`（木材）与腐肉及全部 `CropManager.GetAllCropSeedIds()`；任何切换动作及 `TickHydroponicPod` 都应比对 `rec.ActiveRecipeKey`（如 `"hydro_" + modeId`），一旦不匹配立即重置 `rec.Progress = 0f` 并按 `CropData.cropStageLengthAry` 总成熟天数差异化计算周期时长。
- **标准实现 (`ZedIndustry v1.0.21`)**：见 [`IndustryMachineUI.cs`](../mods/ZedIndustry/src/IndustryMachineUI.cs)（`DrawArsenalCncModal`、`IsCncSlotModifiable`、`ApplyCncPreInstalledPartsToWeapon`、`CollectCompatibleSlotItems`、`EnsureCncWeaponPreview`、`BuildCombinedCncBom`、`CraftCncWithPartsDirect`）与 [`IndustryAutomationEngine.cs`](../mods/ZedIndustry/src/IndustryAutomationEngine.cs)（`CollectHydroponicModes`、`GetHydroponicDurationSec`、`BuildVirtualHydroponicRecipe`、`TickHydroponicPod`）。

### 15.99 借壳改 `objectAttrId` 后碰撞箱退化成小木箱/栅栏 & 独立 IMGUI 窗口复用 `_windowOpen` 动作队列静默失效（`AETerminal v2.1.0` 实证 · 2026-11-26）
- **实机故障现象**：
  1. ME 磁盘驱动器（`889529`，`64×96 @ PPU=32 = 2×3 wu`）建造/读档后碰撞箱缩回底座最下方小方块，选中框和角色穿模严重；
  2. 在 ME 磁盘驱动器控制台点击右侧背包存储卡不会放进左侧卡槽，按拔卡/一键入盘/卸载准备/安全拆除同样无反应。
- **源码根因实证**：
  1. **借壳持久化改写 `objectData.objectAttrId` 后覆盖了运行时 `obj.attr` 与 `m_collider.size`**：为防删 Mod 报 `Missing Mod`，完工时将 `od.objectAttrId` 改为原版小木箱/栅栏壳 ID；随后 `TerrainObject.Init` 读档初始化时直接按壳 ID 重新赋值 `obj.attr` 并重算 `obj.m_collider.size` 与高亮选框，使高大建筑缩成底部一小格；
  2. **`QueueAction` 入队但 `_pendingActions` 只在 `_windowOpen` 的 `UpdateWindowState()` 里消费**：ME 驱动器与光纤网都是不打开智能终端大窗口的独立 IMGUI 弹窗（`_windowOpen == false`），导致按钮触发 `QueueAction(...)` 后行动长期积压在 `_pendingActions` 中永不执行。同时，嵌套子背包内的存储卡使用 `EquipmentUI_New.FindOwnerInventoryData` 单层查找也可能漏判。
- **工程避坑铁律**：
  1. **保留借壳 `od.objectAttrId` 防坏档的同时，必须在视觉/初始化同步点统一执行 `SyncCustomBuildingCollider`**：运行时恢复 `obj.attr` 指向完整模组属性并同步 `obj.m_collider.size = targetAttr.colliderSize` 与 `offset = Vector2.zero`（未抬起已完工态确保 `col.enabled = true`）；
  2. **凡使用全局延时动作队列 `QueueAction`，必须在 `Update()` 主循环中为 `!_windowOpen` 独立弹窗补全 `_pendingActions` 消费分支**；并配合 BFS `FindOwnerInventoryDeep` 在消除子容器红点后执行移除插拔。
- **标准实现 (`AETerminal v2.1.0`)**：见 [`AETerminalPlugin.cs`](../mods/AETerminal/src/AETerminalPlugin.cs)（`Update` 与 `SyncCustomBuildingCollider`）、[`AETerminalStorageCells.cs`](../mods/AETerminal/src/AETerminalStorageCells.cs)（`FindOwnerInventoryDeep`、`InsertCellItemIntoDriveSlot`、`EnforceMeOrFiberVisual`）与 [`AETerminalAirdrop.cs`](../mods/AETerminal/src/AETerminalAirdrop.cs)。

### 15.100 48° 斜投影双层夹心炮手站位反解规律 & Opaque Unlit 展柜遮挡避坑（ZedRV Stage 5.2 实证）
- **实机现象与根因**：
  1. **炮手离车顶并被车顶盖住**：原 `RvRoofTurretSystem` 在进入机枪塔前清掉了 `CabinCtrl.IsLocalInsideOrRoof` 导致双层夹心渲染关闭、退回原版单层 `vehicleQuadObj` 把玩家压在车顶背后；且炮手世界坐标直接由高出车顶的 `TurretMountBp` 世界 2D 投影减去 `aimDir * 0.42f` 得到，在 48° 非正交斜投影下高度与 Y 轴压缩率叠加导致脚底漂到车顶北沿外。
  2. **Opaque Unlit 展示门遮死柜内 3D 资产**：在 `Sprites/Default` 或 `Unlit` Opaque 图集下（Alpha 固定 255），正面封盖一块带玻璃纹理的多边形会 100% 遮挡柜体内部精细 3D 模型（如战术枪柜内部 3 支步枪与弹药箱）。
- **工程铁律**：
  1. **屋顶/炮台人物站位必须在 3D Blueprint `FloorZ` 地板平面逆算后正向投影**：将鼠标世界瞄准向量通过车顶 `CabinBpToWorld2D` 的正交逆矩阵求解 Blueprint 单位方向 `(aimBpX, aimBpY)`，在 `FloorZ` 平面减去握把后退距离并钳位在 `RoofDeckBounds` 内，再由 `CabinBpToWorld2D(seatBp, 3)` 投回世界坐标；同时将机枪塔分为固定底座（永驻 Pass 1）与旋转护盾/枪体（按相机景深自动进出 Pass 1/Pass 2），并严格保存恢复枪口火光 `enabled` 状态防误亮。
  2. **Opaque 展柜/机舱内部细节展示优先采用物理镂空栏杆/细边框**，切勿使用整面实心半透明色调方块封口。
- **标准实现 (`ZedRV` Stage 5.2)**：见 [`RvRoofTurretSystem.cs`](../mods/ZedRV/src/RvRoofTurretSystem.cs)、[`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs)、[`Rv3DMeshBuilder.cs`](../mods/ZedRV/src/Rv3DMeshBuilder.cs) 与 `build_rv_3d_furniture.py`。

### 15.101 分体骨骼 `.tmesh` 局部原点「双减 Pivot」错位坑 & 1:1 真人比例标定铁律（ZedRV Stage 5.2.1 实证）
- **实机故障现象**：导出后的机枪塔枪管下沉紧贴转盘底板、两门炮塔尺寸过小仅到玩家膝盖位置（人物站在旁边像踩在玩具炮台上）。
- **双根因实证**：
  1. **局部原点与导出阶段双减 Pivot**：脚本内构建 `yaw` 和 `barrel_l`/`barrel_r` 时已按各自骨骼 Pivot 的 `(0,0,0)` 局部坐标建模，但导出循环中又按整车惯例执行了一遍 `verts = verts - pivot_bp`，把枪管整体向下扣减了 `0.30m`，直接压进底座里。
  2. **缺乏真实人体尺度标定**：游戏内玩家在载具 `scale = 1.76 / 1.94` 的 Blueprint 标尺下站高约 **`1.35m`**。若按 `0.34m` 小防弹盾与 `0.50m` 窄底座建模，在实机同屏下会严重袖珍；载人炮座底座需达到 `Ø 1.15m ~ 1.46m`、枪盾高 `1.05m ~ 1.14m`、桶椅坐面 `y=+0.26..+0.34m` 且在离线 6 视角审核大图中临时渲染一个 `1.35m` 等身参照小人核对比例后再打包。
- **标准实现 (`ZedRV` Stage 5.2.1)**：见 `build_rv_hd_turrets.py` 与 [`Rv3DMeshBuilder.cs`](../mods/ZedRV/src/Rv3DMeshBuilder.cs)。

### 15.102 房车 3D 建造 `[B]` 键三处监听竞态死循环坑（ZedRV Stage 5.2.2 实证）
- **实机故障现象**：在房车 3D 车厢或车顶按 `[B]` 进入装修模式后，再按 `[B]` 退出瞬间会立刻重新进入建造模式，等同无法退出。
- **源码根因实证**：`RvManager.Update`、`Rv3DDecorateMode.Tick` 和 Harmony Prefix `TryInterceptVanillaBuildPanelOpen()` 三处同时监听 `[B]` / `ConstructionPanel.OpenPanel`。当任意一处先执行 `Close()` 退出时，原版 `B` 键同帧回调或 `TryInterceptVanillaBuildPanelOpen()` 未检查 `IsActive` 与 `WasToggledRecently`（同帧 + `0.22s` 防抖），立刻又调用了 `Open(rv)` 重开。
- **工程避坑铁律**：快捷键开关应只保留单一主路由 + Harmony 拦截器协同防抖；`TryInterceptVanillaBuildPanelOpen()` 必须先判 `WasToggledRecently => return false`、再判 `IsActive => Close(); return false`，且删除装修面板自身 `Tick()` 内重复的 `KeyCode.B` 关闭逻辑。
- **标准实现 (`ZedRV` Stage 5.2.2)**：见 [`Rv3DDecorateMode.cs`](../mods/ZedRV/src/Rv3DDecorateMode.cs)、[`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs) 与 [`RvManager.cs`](../mods/ZedRV/src/RvManager.cs)。

### 15.103 脱离载具刚体挂载于场景根的独立外框 `Collider2D` 单向 `IgnoreCollision` 泄漏坑（ZedRV Stage 5.2.2 实证）
- **实机故障现象**：玩家上房车车顶后爬回地面，整辆房车彻底失去步行物理碰撞（人物直接穿进车身里），再坐一次驾驶位下车后碰撞才恢复。
- **源码根因实证**：场景根下的独立外框碰撞体（`_hullBoxCol`、`_slideColLeft`、`_slideColRight`）脱离了 `_vehicle` 子层级；`EnsureAndSyncExteriorHullColliders()` 在玩家处于车顶/舱内/炮塔时对这些外框和 `_vehicle.vehicleCollider2D` 单向执行了 `Physics2D.IgnoreCollision(..., true)`，却**没有 `else` 分支在玩家下车后改回 `false`**；而 `RestoreCabinPhysicsExit()` 只遍历 `_vehicle.GetComponentsInChildren<Collider2D>(true)`，完全够不着挂在场景根上的外框。
- **工程避坑铁律**：任何脱离载具主层级维护的外部 `Collider2D` 做 `Physics2D.IgnoreCollision` 时，必须集中到同一状态切换方法 `SetExteriorHullIgnoreForPlayer(player, ignore)` 并在每帧前置与所有离车/离座/离炮塔退出路径上对称还原 `false`（MonoBehaviour 上记得标注 `[HideFromIl2Cpp]`）。
- **标准实现 (`ZedRV` Stage 5.2.2)**：见 [`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs)、[`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs) 与 [`RvRoofTurretSystem.cs`](../mods/ZedRV/src/RvRoofTurretSystem.cs)。

### 15.104 48° 斜俯视 2.5D 双层夹心排序 Z 高度污染 & 长断墙单点质心错叠坑（ZedRV Stage 5.2.2 实证）
- **实机故障现象**：人物站在重型房车拓展舱展开后的车厢角落或靠近较高家具时，本应远在角色身后的北/东北侧舱壁与高家具会错误跳进 Pass 2 前景层把角色身体劈开盖住。
- **双根因实证**：
  1. **Z 高度差污染相机深度**：所有墙体排序点写在高出地板 `0.50m` 的 `CenterBp.z = 1.38f`、家具取在 `fz + Height * 0.35f`、炮塔取在 `+0.55f`。在 48° 斜俯视正交投影下，**高度越高的点离倾斜相机越近**，凭空产生了 `-0.25m ~ -0.35m` 的伪前置偏置，让站在玩家身后的高墙/高家具反过来盖住站在前景脚底的玩家！
  2. **合并断墙单点质心误判与缺少半空间法线判定**：重型房车 `wall_left`/`wall_right` 横跨拓展舱洞口且质心写死在车体正中 `y=+0.10`，斜向视角下玩家在后角时整堵侧墙被质心拖入前景。
- **工程避坑铁律**：
  1. **一切双层夹心前后分拣（角色脚底、所有墙段、全部 3D 家具、炮塔）必须 100% 压平在同一地板高度 `FloorZ` 计算相机深度！**
  2. **跨洞口的左右断墙按物理段独立拆分导出**（`wall_left_front`/`wall_left_back` 等）；全车凸边界外墙直接判定外法线是否朝向相机（背向镜头的远墙永驻 Pass 1），凹形局部内壁/门板用射线交点法 `hitT = Dot(player - wallPt, n) / nCamDot > 0.02f` 判定墙面是否挡在玩家与镜头之间，重型后露台 `rear_deck` 随 `wall_back` 一同切层。
- **标准实现 (`ZedRV` Stage 5.2.2)**：见 `build_rv_hd_assets.py`、[`Rv3DMeshBuilder.cs`](../mods/ZedRV/src/Rv3DMeshBuilder.cs)、[`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs) 与 [`Rv3DFurnitureManager.cs`](../mods/ZedRV/src/Rv3DFurnitureManager.cs)。

### 15.107 全局静态共享 `Material` 赋给单实体 `Rig` 后被多车卸载 `OnDestroy -> Dispose` 误删引发全图变紫坑（ZedRV Stage 5.2.3 实证）
- **实机故障现象**：开着装有机枪塔的房车行驶一段距离（跨区块或撞树/受击后），车顶机枪塔突然整块变成 Unity 引擎品红色（紫色）贴图丢失。
- **源码根因实证（`BepInEx\LogOutput.log` 第 143~186 行多车卸载日志 + `Rv3DMeshBuilder.cs` 实证）**：
  1. `LoadOneHdTurret` 在全局静态缓存 `_lightHdTurret.TurretMat` / `_heavyHdTurret.TurretMat` 中创建了共享材质，而 `BuildProceduralRoofTurret` 第 2302 行直接把该共享引用赋给单台车的 `rig.TurretMat`；
  2. 当玩家驾驶其中一台房车驶离营地、远处另一台同型号房车因超出加载距离被区块卸载时，远车触发 `RvVehicleAttachment.OnDestroy() -> _rig.Dispose() -> UnityEngine.Object.Destroy(TurretMat)`，直接将**全游戏共用**的炮塔材质销毁，导致正在开的那辆车上同款机枪塔瞬间失去材质变紫！
- **工程避坑铁律**：
  1. **严禁把静态资源包缓存中的 `Material` 直接赋值到带 `OnDestroy -> Destroy` 的单实体 `Rig` 上**；每辆车/每个实体装配时必须通过 `CreateInstanceTurretMaterial` 为自身独立新建 `Material` 实例；
  2. `Dispose()` 销毁材质前必须经 `IsSharedStaticMaterial(...)` 兜底检查，绝不允许误删任何全局静态共享材质或家具/UI 共享材质；
  3. 在 `EnforceRendererState` 挂载 `EnsureMaterialsValid(...)` 材质自愈守卫，一旦检测到大件或炮塔 `sharedMaterial == null` 即自动补齐。
- **标准实现 (`ZedRV` Stage 5.2.3)**：见 [`Rv3DMeshBuilder.cs`](../mods/ZedRV/src/Rv3DMeshBuilder.cs)（`CreateInstanceTurretMaterial`、`IsSharedStaticMaterial`、`EnsureMaterialsValid`）与 [`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs)（`EnforceRendererState`）。

### 15.105 机甲与重型载具误毁玩家自建建筑 / `[L]` 键夜视仪抢键 / IMGUI 立即登舱失控 / IL2CPP Local Function 门禁拒收 5 条实证避坑（`ZedTitanMech Stage 2B-22` · `ZedRV` · 2026-11-26）
- **实机故障与排查实证**：
  1. **原版 `VehicleCollisionHandler.OnHitTerrainObject` 不免伤玩家自建智能终端与家具容器**：在给机甲/房车补回 `OnHitTerrainObject`（尤其补充低速前向合成碰撞或较高碰撞冲量）后，如果只在其 Prefix 跳过矿脉 (`IsProtectedOreObject`) 而不在 Prefix 返回 `false` 拦截自建建筑，**原版物理碰撞会直接把玩家的智能终端（`889527`）、箱子或自建设施当场撞碎**；另外注意 `Assembly-CSharp` 容器子类实名为 `TerrainObject_Furniture_Inventory`、`TerrainObject_Production_Inventory`、`TerrainObject_Production_Fridge`（不存在 `TerrainObject_Furniture` / `TerrainObject_Refrigerator`）。必须对所有载具碰撞 Prefix 前置 `IsProtectedPlayerOrBaseBuilding(to) => return false`！
  2. **驾驶自定义载具按 `[L]` 触发 `HumanCharacterController.LightOnAndOff`（与 `ZedArsenal` 四目夜视仪冲突）**：即使在载具自身 `Update` 中写了 `Input.GetKeyDown(KeyCode.L)`，同帧原版玩家控制器与 `ZedArsenalPlugin.OnBeforeLightOnAndOff` 依然会截获该按键打开随身夜视仪/手电，或被原版 `OpenHeadLight` 反冲覆盖。须按 `Priority.First` 挂载 `HumanCharacterController.LightOnAndOff` Prefix：驾驶自定义载具且未按 `Shift` 时优先切车灯并返回 `false`，`Shift+L` 才放行给头戴夜视仪；配合同帧防重标志 `_lastHeadlightHotkeyFrame` 避免正反抵消。
  3. **在 `OnGUI()` 内同步 `GetInVehicle` + 未清输入屏蔽 + 读档建筑漏忽略碰撞导致「立即登舱无法控制」**：在 IMGUI 面板内直接调 `Close(); TryBoardMechImmediate();` 时，当帧残留输入屏蔽与龙门架后柱实体碰撞，再加上原版部分内部驱动标志须优先经 `Vehicle.PlayerGetInVehicle(null)` 初始化才能完全激活驾驶状态（否则虽座舱 UI 已显却推不动载具）。解法为 `ClearWorldInputShield()` + 将登舱动作入队延后一帧到 `Manager.Update()`、优先调 `PlayerGetInVehicle(null)` 并兜底 `GetInVehicle` + 驱动双向校验，且在读档注册建筑 `TrackFactoryObject` 时同步重设 `IgnoreAllMechCollisionsForFactory`。
  4. **每 `0.55s` 全场景 `FindObjectsOfType<TerrainObject>()` ＋ 静止机甲每帧 `MarkVehicleVisualDirty(4)` 拖垮帧率至 24 FPS**：全图物件数千个时周期扫描整场景会把主线程卡爆，而静止的 3D 离屏渲染载具在 `LateUpdate` 无条件每帧调用 `MarkVehicleVisualDirty(4)` 会白烧 GPU 离屏相机重绘。必须改为按事件挂载跟踪列表 + `0.40s` 状态节流，并对 3D 渲染脏标实行“姿态/特效变动快照驱动 + 低频保底（`0.35s`）”。
  5. **IL2CPP 注入 `MonoBehaviour` 内严禁使用 C# Local Function（局部函数）**：在 `TitanMechAttachment`（继承 `MonoBehaviour` 并通过 `ClassInjector` 注入）内写局部函数如 `GameObject BuildEmitter(...)`，Roslyn 会将其编译成私有实例方法 `<...>g__BuildEmitter|...`，因无法直接标注 `[HideFromIl2Cpp]`，会在 Mono.Cecil 安全门禁触发 `MISSING_HIDE_FROM_IL2CPP=1` 报错。一律写为带 `[HideFromIl2Cpp]` 的标准私有成员方法。
- **标准实现 (`Stage 2B-22`)**：见 [`ZedTitanMechPlugin.cs`](../mods/ZedTitanMech/src/ZedTitanMechPlugin.cs)、[`TitanMechAttachment.cs`](../mods/ZedTitanMech/src/TitanMechAttachment.cs)、[`TitanMechManager.cs`](../mods/ZedTitanMech/src/TitanMechManager.cs)、[`TitanFactoryManager.cs`](../mods/ZedTitanMech/src/TitanFactoryManager.cs)、[`TitanFactoryUI.cs`](../mods/ZedTitanMech/src/TitanFactoryUI.cs) 与 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs)。

### 15.106 3D 房车静止强开离屏相机摧毁 `vehicleCameraRenderFrames` 休眠机制 & `QualitySettings.get_vSyncCount` 被 IL2CPP 剥离（`ZedRV` · `ZedDevToolkit` · 2026-11-26）
- **实机故障与排查实证**：
  1. **基地多辆 3D 房车同场时每帧强开全部离屏相机**：原 `RvVehicleAttachment.Update()` 在 `_vehicle.isInScreen` 时无条件每帧调用 `EnforceRendererState()`，且内部 `if (!cam.enabled) cam.enabled = true` 把原版利用 `vehicleCameraRenderFrames` 倒计时休眠离屏相机的机制彻底覆盖失效。基地停着 5 辆 3D 房车时，即便无人驾驶且静止不动，也会每帧额外运行 5 个离屏 URP 3D 相机并触发 `OnBeginAnyVehicleCameraRendering` 遍历隔离全部网格，还伴随 `SetExteriorHullIgnoreForPlayer` 每帧 `GetComponentsInChildren<Collider2D>(true)`、拓展舱碰撞体无缓存每帧重写与每帧 `PressGrass`；叠加垂直同步半频极易锁在 30 FPS。
  2. **`UnityEngine.QualitySettings.get_vSyncCount()` 在 Unity 2023 IL2CPP 中已被剥离**：Stage-2 Cecil 安全门禁实证 `QualitySettings.set_vSyncCount` 保留有 `NativeMethodInfoPtr_`，但 `get_vSyncCount` 已变为未剥离外抛方法 (`hasNative=False`)；读取当前垂直同步开关应改读 `GameController.instance?.gameSettings?.verticalSyncBool`（以及 `frameLimitBool`）。
- **工程避坑铁律**：
  1. **3D 离屏渲染载具只在脏帧/运动/双层切面/灯光变化期间唤醒 `cam.enabled = true`**，静止就绪且 `vehicleCameraRenderFrames <= 0` 时主动 `cam.enabled = false`，同步节流压草与外框碰撞体、缓存载具 `Collider2D[]` 并对 `SetExteriorHullIgnoreForPlayer` 做幂等早退；
  2. **任何外设/外观变化点统一通过 `MarkRvCameraDirty(6)` 刷新脏计数**，保证重绘足额帧数后再自动休眠。
- **标准实现**：见 [`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs)、[`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs) 与 [`DevPerfDiagnostics.cs`](../mods/ZedDevToolkit/src/DevPerfDiagnostics.cs)。

### 15.107 强敌据点脱离视距后仍全图扫 3459 物件 / 屏外房车相机未休眠 / `ApplySightColor` 跨层查标签（`ZedNemesis` · `ZedRV` · `AETerminal` · `ZedDevToolkit` · 2026-11-26）
- **实机剖面仪实证数据**：
  1. `ZedDevToolkit` 纯托管 Harmony 2 秒计时剖面仪（`GetMethodBody() != null` 排除原版 IL2CPP，仅抓托管模组）实测：10 个模组顶层 CPU 总占用仅 `1.99 ms/帧`（远低于 `34~41 ms` 总帧耗时）；但暴露 `ZedNemesis:NemesisCitadelRuntime.Update` 单次峰值达 **`38.12 ms`**，稳居模组榜首；
  2. 原因在于 `NemesisCitadelRuntime.SyncVanillaDestructibles` 每 `0.28s` 无条件执行 `FindObjectsOfType<TerrainObject>()` 全场遍历 3459 个物件（哪怕玩家站在远离强敌据点的自家基地里）；
  3. 同步暴露两处隐性热路径：
     - `RvVehicleAttachment.Update` 仅在 `_vehicle.isInScreen == true` 时进入休眠分支，导致 3 辆在屏幕边缘外的房车 `vehicleCamera.enabled` 一直停留在 `true`；且 `Rv3DCabinController.TickUpdate` 每帧无条件向刚体网格重写静止门角 `SetDoorOpenAngle`；
     - `AETerminalStorageCells.IsMeDriveData / IsFiberPoleData` 在高频 `TerrainObject.ApplySightColor` Postfix 中对全图 3395 个自然树/灌木逐个跨 IL2CPP 调用 `od.GetProperty(0)`。
- **工程避坑铁律**：
  1. **全图扫描前先判目标距离门禁**：仅当玩家距任一未断电/未摧毁探照灯的强敌据点 `<= 135m` 时才允许 `SyncVanillaDestructibles` 遍历，并将周期拉长至 `1.20s`；
  2. **屏外载具相机对称休眠**：`_vehicle.isInScreen == false` 时若非双层切面/驾驶/遥控状态，主动关闭 `vehicleCamera.enabled = false`；开关门角度加 `_lastAppliedDoorDeg` 变化阈值过滤；
  3. **高频 `TerrainObject` 识别先做纯整数零分配短路**：非自定义原生 ID 时，优先判定 `!od.isPlayerBuilt` 与 `aid != _vanillaShellAttrId` 立即 `return false`，避免在野生树/灌木上调用 `GetProperty(0)`。
- **标准实现**：见 [`NemesisCitadelSystems.cs`](../mods/ZedNemesis/src/NemesisCitadelSystems.cs)、[`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs)、[`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs)、[`AETerminalStorageCells.cs`](../mods/AETerminal/src/AETerminalStorageCells.cs) 与 [`DevPerfDiagnostics.cs`](../mods/ZedDevToolkit/src/DevPerfDiagnostics.cs)。

### 15.108 Omni 1.2 Flash 连发枪声音频切片“一枪两响”串音坑 & 3D 炮塔叠加 `LineRenderer` 曳光穿墙坑（ZedRV Stage 5.3 实证）
- **实机与盲听故障现象**：
  1. 在 Google Flow (`Omni 1.2 Flash`) 生成 8 秒全自动/短点射枪炮拟音视频后，若按固定时长（如轻型 `0.42s`、重型 `0.58s`）以选中主峰向后截取单发变体，多模态盲听 `sfx_rv_turret_light_1.wav` / `audit_sfx_rv_turret_heavy_burst.wav` 时发现部分切片末尾夹带了视频里下一发连射（相隔约 `0.22~0.35s`）的起音，形成玩家按一次击发却响“两声枪响”的串音，且遇紧邻峰值时某发被迫硬截成 `243ms` 导致 4 连变体长短不齐；
  2. 为 3D 炮塔在成功生成原版 `BasicBullet` 实弹的同时叠加短时高亮 `LineRenderer` 高速曳光弹道时，若仅在 `!spawned` 兜底射线分支才计算 `endPoint`，实弹命中近处丧尸、墙体或载具后，视觉曳光线仍会继续绘制到 `28m` 远端造成“曳光穿墙/穿怪”假象。
- **工程避坑铁律**：
  1. **全事件屏障扫描防串音**：切分连发武器视频必须先用较宽容阈值（如全局最大 RMS 的 `18%`、最小间距 `0.11s`）扫出全片所有次级爆发事件 `all_events` 及其精确起音时刻 `event_onsets`；任何单发变体的末尾严禁越过下一真实枪响事件的 `next_onset - 14ms`（并做 `48ms` 余弦平滑淡出），选峰时优先挑选前静默余量与纯净窗口宽裕的起手/离散峰，配合多模态听觉全量盲听连射母带验收「一发一声」；
  2. **实体弹与 `LineRenderer` 视觉终端统一射线裁剪**：只要额外绘制枪口至终点的视觉曳光线，无论实体子弹预制体是否生成成功，均应以只读 `Physics2D.RaycastAll` 寻找最近的非自身车辆/活体目标/地形建筑/其他载具碰撞点截断 `endPoint`（且仅在 `!spawned` 时触发射线伤害，避免重复扣血）。
- **标准实现 (`ZedRV` Stage 5.3)**：见 `forge_rv_turret_sfx.py`（`detect_clean_single_shots`、`polish_single_shot`）、[`RvRoofTurretSystem.cs`](../mods/ZedRV/src/RvRoofTurretSystem.cs)（`SpawnTurretRealBullet`、`SpawnTurretTracerFx`）与 [`RvTurretAudio.cs`](../mods/ZedRV/src/RvTurretAudio.cs)。

### 15.109 遮阳棚未绑拓展舱穿模 / 对称复合装甲挡门 / 拓展舱粗糙网格锁死建造 & 2.5D 车厢装甲墙防穿透（ZedRV Stage 5.4 实证）
- **实机故障现象**：
  1. 重型拓展房车安装「可伸缩遮阳棚」并展开液压拓展舱后，绿色卷筒与支架依然钉在车体坐标 `-1.26` 上，悬空穿进敞开的拓展舱室内地板正中间，且自带一根竖支柱挡住拓展舱大窗；
  2. 原先用 `for side in (-1.0, 1.0)` 对称循环生成重型 `armor`（ERA 反应装甲与背板在 `y = -1.06, 长 1.02m`），直接把 `-X` 侧防爆门洞 (`y = -1.38..-0.74`) 和 `+X` 左前窗 (`y = -1.36..-0.76`) 糊住一半；轻型裙板首块也紧挨车门扶手；
  3. 展开双侧拓展舱后地板按 `0.25m` 网格根本无法放入 `0.86~0.94m` 宽的标准家具（每次吸附都在左右界外 `4~16cm` 处标红锁死）；且若能放家具，必须保证收回主舱不互穿卡模；
  4. 玩家躲在 3D 车厢内手持枪械向外射击时，因缺少生活舱围墙弹道拦截，子弹可从四面八方任意位置无视装甲实墙穿墙击杀车外敌人。
- **工程避坑铁律**：
  1. **随动外挂必挂滑移父节点 & 单侧开洞禁对称**：重型 `awning` 贴外沿缩放至 `r=0.072m` 并与前后支柱双让开窗户区间，同时挂入 `SlideOutRightTf` 随舱推出与双层夹心排序（`IsWorldPointUnder3DAwning` 同步加 `_slideOutProgress * SlideOutTravelX`）；外挂装甲须逐侧按门框、扶手、窗台底缘 (`z <= 1.18m`) 单独精确切分；
  2. **窄拓展舱精细网格 (`0.05m`) + 智能贴窗夹紧 + 原地垂直液压折叠收纳**：将重型拓展舱净空扩大至 `±1.11..±2.09, Y: -0.36..+1.20`（`0.98m` 宽）并在悬停落位自动朝可行区域轻微贴边界夹紧；收回动画前段 (`SlideOutProgress ∈ [1.00 -> 0.82]`) 先把 `Zone 1/2` 家具沿垂直高度轴原地缩放压平至拓展舱夹层暗格 (`UpdateSlideOutFoldAnimation`)，并于 `< 0.82f` 关闭视觉、碰撞、灯光与交互，再次展开原位升起；
  3. **真实窗高双阶段穿射校验**：在 `BasicBullet.Init`（检查 `shooterBp -> spawnBp` 防长枪枪口贴实墙探出偷射）和 `BasicBullet.UpdateHitCheck` Postfix（若先于 `vanillaResult` 撞上实墙则置空 `vanillaResult = default` 并触发金属火星 + 音效 + 销毁子弹）统一把位置反投到窗心高度 `bulletPlaneZ`（重型 `1.36f` / 轻型 `1.18f`），仅放行未闭百叶的真 3D 窗洞（含拓展舱大窗）与敞开车门，并把自家 `Collider2D` 加入 `m_hitTargetIdSet` 防穿窗自伤。
- **标准实现 (`ZedRV` Stage 5.4)**：见 `build_rv_hd_assets.py`、`preview_hd_rv.py`、[`Rv3DMeshBuilder.cs`](../mods/ZedRV/src/Rv3DMeshBuilder.cs)、[`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs)、[`Rv3DDecorateMode.cs`](../mods/ZedRV/src/Rv3DDecorateMode.cs)、[`Rv3DFurnitureManager.cs`](../mods/ZedRV/src/Rv3DFurnitureManager.cs)、[`RvCabinBallistics.cs`](../mods/ZedRV/src/RvCabinBallistics.cs) 与 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs)。

### 15.110 3D 虚拟制造台缺少 TerrainObject 导致 CraftPanel 空白 / 隐藏屋顶时跳过拓展舱缩放 / IMGUI 装修缺 MouseController 光标补丁 & 48° 俯视高度视差造成车尾穿墙漏弹（ZedRV Stage 5.5 实证）
- **实机故障与底层反汇编实证**：
  1. 对纯 3D 交互锚点直接调用 `CraftPanel.instance.OpenPanel(platform, anchorGo)` 时，`NavigationMenu` 虽会弹出黑色窗口框架，但 `CraftPanel.InitInventory_WorkBeanch(m_targetObject)` 内部会对 `m_targetObject` 执行 `GetComponent<TerrainObject>()` 并读取 `station.objectData.inventoryData / inventoryData2 / inventoryData3`（反汇编确认）；缺少 `TerrainObject` 会触发被吞掉的 `NullReferenceException`，导致配方表、原料栏、产出栏全空；
  2. 在车厢内部 (`_roofCurrentlyHidden == true`) 展开液压拓展舱时，`SetSlideOutProgress` 原先因屋顶处于隐藏态跳过了对 `SlideOutFoldParts` 屋顶节点的 `localScale` 更新，导致人走出车外重显屋顶时两侧拓展舱顶盖仍停留在初始 `0` 缩放而完全消失；且同轴 `shutters_door` 若未脱离静态 `shutters` 节点并挂在 `door_right` 父节点下，开门后白色百叶门块会继续悬空留在原门洞上；
  3. 仅给 IMGUI 装修/HUD 面板补 `EventSystem.IsPointerOverGameObject` 与 `CharacterInput.CanPressMouse` 不足以让鼠标在自绘 UI 上显示箭头光标；原版光标渲染由 `MouseController.IsMouseOverUI()` 控制，漏补该 Postfix 且未在面板开关调用 `MouseController.InvalidateCursorCache()` 时，玩家进入 `[B]` 装修界面会看到光标移到 UI 上直接消失；
  4. 将 2D 世界子弹坐标反投到抬高后的窗心高度 `bulletPlaneZ`（`1.36f / 1.18f`）会在 48° 俯视相机下引入约 `0.48m` 的 `-Y`（朝车头方向）投影偏差，导致朝 `+Y`（车尾）射击的子弹与高初速步枪在首帧或短步长内错失 `wall_back`；且重型拓展舱展开后的平面是凹十字形，遇到第一个合法窗洞就 `return` 放行会漏过其后突出拓展舱外壁，对象池复用相同 `BasicBullet.Pointer` 时未清理状态缓存也会引发误拦/漏拦。
- **工程避坑铁律**：
  1. **3D 自定义制造台必须挂禁用 `TerrainObject` 宿主与联机/跨箱钩子**：为 3D 工作台/灶台构造 `SetActive(false)` 隐藏宿主（挂 `TerrainObject` + 填好 `TerrainObjectData` + 调 `CraftPanel.EnsureStationInventories`），持久化/恢复 `Inv/Inv2/Inv3`；同步挂钩 `ZedZone.Net.NetProductionSync.InterceptCraftStationOpen`（对自定义 `"ZedRV_3DStation_"` 返回 `false` 放行本地开启）以及 `CraftPanel.AppendNearbyInventories` / `AppendDepositTargets` 自动并入车内储物与货舱；
  2. **隐藏状态仍需推进形变节点 + 随动百叶分节点**：`SetSlideOutProgress` 与 `SetRoofOpen` 对 `SlideOutFoldParts` 必须无条件更新折叠/展开 `localScale` 与位置并同步刷新 `MeshRenderer.enabled`；门窗百叶 (`shutters_door`) 需拆为独立 `.tmesh` 并作为 `DoorNodeTf` 同轴子物体跟随旋转与壁面排序；
  3. **IMGUI 面板必补 `MouseController.IsMouseOverUI()` + `InvalidateCursorCache()`**：凡需要恢复系统箭头光标的自定义面板/建造模式，在保持 `Cursor.visible = true` / `Cursor.lockState = CursorLockMode.None` 之外，必须同步挂钩 `MouseController.IsMouseOverUI` Postfix；
  4. **2.5D 车厢弹道必须走 `FloorZ` 零视差差分射线 + 凹面全段排序 + 对象池双端清缓存**：对 `CabinCtrl.LocalBpPos`（位于 `FloorZ`）用 `CabinBpToWorld2D(..., floorZ)` 与 `TryWorld2DToCabinBp(refWorld + dir2D, floorZ, ...)` 求零视差真方向 `dirBp`；把所有相交墙面收集后按 `t` 升序排列（同 `t` 时实体墙优先于窗洞，负小 `t` 仅放行 `Dot(d, OutNormal) > 0.1f` 防止贴墙背射误伤背后墙）寻找首个实墙命中；同时在 `BasicBullet.Init`（与 `DestroyBullet`）双端清零 `_blockedPtrs`/`_clearedPtrs`，并在 `Init` / `FixedUpdate` / `UpdateHitCheck` / `OnHit` 四重入口即刻停用穿墙子弹。
- **标准实现 (`ZedRV` Stage 5.5)**：见 `build_rv_hd_assets.py`、`build_rv_3d_furniture.py`、[`Rv3DMeshBuilder.cs`](../mods/ZedRV/src/Rv3DMeshBuilder.cs)、[`Rv3DDecorateMode.cs`](../mods/ZedRV/src/Rv3DDecorateMode.cs)、[`RvHudAndUpgradeUI.cs`](../mods/ZedRV/src/RvHudAndUpgradeUI.cs)、[`RvFurnitureSystem.cs`](../mods/ZedRV/src/RvFurnitureSystem.cs)、[`RvStatePersistence.cs`](../mods/ZedRV/src/RvStatePersistence.cs)、[`Rv3DFurnitureManager.cs`](../mods/ZedRV/src/Rv3DFurnitureManager.cs)、[`RvCabinBallistics.cs`](../mods/ZedRV/src/RvCabinBallistics.cs) 与 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs)。

### 15.111 自动驾驶进新区块暴跌 32~43 FPS 与 10 秒算路冻结 5 大实证性能真凶（`ZedRoadFix` · `ZedTitanMech` · `ZedIndustry` · `AETerminal` · `ZedRV` · `ZedDevToolkit` · 2026-11-26）
- **实机故障与日志实证**：
  - 基地驻车与刚起步重型房车实测 `138.8 ~ 155.0 FPS`（`6.45 ~ 7.20 ms/帧`），但开启自动驾驶进入未探索新地区后帧率骤降至 `32.1 ~ 43.5 FPS`（`23 ~ 31 ms/帧`），且频发 `171 ~ 329 ms` 大顿卡、`Player.log` 记录原 `73 ms` 路网寻路暴涨至 **`9628 ~ 10613 ms`**。
  1. **`BasicChunk.Init` 清障反复核爆 141 万格寻路总网 + 跨 IL2CPP 索引拖垮 `LineAcceptable`**：`RoadDrivingComfortPatches.ThinRoadWrecksInChunk` 与 `ClearRoadSurfaceNaturalObstaclesInChunk` 在每清理一个新加载区块的废车/野树时都会调用 `AutopilotRoutePlanner.InvalidateBaseGrid()`，导致随后 `GetBaseGrid` 反复整表重跑 `ApplyFullGridTuning` + `UpdateChunkMinCostRange`；同时 `ApplyFullGridTuning` 与 `AutopilotRoutePlanner.LineAcceptable` Prefix 在循环体内直接通过 `Il2CppStructArray<T>.get_Item / set_Item` 执行数百万次托管↔原生跨界访问，把 10 秒算路冻结和 170~330ms 大顿卡直接喂给主线程；
  2. **`BasicChunk.Init` / `AddTerrainObject` 逐物拉取 `TerrainObjectAttr` 与字符串关键词**：先调 `GetRoadIDByPosition` 和跨层读取 `spriteName`/`englishName`/`chineseName` 对每块数千个灌木/缝隙逐个扫描；
  3. **主线程定时 `GC.WaitForPendingFinalizers()` 造成 STW 39.41ms 峰值**：`ZedIndustryPlugin.Update` 每 `14s`（以及 `AETerminalPlugin`）在主线程同步阻塞等待终结器，切区块大量销毁/生成对象时被 `ZedDevToolkit` 抓出单次 `39.41 ms` 主线程卡顿峰值；
  4. **屏外机甲相机永不休眠 & 远距总装龙门架 `6.62ms` 电网轮询**：`LogOutput.log` 全程记录屏外机甲 `Vehicle13(Clone)(id=13,inScr=False,cam=True,rf=3)` 一直不熄灭相机，且静止时每 `0.35s` 无条件重新标脏；离开基地后 `TitanFactoryManager.UpdateAllFactories` 仍每 `0.4s` 扫电网引发 `6.62ms` 峰值；同时 `Rv3DMeshBuilder` 向无 `_MainTex` 属性的 `Custom/VehicleUnlitPainted` 赋值 `mat.mainTexture` 刷报错警告。
- **工程避坑铁律**：
  1. **严禁在 `BasicChunk.Init` 前置清障里清空 `AutopilotRoutePlanner.BaseGrid`**：此时 `TerrainObject` 尚未实例化且未参与导航 stamp，清除未生成障碍无需销毁 141 万格全局导航基网；
  2. **百万格 `Il2CppStructArray<T>` 扫描与 `LineAcceptable` 必走零拷贝 `.AsSpan()`**：一次性提取 `Span<float>` / `ReadOnlySpan<byte>` / `ReadOnlySpan<int>` 在连续原生内存中读写，严禁在热循环内逐格索引 IL2CPP 数组包装器；
  3. **`BasicChunk.Init` / `AddTerrainObject` 物体判定必须 `O(1)` 缓存 `attrId` 并先过滤再查路网**：先按 `attrId` 查本地静态布尔缓存淘汰 99% 无关植被/装饰，再读取 `localPos`、建筑物格和 `GetRoadIDByPosition`；
  4. **严禁在主线程 `Update` 调用 `GC.WaitForPendingFinalizers()`**：仅允许非阻塞 `GC.Collect(..., false)` 或彻底不强等；
  5. **所有 3D 离屏渲染载具与基础设施必须严格执行屏外/远距休眠**：非在屏且非驾驶/特效激活态时主动 `vehicleCamera.enabled = false`、`vehicleCameraRenderFrames = 0`，无人静止在屏不定时重标脏；远距（`>65m`）已首帧渲染的龙门架跳过周期视觉与电网同步；`DevPerfDiagnostics` 同步纳入 `ZedRoadFix` / `ZedNemesis` 区块与寻路补丁测速及 `p50/p95/>33ms/>80ms` 帧分布采样。
- **标准实现**：见 [`RoadAutopilotPatches.cs`](../mods/ZedRoadFix/src/RoadAutopilotPatches.cs)、[`RoadDrivingComfortPatches.cs`](../mods/ZedRoadFix/src/RoadDrivingComfortPatches.cs)、[`TitanMechAttachment.cs`](../mods/ZedTitanMech/src/TitanMechAttachment.cs)、[`TitanFactoryManager.cs`](../mods/ZedTitanMech/src/TitanFactoryManager.cs)、[`ZedIndustryPlugin.cs`](../mods/ZedIndustry/src/ZedIndustryPlugin.cs)、[`AETerminalPlugin.cs`](../mods/AETerminal/src/AETerminalPlugin.cs)、[`Rv3DMeshBuilder.cs`](../mods/ZedRV/src/Rv3DMeshBuilder.cs) 与 [`DevPerfDiagnostics.cs`](../mods/ZedDevToolkit/src/DevPerfDiagnostics.cs)。

### 15.112 3D 储物单开缺背包 / 无限平面法线判前景劈穿家具 / IMGUI 中文行高不足裁字 / 2.5D 弹壳三层混乱 & 驾驶 Canvas 压盖游戏菜单（ZedRV Stage 5.6 实证）
- **实机故障与排查实证**：
  1. 对自定义 3D 储物锚点只调用 `LootInventoryPanel.instance?.OpenPanel` 而不打开玩家左侧背包面板时，玩家无法直接拖拽物品存取，且按 `Tab` 会先弹开人物背包而非直接关窗；
  2. 2.5D 双层夹心墙体分拣对非凸全车外围的短墙（如重型 `wall_left_back`、`wall_right_back`）使用中心点+无限延长半空间交线 (`sPlayer / normalCamDot`) 判定前后景时，远角后墙即使完全处于玩家更深一侧也会因无限平面延长线跨过玩家而被错分进前景，连带劈穿前方冰箱/床铺；车头 `cab`/`bullbar` 若不联动 `wall_front` 同进同退也会在靠前墙时接缝撕裂；
  3. Unity IMGUI 中文字体自带垂直留白（Ascent/Descent Padding），`fontSize = 16` 塞进 `20px` 高的 `GUI.Label` 时顶部和底边必被裁剪；
  4. 所有武器抛出的弹壳与地面物品均为 `BasicItem`（原版 `sortingOrder` 为地面标准），3D 车体是后期渲染到正交 Quad 上的独立层；不做区分的话，车里、车顶与地面的弹壳全部混层叠在房车车顶贴图之上（`qMr.sortingOrder` 下或乱穿）；
  5. 自建 uGUI `ScreenSpaceOverlay` 仪表盘把 `canvas.sortingOrder` 设为 `88`，且仅检测原版 `PauseMenuPanel` 时会在开车按 `Esc` 或打开设置/快捷键/反馈/小地图等界面时直接压在游戏菜单上方。
- **工程避坑铁律**：
  1. **自定义储物开箱必先 `OpenPanel()` 配齐玩家背包 + 静态 `._instance` `Tab` 关窗兜底**：打开 `LootInventoryPanel` 前应先归零 `CharacterInput.instance` 移动/冲刺标志并呼出 `PlayerPanel.instance?.OpenPanel()`，同时在 `CharacterInput.TryOpenPlayerPanel` Prefix 仅读取 `PlayerPanel._instance` 与 `LootInventoryPanel._instance`（严禁碰 `.instance`），当 `!ppActive && lpActive` 时直接调 `lp.ClosePanel()` 保障 `Tab` 一键干净退出；
  2. **凹面短墙必须按端深度 `dMin/dMax` + 线段有限区间 `u ∈ [-0.15, 1.15]` 切分，且车头跟随 `IsFrontWall`**：先以墙段真实起点 `SegA_Bp`、终点 `SegB_Bp` 在地板平面算 `dMin`/`dMax` 对玩家深度快速裁剪，仅在跨过玩家等深面时才用视线单位向量求有限线段参数 `u`；并将 `cab`/`bullbar` 纳入 `CabRenderers` 联动前墙进出前后层；
  3. **IMGUI 中文控件最小安全高度公式**：不可使用被 IL2CPP 写屏障禁忌的 `new RectOffset`，`GUI.Label` / 选中文字框与按钮高度必须至少按 **`fontSize + 12~14px`** 预留；
  4. **`BasicItem`「地面 / 车厢 / 车顶」三层动态绑定与遮挡压底**：在 `BasicItem.Init` Postfix 对车内与车顶生成的弹壳/物品建立 `BpPos` 锚定表随车同步并按进舱掀顶 / 关顶状态分别切换显示与 `sortingOrder`（室内 `-8`、车顶 `-6` 或 `qOrder + 2`、隐藏 `-42`）；对其余落在 `IsWorldPointOccludedByRvHull` 投影下的地面 `BasicItem.activeObjects` 同步压低 `sortingOrder` 与 `standSortingGroup.sortingOrder` 至 `<= -36`，搭配 `BasicItem.ShowOutline` Prefix 拦截穿墙高亮框，车驶离即原样还原；
  5. **自定义 uGUI 驾驶 HUD `sortingOrder <= 5` + 全阻塞面板隐藏守卫**：常驻驾驶仪表盘 `canvas.sortingOrder` 不得高于原版弹窗层级（设 `2`），并在 `RvManager` 与 `SyncHud` 入口联动 `IsVanillaBlockingUIOpen()`（涵盖 `PauseMenuPanel`、`GamepadKeyMappingPanel`、`CommonOptionPanel`、`FeedbackCenterPanel`、`MapPreviewPanel`、`MissionGuidePanel` 等全量静态 `_instance`）。
- **标准实现 (`ZedRV` Stage 5.6)**：见 [`RvDeckItemLayerSystem.cs`](../mods/ZedRV/src/RvDeckItemLayerSystem.cs)、[`Rv3DFurnitureManager.cs`](../mods/ZedRV/src/Rv3DFurnitureManager.cs)、[`Rv3DMeshBuilder.cs`](../mods/ZedRV/src/Rv3DMeshBuilder.cs)、[`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs)、[`Rv3DDecorateMode.cs`](../mods/ZedRV/src/Rv3DDecorateMode.cs)、[`RvDashboardHud.cs`](../mods/ZedRV/src/RvDashboardHud.cs)、[`RvHudAndUpgradeUI.cs`](../mods/ZedRV/src/RvHudAndUpgradeUI.cs)、[`RvManager.cs`](../mods/ZedRV/src/RvManager.cs) 与 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs)。

### 15.113 房车仪表盘关闭智驾后无法重启 / 离基地龙门架全图扫 / 静止驾驶座锁 3D 相机 & IL2CPP 零剥离原生探针 (`ZedRV` · `ZedTitanMech` · `ZedDevToolkit` · 2026-11-27)
- **实机与日志实证**：
  1. **仪表盘关闭自动驾驶后无法再打开**：在 [`RvDashboardHud.cs`](../mods/ZedRV/src/RvDashboardHud.cs) 的 `OnClickAutopilotToggle()` 中，点击关闭后原版 `VehicleAutopilot.ToggleEnabled()` 会清掉内部 `destination`，而开启检测仅读取 `ap.destination.HasValue` 却从未检查 `PlayerWaypoint.TryGetLocal(...)` 也未记忆上一次目的地，导致关闭后再点连续弹出 12 次「请先按 [M] 打开大地图右键点击路面设置目的地，再开启自动驾驶！」；
  2. **离开基地后龙门架每 12 秒全场景扫 5033 物件吃出 `7.19 ms` 峰值**：玩家远离基地、追踪列表 `_activeFactories.Count == 0` 时，[`TitanFactoryManager.cs`](../mods/ZedTitanMech/src/TitanFactoryManager.cs) `UpdateAllFactories` 仍按 `12.0s` 节流触发全场景 `FindObjectsOfType<TerrainObject>()`；
  3. **`ApplyPaint` 漏检 `_MainTex` 产生材质告警 + 静止坐驾驶座锁死 `1024x1024` 相机**：[`Rv3DMeshBuilder.cs`](../mods/ZedRV/src/Rv3DMeshBuilder.cs) 的 `ApplyPaint` 直接给 `Custom/VehicleUnlitPainted` 设 `PaintedMat.mainTexture` 触发报错；[`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs) 对 `_vehicle.driverCharacterController != null` 无条件保持相机全帧率唤醒；
  4. **城镇停止位置仍 35~39 FPS（模组总计仅 `0.89~1.29ms`）须看清原版 CPU vs GPU 分布**：Unity 2023 IL2CPP 环境下，`ProfilerCategory.*` 与 `ProfilerRecorder.StartNew` 常被剥离，但 `FrameTimingManager`、`new ProfilerCategory(ushort)` 与 `ProfilerRecorderHandle.GetByName__Unmanaged(ProfilerCategory, byte*, int)` + `new ProfilerRecorder(handle, 1, ProfilerRecorderOptions.Default)` 全部保有完整 `NativeMethodInfoPtr_*`。
- **工程避坑铁律**：
  1. **智驾开关需三级解析并记忆目的地**：`PlayerWaypoint.TryGetLocal` 优先于 `ap.destination`，并配 `_lastAutopilotDestByVeh` 兜底记忆；重启时同步执行 `AutoRetractSlideOutForDriving()` + `StartEngine()` + `SetDestination()` + `SetEnabled(true)` + `StartPlan()`；
  2. **兜底全场景扫描最多执行一次**：`_activeFactories.Count == 0` 的兜底 `FindObjectsOfType<TerrainObject>()` 用 `_didEmptyFallbackScanOnce` 限制只扫一次，回到基地依靠事件回调恢复追踪；
  3. **有驾驶员仅在上下车状态变化或主动给油/转向时保持相机唤醒**：停稳静止坐驾驶座照常休眠省卡；给未定义 `_MainTex` 的材质设贴图一律先判 `HasProperty("_MainTex")`；
  4. **IL2CPP 原生引擎探针安全用法**：通过 `FrameTimingManager` 与 `ProfilerRecorderHandle.GetByName__Unmanaged(new ProfilerCategory(c), ptr, len)` 扫描 `c = 0..24`，零剥离采出 `Main Thread / Render Thread / WaitForPresent / Camera.Render / BehaviourUpdate / Physics2D / Canvas / SetPass / DrawCalls / Tris`。
- **标准实现**：见 [`RvDashboardHud.cs`](../mods/ZedRV/src/RvDashboardHud.cs)、[`Rv3DMeshBuilder.cs`](../mods/ZedRV/src/Rv3DMeshBuilder.cs)、[`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs)、[`TitanFactoryManager.cs`](../mods/ZedTitanMech/src/TitanFactoryManager.cs) 与 [`DevPerfDiagnostics.cs`](../mods/ZedDevToolkit/src/DevPerfDiagnostics.cs)。

### 15.114 `VehicleAutopilot.SetEnabled(bool)` 存档级开关与无目的地开启死锁 / `EngineFrameTiming` 锁定城镇掉帧归属原版 CPU 主线程 / 安全白名单 28 大总管动态 2 秒剖析 (`ZedRV` · `ZedDevToolkit` · 2026-11-27)
- **实机与反汇编实证**：
  1. **房车仪表盘自动驾驶总开关关掉后再也点不开的真正原因**：对原版 `DrivingPanel.AutopilotButtonOnClick` (`0x18096B5F0`)、`VehicleAutopilot.ToggleEnabled` (`0x180B834C0`) 与 `VehicleAutopilot.SetEnabled(bool)` (`0x180B82FA0`) 执行 `LibCpp2IL + Iced` 反汇编证实：原版按钮根本不校验是否已有目的地，直接取反 `IsEnabled`；`SetEnabled(bool)` 会把 `!enabled` 写入存档级 `vehicle.vehicleData` 偏移 `+0x70`（导致关掉后重进游戏仍维持关闭），且在无目的地（`destination.HasValue == false`）时仍合法将开关置为 ON 并停留在 `VehicleAutopilot.State.Standby`。此前 [`RvDashboardHud.cs`](../mods/ZedRV/src/RvDashboardHud.cs) 在 `OnClickAutopilotToggle()` 中拦截了无目的地开启并直接 `return`，又在 `RefreshAutopilotBay()` 误用 `ap.IsEnabled && ap.CurrentState != VehicleAutopilot.State.Off` 判定状态，导致玩家先关开关且地图未留标点时永远无法重新开启；
  2. **`EngineFrameTiming` 实证城镇 30~39 FPS 属 CPU 主线程原生代码瓶颈而非显卡/光影/模组**：新装原生帧计时在 `LogOutput.log` 两次低帧抓凶中实测：`FPS=30.8 ~ 35.7` (`avgFrame=28.03 ~ 32.47ms`) 时，**`GPU=3.56 ~ 4.59ms`**、`渲染线程=1.57 ~ 3.19ms`、`等显卡Present=0.00ms`、`GC.Collect=0.00ms`、86 个模组入口顶层 CPU 合计仅 `0.69 ~ 0.90ms/帧`，而 **`CPU 主线程=27.54 ~ 33.13ms`**（Release 版 Unity 裁剪了 `Camera.Render`/`BehaviourUpdate`/`Physics2D` 内部 Marker）。
- **工程避坑铁律**：
  1. **自定义驾驶 HUD 智驾按钮必须完全对齐原版 `ToggleEnabled` 开关语义**：禁止因无目的地拒绝 `ap.SetEnabled(true)`，UI 状态统一以 `ap != null && ap.IsEnabled` 区分“已关闭”与“已开启（待命/巡航）”；无目的地开启时直接放行 `SetEnabled(true)` 解锁存档位，有目的地再联动收回拓展舱、点火、`SetDestination` 与 `StartPlan()`；
  2. **动态剖析 `Assembly-CSharp` 原生方法必须先过 `LibCpp2IL + Iced` 逐字节白名单筛选并跳过 `GetMethodBody()` 检查**：IL2CPP 代理方法无托管 IL 体（不能卡 `GetMethodBody() != null`），但严禁全量扫描挂钩（避免触雷 `ICF` 共用体、`RET/INT3` 或 `jcc6` 禁区，例如 **`SightShadeFieldQuad.LateUpdate` 经实测前 6 字节含短跳指令 `jcc6=True` 严禁挂钩**）；对经检验 `icf=1, ret6=False, jcc6=False` 的 28 个 0 参数 `Assembly-CSharp` 顶层大总管仅在 2 秒抓凶期间通过 `VanillaProfileTargets` 临时挂钩，采用 `MethodHandle.Value + DeclaringType.FullName.MethodName` 双键定位（命中后回写指针缓存），并在采样结束 `UnpatchSelf()` 彻底卸载且与模组排行榜分桶统计，平时零挂钩零开销。
- **标准实现**：见 [`RvDashboardHud.cs`](../mods/ZedRV/src/RvDashboardHud.cs) 与 [`DevPerfDiagnostics.cs`](../mods/ZedDevToolkit/src/DevPerfDiagnostics.cs)。

### 15.115 `RenderPipelineManager` 事件订阅器剥离陷阱 / 主线程 4 段无缝时间轴切分 + 热身防尖峰 + `MonoBehaviour.GetIl2CppType()` 活跃脚本普查 (`ZedDevToolkit` · 2026-11-27)
- **实机与门禁实证**：
  1. **房车智驾总开关已实机验证恢复正常**：用户实机测试及 `LogOutput.log`（L147「车载智驾已开启（待命）」、L284「已关闭车载自动驾驶」）证实修复生效；
  2. **28 原版大总管实测仅占 `2.85~4.39ms`，仍有约 `20~24ms` 落在主线程内耗阶段**：3 轮城镇低帧剖面（`FPS=30.8~38.0`, `avgFrame=26.34~32.48ms`）实测：`主线程=26.36~32.52ms`、`GPU=2.97~4.83ms`、`渲染线程=2.10~2.80ms`、`WaitPresent=0.00ms`、`GC.Collect=0.00ms`、86 模组 `0.81~1.29ms`、28 原版大总管仅 `2.85~4.39ms`（且每轮开头均记录 `maxFrame=257.36~404.25ms` 的首帧 `Harmony.Patch` 伪尖峰）；
  3. **Unity 2023 IL2CPP 下 `RenderPipelineManager.add/remove_beginContextRendering` 与 `add/remove_endContextRendering` 被剥离**：`build_devtoolkit.ps1` Stage-2 Cecil 检出上述 4 个事件订阅器（以及 `FrameRendering` 同类 `add/remove_`）在游戏内未被调用而遭剥离（`STRIPPED_UNITY_CALLS=4`）；但静态字段属性 `beginContextRendering` / `endContextRendering`、`Il2CppSystem.Delegate.Combine` / `Remove`（均 `hasNative=True`）以及 `add/remove_beginCameraRendering`、`add/remove_endCameraRendering` 均保留零剥离。
- **工程避坑铁律**：
  1. **严禁直接调用被剥离的 `RenderPipelineManager` `ContextRendering`/`FrameRendering` 事件订阅器**：需要监听 URP 帧级上下文开始/结束时，必须通过 `RenderPipelineManager.beginContextRendering` / `endContextRendering` 静态属性读取并使用 `Il2CppSystem.Delegate.Combine` / `Remove` 安全挂载与摘除（`.Cast<Il2CppSystem.Action<ScriptableRenderContext, Il2CppSystem.Collections.Generic.List<Camera>>>()`），并在采集结束与异常中止时立刻还原；`beginCameraRendering`/`endCameraRendering` 可使用 `add_`/`remove_`；
  2. **一帧主线程 100% 无缝 4 段解剖法 + 热身去尖峰**：利用 `DevToolkitBehaviour.FixedUpdate`、`Update`、`LateUpdate` 与 URP `beginContextRendering` / `endContextRendering` 将完整一帧切分为「帧末+Fixed物理 / Update+动画 / LateUpdate+UI与粒子 / URP渲染CPU提交 + 逐相机CPU」，并在 `StartDeepProfile` 后置 `_profWarmupFramesLeft = 2` 跳过首 2 帧，避免 `Harmony.Patch` 即时挂钩冲高 `maxFrameMs` 与采样统计；
  3. **扩充原生安全探头必须逐项过 `LibCpp2IL + Iced` 门禁，严禁触碰 ICF/RET/JCC 禁区**：除 `SightShadeFieldQuad.LateUpdate`（`jcc6=True`）外，已实测检出 **`ZombieAnimatorRagdoll.FixedUpdate`（`icf=2`）、`HudRendererGate.LateUpdate`（`icf=2`）、`GlobalGodRayEffect.LateUpdate`（`icf=2`）、`TerrainObject_MonsterPoint.Update`（`icf=1901, ret6=True`）** 严禁挂钩；其余 54 个已验 0 参数原版控制器纳入 `VanillaProfileTargets`；
  4. **IL2CPP 活跃脚本普查用法**：对 `FindObjectsOfType<MonoBehaviour>()` 筛选 `isActiveAndEnabled` 后应调用 `mb.GetIl2CppType().Name` 获取真实原生脚本类名（已确认零剥离），联动统计 `Animator`、`Canvas` 与 `SortingGroup` 活跃数量。
- **标准实现**：见 [`ZedDevToolkitPlugin.cs`](../mods/ZedDevToolkit/src/ZedDevToolkitPlugin.cs) 与 [`DevPerfDiagnostics.cs`](../mods/ZedDevToolkit/src/DevPerfDiagnostics.cs)。

### 15.116 4 段主线程解剖锁死 `16.5~17.2ms` `LateUpdate -> Render` 黑洞 / 多 `ContextRendering` 帧首统一结算与 `Canvas.WillRenderCanvases` 6 段细切 + 屏外 `Animator` 对照开关 (`ZedDevToolkit` · 2026-11-27)
- **实机剖面铁证（`LogOutput.log`）**：
  1. **70% 主线程时间锁定在 `LateUpdate` 到首台相机开绘之间**：2 轮剔除首 2 帧热身尖峰后的纯净实测（`FPS=41.4~41.5`, `avgFrame=24.12~24.14ms`, `maxFrame=32.01~33.52ms`, 83 帧无重卡）：`帧末+Fixed物理 = 1.21~1.42ms`、`Update+动画 = 3.22~3.46ms`、`Main Camera CPU = 2.13~2.32ms`、`VehicleCamera CPU = 0.30~0.31ms`、`GPU = 4.05~4.38ms`、86 模组 `0.81ms`、54 原版大总管 `3.34~3.54ms`；唯独 **`LateUpdate -> Render` 区间单独消耗 `16.51 ~ 17.20ms`**；
  2. **活跃组件普查锁定三大高嫌疑源**：场内常驻 `Animator=137~209`（全量启用）、`SortingGroup=3731~4994`、`ActiveMonoBehaviours=9462~12742`（含 `SpriteRectBinder x1978~2761`, `TentacleController x112~134`），且此前部分 `LateUpdate`（如 `ZedRV.RvManager.LateUpdate`、`TentacleController.LateUpdate`、`SightShadeFieldQuad.UpdateScale`）未入榜；
  3. **同一帧多相机分别开启 `ContextRendering` 的计时漏计坑**：逐相机统计显示 `Main Camera=1.00次/帧(2.13~2.32ms)` 与 `VehicleCamera=1.00次/帧(0.30~0.31ms)` 合计 `2.44~2.62ms`，但原单段 `URP渲染CPU提交` 仅录得 `0.33~0.34ms`（恰为单次离屏相机），说明一帧内先走完一次相机渲染回调重置了 `_prevRenderEndTs` 导致后续上下文未能正确合并。
- **工程避坑铁律**：
  1. **跨多相机渲染的帧阶段耗时必须在下一帧 `Update` (`TickPerFrame`) 入口统一结算**：累积一帧内全部 `beginContextRendering`~`endContextRendering` 的 `_fRenderTotalTicks` 与首次 `beginContextRendering` 时刻 `_fFirstRenderBeginTs`，等下一帧进 `Update` 时再与 `_fLastRenderEndTs` 一起结算全帧 4 段与同帧渲染间隙，彻底兼容多相机独立 `ContextRendering`；
  2. **`Canvas.preWillRenderCanvases` / `willRenderCanvases` 零剥离细切黑洞**：`Canvas.add_preWillRenderCanvases` 与 `Canvas.add_willRenderCanvases`（`Canvas.WillRenderCanvases` 无参委托）均未被 Unity 2023 IL2CPP 剥离，可用 `DelegateSupport.ConvertDelegate` 在抓凶 2 秒期间临时挂载并卸载，将 `Late到首渲染` 进一步劈成「Late脚本+Animator/粒子 | Canvas回调 | Canvas重建+SortingGroup渲染前置」；
  3. **必须覆盖全量模组与原版 `LateUpdate` 并用对照开关秒验证**：新增补齐 `ZedRV.RvManager.LateUpdate` 等 6 个模组入口与 21 个经 `LibCpp2IL + Iced` 校验 `SAFE` 的原版 `LateUpdate`/`Update`（含 `TentacleController*`、`SightShadeFieldQuad.UpdateScale` 等，共计 75 个原版入口）；同时在 `WriteSceneBreakdownToLog` 输出 `Animator.cullingMode` 与 `BasicCharacterController.isOnScreen`，并提供 [`ToggleTempDisableOffscreenAnimators`](../mods/ZedDevToolkit/src/DevPerfDiagnostics.cs) 纯内存可逆对照按钮验证 `>26m` 屏外动画器帧率影响。
- **标准实现**：见 [`DevPerfDiagnostics.cs`](../mods/ZedDevToolkit/src/DevPerfDiagnostics.cs) 与 [`DevToolkitPanelUI.cs`](../mods/ZedDevToolkit/src/DevToolkitPanelUI.cs)。

### 15.117 雨雪粒子剔除 `CullWeatherParticlesInParkedRvs` (`12.2~13.3ms`) 与 `RvDeckItemLayerSystem` (`1.0~1.14ms`) 逐项 IL2CPP 跨界雪崩陷阱 & `AsSpan() + m_Position/m_Lifetime` + 纯浮点矩阵预计算零跨界方案 (`ZedRV` · 2026-11-27)
- **实机剖面铁证（`LogOutput.log`）**：
  1. **头号掉帧真凶锁定**：全量挂载 `ZedRV.RvManager.LateUpdate` 后，两轮低帧自动与 F4 深度抓凶实测（`FPS=39.5~40.2`, `avgFrame=24.86~25.30ms`）总模组 CPU `14.27~15.74ms/帧` 中，**`ZedRV` 独占 `13.82~15.43ms/帧`**（其余全部模组合计 `<0.45ms`），其中：
     - **`RvManager.CullWeatherParticlesInParkedRvs`** 单独吃掉 **`12.20 ~ 13.26 ms/帧`（单次峰值 `15.55~23.27ms`）**：雨/雪天只要场上存在任意停驻房车（哪怕已驶出屏幕百米外），每帧即遍历全部天气粒子系统（最多 `1024` 粒/系统），并在热循环内通过 `Il2CppStructArray[i]` 拷贝 `ParticleSystem.Particle` 结构体、走原生属性 `pt.remainingLifetime` / `pt.position` / `tf.TransformPoint`，再对每颗粒子逐一调用 `IsWorldPositionShelteredByAnyParkedRv` -> `PruneAndCollect` + 全部房车 × `TryWorld2DToCabinBp`（每次含多次 `Transform` / `Camera` 跨界），单帧制造数万次 IL2CPP 原生跨界调用；
     - **`RvDeckItemLayerSystem.TickLateUpdate`** 吃掉 **`1.01 ~ 1.14 ms/帧`（单次峰值 `1.35~4.05ms`）**：`UpdateGroundItemsUnderHull()` 每帧无条件扫遍 `BasicItem.activeObjects`（`425~512` 件），逐件读取 `gameObject`/`activeInHierarchy`/`transform.position`，且内层循环对每辆房车重复读取 `rv.Vehicle.transform.position` 并对命中项调用至多 3 次 `TryWorld2DToCabinBp`。
- **工程避坑与优化铁律**：
  1. **粒子热循环严禁 `Il2CppStructArray[i]` 索引读写与原生属性访问**：经 `Mono.Cecil` 核验，`ParticleSystem.Particle` 为 `IsExplicitLayout=True` 的 blittable `ValueType`（公开字段 `m_Position` offset 0、`m_Lifetime` offset 108），且 `Il2CppStructArray<T>.AsSpan()` 直接返回原生数组指针对应的 `Span<T>`。粒子遍历必须使用 `Span<ParticleSystem.Particle>` + `ref pt = ref span[i]` 直接读写 `pt.m_Lifetime` 与 `pt.m_Position`，彻底消灭逐粒 IL2CPP 封送开销；
  2. **天气剔除与遮挡几何判定必须在循环外预提取纯 C# 矩阵与世界 2D AABB**：`Transform.localToWorldMatrix`、`Transform.worldToLocalMatrix` 与 `Camera.orthographicSize`/`aspect` 在每帧进循环前每辆在屏房车（仅筛选 `isInScreen && !layerHiddenFlag`）只读取一次并构造 `RvFastPlaneProjector` / `RvShelterFastEntry`，手写 `Matrix4x4.m00..m23` 浮点乘加（绝不依赖可能被剥离的 `MultiplyPoint3x4`），并用总外接框 `allMinX..allMaxY` 率先秒裁 95%+ 无关粒子/地面物品；同时拆分雨/雪粒子系统缓存列表，避免单一下雨/下雪时无效扫描另一类粒子系统；
  3. **`BasicItem` 车底压层按房车运动签名与物品数动态节流**：无在屏房车时仅做还原并跳过扫描；有在屏房车且坐标/旋转/拓展状态或 `activeObjects.Count` 未变时降频至 `0.25s` 巡检，移动或物品增减时保持 `0.05s` 响应，将热循环内逐车位置读取与 `gameObject.activeInHierarchy` 全部外移至外接框粗筛之后。
- **标准实现**：见 [`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs)（`RvFastPlaneProjector` / `RvShelterFastEntry`）、[`RvManager.cs`](../mods/ZedRV/src/RvManager.cs)（`CullWeatherParticlesInParkedRvs` / `CullWeatherSystemList`）与 [`RvDeckItemLayerSystem.cs`](../mods/ZedRV/src/RvDeckItemLayerSystem.cs)（`HullRvSnapshot` / `UpdateGroundItemsUnderHull`）。

### 15.118 3D 房车双层夹心 Quad 用 `Sprites/Default`（Unlit）叠加缺失 2D 吸顶灯导致车厢内角色发黑与夜间明暗割裂 (`ZedRV` · 2026-11-27)
- **实机故障实证（用户截图 + 源码对照）**：
  1. 玩家在夜间/暗处打开 3D 房车车厢进入后，画面中房车木地板与车内 3D 家具亮如白昼，但站在夹心层中间的 2D 角色却呈一团全黑剪影；
  2. **双重根因**：
     - **原因 A（Quad 自发光不吃 2D 光照）**：[`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs) 原 `CreateCleanDualLayerQuadMaterial` 给 `_bgQuadObj`（`-20`）与 `_fgQuadObj`（`+25`）选用了无受光 `Sprites/Default`（Unlit）材质，完全忽略 URP `GlobalLight2D` 夜间压暗和外部车灯/手电点光，导致地板与家具永远按 100% 原色自发光；
     - **原因 B（3D 车厢漏接车厢吸顶灯 `Light2D`）**：存档字段 `_rec.CabinLightsOn` 与终端「开启/关闭车内暖光灯」此前仅在旧版 2D [`RvParkedEnclosure.cs`](../mods/ZedRV/src/RvParkedEnclosure.cs) 内挂载了 `Light2D`；重制纯真 3D 房车后，[`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs) 从未创建车厢 `Light2D`，角色全黑暴露在低环境光中，而车内壁灯还需摆放且未强制包含角色 `sortingLayerID` 及关闭阴影/体积雾。
- **工程避坑与统一受光规范**：
  1. **双层 3D 渲染 Quad 必须采用纯净 URP 2D 受光材质并显式设白 `_RendererColor`**：`CreateCleanDualLayerQuadMaterial` 优先选用 `Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default")`（次选无 `CircleTransparencyHole` 且非 Unlit 的原生受光材质克隆），确保 3D 车厢平面与 2D 角色 100% 共享同一套 URP 2D 全局光与点光源；因 `MeshRenderer` 不会像 `SpriteRenderer` 自动填充 `PerRendererData`，必须显式调用 `mat.SetColor("_RendererColor", Color.white)` 与 `mat.SetTexture("_MainTex", rt)`/`SetTexture("_BaseMap", rt)` 防黑块；
  2. **车厢 2D 吸顶暖光灯须合法克隆模板并包含角色 `sortingLayerID` + 昼夜自适应补光**：严格遵循 `15.78` 禁裸 `AddComponent<Light2D>()`，克隆合法在役模板灯并立刻 `SetActive(false)` 清子物体与无关组件，通过 `EnsureSortingLayersInclude(..., player.foot1SR.sortingLayerID)` 保证必照亮角色所在排序层，且显式关闭 `shadowsEnabled = false`、`volumetricEnabled = false` 与 `volumeIntensityEnabled = false`；仅在 `IsLocalInsideCabin || (Rv3DDecorateMode.IsActiveFor(this) && !Rv3DDecorateMode.IsRoofModeActive)` 且 `IsCabinLightsActive && BatteryWh > 0.5f` 时激活，结合 `TimeController.instance.globalLight.intensity` 按 `Mathf.Lerp(1.05f, 0.16f, globalI)` 自动调节昼夜亮度，退出车厢/合盖或销毁时同步关停；
  3. **车内复古壁灯同步加固**：[`Rv3DFurnitureManager.cs`](../mods/ZedRV/src/Rv3DFurnitureManager.cs) `SetupEntryLight2D` 统一接入 `EnsureSortingLayersInclude`，并在壁灯分支显式禁用阴影与体积雾。
- **标准实现**：见 [`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs) 与 [`Rv3DFurnitureManager.cs`](../mods/ZedRV/src/Rv3DFurnitureManager.cs)。

### 15.119 IL2CPP IMGUI 零 `GUI.DrawTexture` 像素图标绘制与 `CalcHeight` 零截断悬停详情卡片 (`ZedRV` · 2026-11-27)
- **问题背景**：
  1. 原 [`Rv3DDecorateMode.cs`](../mods/ZedRV/src/Rv3DDecorateMode.cs) 将家具名称、冗长材料清单和选定按钮硬塞进 `368px` 窄侧边栏的固定 `68px` 卡片内，导致材料说明与状态提示行文字严重截断，一页仅能浏览 `4~5` 件家具；
  2. IL2CPP 环境下不仅 `GUI.DrawTexture` / `new RectOffset(...)` 存在写屏障崩溃风险（已纳入 Cecil 红线），经 `Mono.Cecil` 扫描 `UnityEngine.IMGUIModule.dll` 实证 **`GUIStyle.richText`、`fontStyle`、`clipping`、`imagePosition`、`CalcSize` 与 `new GUIContent(Texture)`、`GUI.Label(Rect, Texture)` 在本作中亦已遭剥离（`hasNative=False`）**；而 `new GUIStyle()`（无参构造）、`GUIStyle.CalcHeight(new GUIContent(String), float)`、`Event.current.mousePosition` 与 `GUI.Box(Rect, "", style)` 均保持 `hasNative=True`。
- **工程避坑规范**：
  1. **列表极简名录 + 自适应悬停详情卡片**：列表每行仅占 `38px` 整行点击区，干净呈现单一家具名称；通过 `rowRect.Contains(mouseGui)` 捕捉悬停家具，在侧边栏左/右外侧绘制自动钳位屏幕边界的独立悬浮卡片，并更新 `IsScreenPointOverUI` 同步屏蔽悬浮窗区误点穿；
  2. **零 `DrawTexture` 像素图标安全写法**：从 [`RvCatalogAndAssets.cs`](../mods/ZedRV/src/RvCatalogAndAssets.cs) 读取预裁好的 `64×64` 图标纹理（`FurnitureIconSprites` / `BunkBedIconSprite`），用**无参构造 `new GUIStyle()`** 赋值 `st.normal.background = tex` 缓存（严禁复制带九宫格 border 的 `GUI.skin.box`），再用 `GUI.Box(iconRect, "", st)` 原比例锐利绘制；
  3. **严禁猜死高度截断文字**：对交互提示栏及悬浮卡片中的多行标题、属性标签与功能说明，一律使用 `style.CalcHeight(new GUIContent(text), width)` 按当前字体真实测算总高并留出安全边距；绝不调用被剥离的 `CalcSize` / `richText` / `fontStyle`。
- **标准实现**：见 [`Rv3DDecorateMode.cs`](../mods/ZedRV/src/Rv3DDecorateMode.cs)（`GetFurnitureIconStyle`、`DrawOnGUI` 与 `DrawFurnitureTooltip`）。

### 15.120 `Light2D` 模板冷缺误跳过、`set_pointLightOuterRadius` 不触发重建及 `Mesh.get_uv` 裁剪坑 (`ZedRV` · 2026-11-27)
- **实机故障实证（`LogOutput.log` + `GameAssembly.dll` 反汇编 + `Mono.Cecil` 审计）**：
  1. 将 3D 房车夹心双层 Quad 改为 URP 2D 受光材质 `Universal Render Pipeline/2D/Sprite-Lit-Default` 后，玩家未装手电筒且未开启车头大灯时进入夜间房车，发现车厢内外全暗，且反复点击中控台「开启/关闭车内暖光灯」均完全不亮；
  2. 核对实机 `LogOutput.log` 证实全场景 `TopLights` 中从未出现 `ZedRV_3DCabinWarmLight`（总灯光计数仅变化枪械 `GunLight`），且 `EnsureCabinLightCreated` 因找不到 `handFlashLight`/`headlight` 直接静默返回；反汇编 `BasicVehicle.RefreshHeadLightDisplay` 证实大灯未开过时并不预创建，`Light2D.set_pointLightOuterRadius` (`0x18366BE20`) 仅写入单字段 `movss [rcx+0FCh],xmm1` 并不触发网格与包围球重算，而 `PetSpriteSkin.SetCollarLight` (`0x1811AF9C0`) 则展示了官方标准点光预制体路径 `"FX/URPLight2D"` 与 `"FX/CharacterDefaultLight"`。
- **工程避坑与统一规范**：
  1. **严禁把 `player.handFlashLight` / 车大灯当作唯一 `Light2D` 模板**：新建安全点光辅助 `InstantiateSafePointLight2D` 应按 `Resources.Load<GameObject>("FX/URPLight2D")` → `"FX/CharacterDefaultLight"` → `handFlashLight` → 车大灯 → 场景任意非 Global 在役 `Point Light2D` 五级回退克隆，克隆后立即 `SetActive(false)`、剥离多余子物体和脚本、清空 `lightCookieSprite = null` 并复位 `rotation = Quaternion.identity`，且失败时必须输出警告日志；
  2. **合入全常规排序层并显式触发 `Light2D` 重建**：结合 `SortingLayer.layers`（`native=True`）收集全游戏渲染层（排除 `"Roof"` / `"Bake"` 防穿顶透光）写入 `m_ApplyToSortingLayers`；每次开关从关转开、排序层或外半径变化时显式调用 `MarkForUpdate()` + `UpdateMesh(true)` + `UpdateBoundingSphere()`（Cecil 实证三者均为 `native=True`）；
  3. **昼夜亮度结合 `globalLight.color` 与双层 Quad 全白顶点色 Mesh**：读取 `TimeController.instance.globalLight` 时需兼顾 `intensity` 与 `color` 感知亮度（`0.299*r + 0.587*g + 0.114*b`），避免官方靠色温压暗夜间时误将吸顶灯压低至失效阈值；给 `MeshRenderer` + `Sprite-Lit-Default` 自建独立 1×1 Quad Mesh 显式填充 `Color.white` 顶点色与 `-Z` 法线，且严禁调用已被 Unity 2023 IL2CPP 裁剪的 `Mesh.get_uv`（`native=False`）；
  4. **新增可建家具必须检查反序列化 AttrId 上界区间**：在 [`RvStatePersistence.cs`](../mods/ZedRV/src/RvStatePersistence.cs) 等存读档入口严禁硬编码 `<= FURN_ROOF_SEARCHLIGHT_ID` 闭区间，必须改用 `RvFurnitureSystem.IsCustomFurnitureAttrId(...)` 动态判定；地毯类通用交互屏蔽与舒缓光环亦统一经 `RvFurnitureSystem.IsComfortRug(...)` 判定；
  5. **IMGUI 亮度滑条禁调 `GUI.HorizontalSlider` 与 URP 2D 室内吸顶灯防 Bloom 过曝区间**：经 `Mono.Cecil` 对 `UnityEngine.IMGUIModule.dll` 实证，**`GUI.HorizontalSlider` / `GUI.VerticalSlider` / `GUI.Slider` 全重载均已遭 Unity 2023 IL2CPP 裁剪（`native=False`）**，运行期调出必抛剥离异常；自定义滑条应直接复用 `Event.current`（`MouseDown/Drag/Up`）+ `GUI.Box`（底轨/琥珀填充/滑块）实现零裁剪交互；此外 URP 2D 室内点光若采用低衰减（`falloff=0.28f`）且夜晚叠高强度（`intensity=1.54f`），极易配合游戏全局 Bloom 将浅色地毯/白床单爆成刺眼白斑，实机舒适标定区间应控制在 **`falloffIntensity = 0.50f..0.55f`、默认档夜晚 `intensity ≈ 0.58f..0.65f`（满档封顶 `≈ 1.02f`）**，并附带 `10%..100%` 持久化亮度滑条供玩家按喜好微调。
- **标准实现**：见 [`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs)、[`Rv3DFurnitureManager.cs`](../mods/ZedRV/src/Rv3DFurnitureManager.cs)、[`RvHudAndUpgradeUI.cs`](../mods/ZedRV/src/RvHudAndUpgradeUI.cs)（`DrawAmberSlider` / `DrawCabinLightBrightnessRow`）、[`RvCatalogAndAssets.cs`](../mods/ZedRV/src/RvCatalogAndAssets.cs)、[`RvFurnitureSystem.cs`](../mods/ZedRV/src/RvFurnitureSystem.cs)、[`Rv3DDecorateMode.cs`](../mods/ZedRV/src/Rv3DDecorateMode.cs) 与 [`RvStatePersistence.cs`](../mods/ZedRV/src/RvStatePersistence.cs)。

### 15.121 `InteractManager.UpdateInteract()` 鼠标抢焦根因、`cursorClaimHalfExtent` + `footprintAnchor` 双锚点用法与房车壁灯贴墙渲染 (`ZedRV` · 2026-11-27)
- **反汇编实证（`GameAssembly.dll` · `InteractManager.UpdateInteract` `VA=0x180995450` + `InteractObjectData` 内存布局）**：
  1. **为何紧挨家具时总被脚边物件或地毯抢交互、灶台显不灵敏**：
     - 3D 车内家具锚点 `AnchorGo` 无 2D Collider，无法触发 `HoverBelongsTo`；原版常规轮询对同一 `InteractType.TerrainObject` 用 `minSqrdistanceDic` 比较「距鼠标平方距离（仅当 `inMouseRange` 为真）或距玩家平方距离（当不在鼠标范围内）」——如果玩家脚边正好有地毯或另一件家具距离 `playerSqrDist = 0.01`，即使鼠标指在 `0.25m` 偏外或受 48° 俯视视觉高差影响偏离地面锚点的灶台上，脚边物件仍会以更小距离霸占整张卡片；更早地毯还无条件注册了 `[Y] 拆除回收`，一踩地毯就把整张卡片抢走；
     - `InteractObjectData` 在 `+0x54/+0x58` 原生设有 **`Vector2 cursorClaimHalfExtent`**，在 `+0x38` 设有 **`Transform footprintAnchor`**：在通过基础准入门禁（`playerSqrDist <= maxPlayerInteractRange^2`、`inPlayerRange || inMouseRange`、`IsInSightByRaycast`）后，若光标落入 `anchorPos ± cursorClaimHalfExtent` 矩形框内，按鼠标平方距离取最近者，并在整轮循环结束后 **强制覆写 `nearInteractObjectDic[InteractType.TerrainObject]`**（`0x180997DC0`），优先级压倒地面一切近距普通物件！
     - `footprintAnchor`（`0x180996A6A`）会在算玩家距离时取 `min(distToAnchor, distToFootprint)`，从而兼顾「鼠标指视觉中心、玩家算脚底站位」。
- **工程避坑与统一规范**：
  1. **交互职责严格收口，装饰地毯与沙袋日常零注册**：所有车内 3D 家具日常交互移除 `[Y] 拆除回收`，无主功能家具（全部 `ComfortRug` 地毯与 `FURN_ROOF_SANDBAG_ID`）不建交互锚点、永不注册进 `InteractManager`，所有拆收统一收口到 `[B]` 房车 3D 装修工坊的【拆除回收】模式，并在装修拾取中优先匹配立体家具与壁灯包围盒、再匹配跨穿地毯；
  2. **「鼠标在谁上面就交互谁」必须同时配齐 4 件套**：(1) 将 `AnchorGo` 对齐到 3D 家具视觉重心高度（如 `mountBottomZ + Clamp(Height * 0.48, 0.08, 0.52)`），(2) 把地面 `FootprintGo` 赋给 `iod.footprintAnchor`（灶台/工作台的 `StationGo` 同步停在地脚点），(3) 用 8 角点 2D 投影（随车角动态刷新）计算贴合外框的 `cursorClaimHalfExtent`（舱内固定门/驾驶通道/中控终端同步配置 `cursorClaimHalfExtent` 并将 `interactRange` 收紧至 `1.50f`），(4) 严格确保 **`mouseInteractRange >= cursorClaimHalfExtent.magnitude + 0.35f`** 与充裕 `maxPlayerInteractRange = 2.65f`（防止还没走进 `cursorClaimHalfExtent` 就被前置范围门禁误淘汰）；大世界 2D 房车家具同步配置 `cursorClaimHalfExtent = (0.55f, 0.55f)`；
  3. **壁灯 (`FURN_AMBER_SCONCE_ID = 889923`) 挂墙与同墙 Pass 夹心（含 Unity 左手系 YawStep 符号陷阱）**：
     - 实机截图实锤：`Rv3DFurn3DInstance.SetYawStep` 调用 Unity 左手系 `Quaternion.AngleAxis(yawStep * 90f, Vector3.up)`，叠加 `MapPointBpToUnity(bp) = (-bp.x, bp.z, -bp.y)`（`det = -1` 镜像）后，局部模型前向 `BP(+0, +1)`（即壁灯灯笼朝向）随 `yawStep` 映射到的真实 BP 朝内法线是 **`0→(0,+1)`、`1→(+1,0)`（贴 `-X` 右墙）、`2→(0,-1)`、`3→(-1,0)`（贴 `+X` 左墙）**！此前误套右手/非镜像直觉把 `1` 和 `3` 写反，导致左右两侧墙壁的壁灯背板浮在室内、灯笼反而朝里捅进墙面；已在 `GetWallInwardNormalForYaw`、`GetWallMountSegments` 全面翻转，并通过 `TryNormalizeWallMountedSconceYaw` 在 `SpawnSingleEntry` 时自动纠偏旧档已挂反的壁灯；
     - 装修工坊内壁灯以挂墙中上高度（轻型 `+0.56m`、重型 `+0.60m`）投射射线，经 `TrySnapToWallMount` 磁吸贴合轻/重型及展开后双侧拓展舱实心内壁安全段（自动避开门洞/窗洞/过道/中控终端），`CollidesWithAnySolidFurniture` 与地面家具互不挡路；双层夹心渲染通过 `EvaluateSconceWallInForeground` 直接复用所属最近 `WallSortEntry` 墙段（含 `SlideOutTravelX * _slideOutProgress` 展开偏移）的 `EvaluateWallInForeground` 判定，保证壁灯永远与所贴内墙在同一 Pass 渲染（同时保留 `IsEntryMountedOnWall` 判定以兼容旧档地面壁灯）。
- **标准实现**：见 [`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs)、[`Rv3DFurnitureManager.cs`](../mods/ZedRV/src/Rv3DFurnitureManager.cs)、[`Rv3DDecorateMode.cs`](../mods/ZedRV/src/Rv3DDecorateMode.cs) 与 [`RvFurnitureSystem.cs`](../mods/ZedRV/src/RvFurnitureSystem.cs)。

### 15.122 沙发真实落座 (`Human_SitOnChair`) 与车厢/大世界床铺真实卧姿 (`IsSleeping`) 机制及坐标角度投影 (`ZedRV` · 2026-11-27)
- **反汇编与源码实证（`GameAssembly.dll` · `TerrainObject_Furniture_Chair.SitOnChair` `VA=0x18062EEA0` / `HumanCharacterController.StartSleeping` `VA=0x181011400` / `Wakeup` `VA=0x181030370`）**：
  1. **坐姿动画原版顺序与防 `UpdateSitReturn` 行车瞬移红线**：
     - 原版坐椅完整调用链为：`TurnOffLight()` -> `HolsterWeapon(false, true)` -> `SuspendRuntimeAnimation(10000f)` -> 设位与按水平朝向翻转 `spriteParent.localScale.x` -> `Animator.Play("Human_SitOnChair")` -> `LookAtPosition(seatPos + front * 10f, true)`；
     - `HumanCharacterController.set_movementInput` 在坐姿持续 `0.5s` 后推动方向键会直接将状态机切回 `"Movement"`；且 `UpdateSitReturn()` (`VA=0x18102AB50`) 会依据 `RememberSitReturnPosition` 把角色拽回落座时的世界坐标。因此 **3D 房车移动/驻车车厢内严禁调用 `RememberSitReturnPosition`，并必须在 `TickUpdate` 与 `ApplyActivePoseTransform` 中持续保持 `hasSitReturnPosition = false; hasSitAnchor = false;`**，由 `ExitActiveCabinFurnPose` 经 `TryFindSafeStandBpNearFurniture` 将角色安全归位到沙发前过道；2D 固定地面沙发 (`SitOn2DSofa`) 落座前则需对家具自身非 Trigger `Collider2D` 执行 `Physics2D.IgnoreCollision`，在 `[Space]`、动画退出、对象销毁或入睡时恢复，防止实体碰撞体将角色弹飞；
  2. **`StartSleeping` / `Wakeup` 原版固定偏移与 3D 连续角度/脚底回退投影**：
     - `HumanCharacterController.StartSleeping` 在写入 `sleepPos` 后会根据 `sleepDirection` 附加固定偏移（`2` 加 `(+0.7f, +0.2f)` 且 `eulerZ=90°`，`3` 加 `(-0.7f, +0.2f)` 且 `eulerZ=270°`，`0/1` 加 `(0f, -0.3f)` 且 `eulerZ=0°`），并设置 `Animator.SetBool("IsSleeping", true)`、`m_rigidbody.simulated = false` 与 `SuspendRuntimeAnimation(10000f)`；`Wakeup` 会先把位置还原到入睡前记录的 `m_sleepPositionTemp`、恢复 `simulated = true`、`ResumeRuntimeAnimation()` 并自动执行 `LoadEquipments()` + `PullOutWeapon()`（故 `ExitActiveCabinFurnPose` 仅在 `Sit`/`LoungeLie` 退出时补调 `PullOutWeapon()`，避免正式睡醒重复拔武器）；
     - 此前 3D 房车卧姿不生效是由于 `SnapPlayerToCurrentBp` 每帧用步行地板坐标覆盖 `transform.position`、`TriggerSleep` 直接把局部 `YawStep` 当世界角度传递，且躺憩仅设置站位而未激活 `"IsSleeping"`。现改由 `CabinFurnPoseMode` 状态机统一接管：以三款 3D 床的局部 `-X` 枕头端与床尾端投影到世界坐标系，按 `angleZ = Mathf.Atan2(-headDirW.x, headDirW.y) * Mathf.Rad2Deg` 与自适应脚底回退距离 `backOff = Mathf.Clamp(projHalfLen * 0.92f, 0.42f, 0.62f)`（高度按上铺 `+0.92m`、下铺/沙发床 `+0.34m`、折叠床 `+0.36m` 投影）对齐床垫，上下铺开启 `CoverLowMr` / `CoverUpMr` 前景 Pass 2 盖被夹心，同时在 `OnBeforeCharacterStartSleeping` 预扣原版偏移消除入睡首帧跳动，在 `OnAfterCharacterWakeup` 将角色安全送回当前车厢床边过道；
  3. **Interop 与 2D 四向贴图索引细节**：
     - `TimeController` 无公开 `isSleeping` 属性，探测是否在睡须读取 `player.isSleeping`；
     - `RvCatalogAndAssets.LoadAllUniversalFurnitureSprites` 按 `suffix = { "_s.png", "_n.png", "_e.png", "_w.png" }` 加载，即 `dir = 0/1/2/3` 依次为南/北/东/西，据此映射 2D 沙发正向坐向及 `TriggerSleep` 的 `SofaBed` (`0→2, 1→3, else→0`) / `SleepBed` (`2→2, 3→3, else→0`) 睡向；卡片行通过 `UpsertSingleInteractEntry` 的头插顺序先插 `[T]` 睡觉再插 `[F]` 坐沙发，确保 `[F]` 始终保持第 0 行主交互。
- **标准实现**：见 [`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs)、[`Rv3DFurnitureManager.cs`](../mods/ZedRV/src/Rv3DFurnitureManager.cs)、[`RvFurnitureSystem.cs`](../mods/ZedRV/src/RvFurnitureSystem.cs) 与 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs)。

### 15.123 `ShortcutUI.SetShortcut` 吞物品陷阱、无人遥控自熄火与手刹 `+2` 帧滞留、以及道具 `1×1 → 1×2` 老存档安全迁移 (`ZedRV` · 2026-11-27)
- **反汇编与源码实证（`GameAssembly.dll` · `ShortcutUI.SetShortcut` / `BasicItemUI.DropOn` / `Engine.UpdateEngine` / `BasicVehicle.get_isHandbrakeEngaged`）**：
  1. **`ShortcutUI.SetShortcut(ItemData)` 返回值契约、`cookState = -1` 熟度桶陷阱与武器槽 IL2CPP 判定**：
     - 原版 `ShortcutUI.SetShortcut` 末尾固定返回 `false`（`xor al, al`）；`BasicItemUI.DropOn` 依据返回值判断是否“已转移/消耗物品”。若自定义 Prefix 在跳过原版绑定时错误写入 `__result = true`，玩家将遥控器或道具拖入快捷栏的瞬间就会触发原版销毁逻辑，导致背包物品原地消失！
     - 原版 `SetShortcut` 必须调用 `ItemManager.GetCookStateBucket(itemData)` 写入 `shortcutData.cookState`（**对非食物固定返回 `-1`**）。若 Prefix 错误硬写 `cookState = 0`，下一帧协程 `ShortcutUI.<SetIconImage>d__10.MoveNext` 会调用 `ShortcutManager.GetItemNumberByIdAndCookState(id, 0)`，因 `-1 != 0` 查出数量 `0` 并随即自动执行 `ShortcutUI.ClearShortcut()`，表现为「道具放进快捷栏不消失、但瞬间被弹空放不进去」！因此 Prefix 中必须写入 `GetCookStateBucket`（缺省 `-1`），且在 `ShortcutUI.Refresh` Postfix 中对目标道具残留 `>= 0` 的 `cookState` 自愈修正为 `-1`；
     - 拦截不能放入武器栏的道具时，**必须使用 IL2CPP 安全类型转换 `__instance.TryCast<ShortcutUI_WeaponSlot>() != null`**（禁止直接使用 C# `is ShortcutUI_WeaponSlot`），拒绝后设置 `__result = false; return false;`，并因 `DropOn_Default` 返回 `false` 后可能连续二次进入 `SetShortcut`，拒绝提示须加 `> 0.3s` 节流防抖；同时在 `SetShortcut` 与 `ShortcutUI.Refresh` Postfix 中对目标非正方图标设置 `__instance.iconImage.preserveAspect = true`，防止 `48×96` 竖版图标被正方形快捷栏框挤压变形。
  2. **无人遥控熄火、`isHandbrakeEngaged` `+2` 帧滞留与重型拓展舱误回缩闭环**：
     - `Engine.UpdateEngine()` 会在 `fuelTankData.fuel <= 0` 或 `!vehicle.batteryData.CanStartEngine()` 时于下一物理帧主动熄灭发动机，而旧版 `EnsureEngineRunningForRemote` 既未检出受损引擎部件（`VehiclePartType.Engine` `hp <= 0`）也未校验 `engine.engineRunningFlag` 与启动电瓶余电，导致遥测虽返回 `true` 实则下一帧立刻熄火；现改为先检机身与 `Engine` 部件 HP → 检非电车燃油 → 若启动电瓶亏电且房车生活电池 `>= 12Wh` 则自动执行 `10Wh` DC-DC 搭电并 `SetBatteryPower` → `StartEngine()`（兜底 `OnEngineStart()`）并强制断言 `IsEngineRunning()`，在遥控驾驶/按键持续期间熄火时提供 1.5s 节流重启与明示失败弹窗；
     - `BasicVehicle.get_isHandbrakeEngaged()` 在 `handbrakeInputFrame = Time.frameCount` 之后还会持续 `+2` 帧返回 `true`，且休眠 `Rigidbody2D` 需要唤醒：`FixedUpdate` / `UpdateDriving` 施加遥控油门或自动寻路时必须在 `IsSleeping()` 时调用 `WakeUp()` 并主动将 `handbrakeInputFrame = -999`；
     - 旧版 `IsManualRcDrivingActive` 在松手后永不释放，致使 `Rv3DCabinController` 的 `wantsDrive` 常驻 `true` 并在拓展舱刚展开时立刻触发 `AutoRetractSlideOutForDriving()`，加上 `_pendingMoveLockUntil` 未门控在 `_slideOutProgress > 0.08f` 期间共同锁定车速。现令非键盘遥控静止（无输入且 `velocity.sqrMagnitude < 0.025f`）满 `0.6s` 自动调用 `StopAllRemoteDriving(false)` 释放状态，`StopKeyboardRcCapture()` 同步彻底清理，并将 `wantsDrive` 严格收窄为真实驱动输入。
  3. **道具占格从 `1×1` 升级为 `1×2` 后的老存档防碰撞迁移**：
     - 同步将 `rv_remote_item.png`（`48×96`, `PPU=48`, 0 半透像素, 左上 `2×2` 全透明）与 `attr.itemSize = new Vector2Int(1, 2)` 写入后，旧档既有背包/胸挂/后备箱内的遥控器可能位于底行越界或与紧邻物品重叠；须在进图与绑车时按 `InventoryData.Pointer` 去重校验实际 `1×2`（含 `rotateFlag` `2×1`）占格矩形，发现越界/碰撞后 `RemoveItem` → `SetOccupyDataDirty/EnsureOccupyData` → `TryAddItemWithoutChangeItem`（正/横）→ 移至玩家其他空包 → 最终 `DropItem` 安全掉至脚下，严禁吞物。
- **标准实现**：见 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs)、[`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs)、[`RvCatalogAndAssets.cs`](../mods/ZedRV/src/RvCatalogAndAssets.cs)、[`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs)、[`RvManager.cs`](../mods/ZedRV/src/RvManager.cs) 与 [`RvHudAndUpgradeUI.cs`](../mods/ZedRV/src/RvHudAndUpgradeUI.cs)。

### 15.124 借壳自定义建筑 `TerrainObject.Init` 偏移/缩放/斜影三重污染根因、2.5D 脚线碰撞对齐公式与食物腐烂机制 (`AETerminal v2.1.0`, `GameAssembly.dll` 反汇编实证 · 2026-11-27)
- **实证来源**：排查《避难所智能仓储终端 (AETerminal v2.1.0)》ME 磁盘驱动器等自建建筑「地上模型错位与碰撞体积不对」及核实 ME 存储卡内食物保鲜机制期间，通过 `LibCpp2IL + Iced` 反汇编 `TerrainObject.Init` (`0x1805E32B0`)、`get_spriteBaseLocalPos` (`0x1805F38C0`)、`ApplyStandVisual` (`0x1805DB900`)、`ApplyColliderPolicy` (`0x1805DACA0`)、`GenerateShadow` (`0x1805E0BD0`)、`GetShadowCenterOffset` (`0x1805E2110`)、`RefreshShadowForDirection` (`0x1805ECF80`)、`ItemData.TryGetFoodFreshRatio` (`0x181551E90`) 与 `TerrainObject_Production_Fridge.UpdateRefrigeration` (`0x1806B19D0`)，并逐像素测量 3 张世界贴图包围盒所得一手依据。
- **三大核心实战铁律**：
  1. **借壳自定义建筑读档污染链（`vanillaAttr.spriteOffset` + `randomSize` + `shadowObj`）**：
     - 完工后将 `objectData.objectAttrId` 改写为原版低 ID 家具壳虽可彻底杜绝卸 Mod 报 `Missing Mod`，但读档执行 `TerrainObject.Init` 时，原版会先按壳 ID 取回 `vanillaAttr` 赋给 `obj.attr`，据此设置 `spriteRenderer.transform.localPosition = spriteBaseLocalPos`（叠加壳自带 `vanillaAttr.spriteOffset`）、若 `vanillaAttr.randomSize` 为真则在 `[0.9, 1.1]` 随机缩放且 `50%` 概率 `x = -1` 镜像翻转，再调用 `GenerateShadow()` 以壳属性生成斜影 `shadowObj`；
     - 仅切回 `obj.attr` 并同步 `m_collider.size`/`offset` 无法消去已写入的 `sr.transform.localPosition` 上漂、`localScale` 变形和旧木箱阴影，必须成套归位 **`obj.transform.localScale` / `scalefloat` / `localScaleTemp` -> `sr.transform.localScale` / `flipX` / `flipY` -> `ApplyStandVisual()` / `spriteBaseLocalPos` -> `m_collider` + `ApplyColliderPolicy()` + `RequestNavRescan()`**，并在贴图切换完毕且仅在首次应用时清理旧 `shadowObj` / `outlineGO`，按 `generateShadow` 调用 `RefreshShadowForDirection()` 重建太阳斜影（同时将自定义 `TerrainObjectAttr` 显式设为 `randomSize = false; isHollow = false;`）。
  2. **2.5D 俯视建筑贴图 Pivot 与 `BoxCollider2D` 脚线对齐公式**：
     - 为使 2.5D 建筑最底端实像素稳踩碰撞箱南缘并消除左右空气墙，设贴图高 `H`、底部透明留白 `bottomPad`、物理缩放 `PPU`、碰撞纵深 `colH`，须满足 **`(pivotY * H - bottomPad) / PPU ≈ 0.5 * colH`**；水平中心 `pivotX` 对齐实像素（或底座）水平中点、`colW` 略收窄于底座实宽防空气墙：
       - ME 磁盘驱动器 (`889529`, `64×96 @ PPU=32`, 机身宽 `49px`, `bottomPad=1px`): `pivot=(0.484f, 0.16f)`、`colliderSize=(1.42f, 0.90f)`；
       - 避难所智能仓储终端 (`889527`, `64×96 @ PPU=32`, 机身宽 `46px`, `bottomPad=3px`): `pivot=(0.492f, 0.18f)`、`colliderSize=(1.34f, 0.88f)`；
       - 光纤数据中继杆 (`889530`, `64×128 @ PPU=32`, 底座宽 `20px`, `bottomPad=3px`): `pivot=(0.477f, 0.08f)`、`colliderSize=(0.58f, 0.44f)`。
  3. **原版食物腐烂时间戳机制与第三方虚拟容器**：
     - `ItemData.TryGetFoodFreshRatio` 基于 `(perishTime - (totalGameTime - item.properties[0])) / perishTime` 实时评估保鲜率；唯有通电的 `TerrainObject_Production_Fridge.UpdateRefrigeration` 会定期调用 `FoodRefrigeration.ApplyColdCredit` 后推时间戳实现冷藏保鲜。普通箱柜与仅持久化序列化 `ItemData` 的虚拟存储槽（如 ME 存储卡 `ManagedInv`）会忠实保留原始时间戳，故易腐食物过期倒计时会随游戏时间照常走动。
- **标准实现**：见 [`AETerminalPlugin.cs`](../mods/AETerminal/src/AETerminalPlugin.cs)、[`AETerminalStorageCells.cs`](../mods/AETerminal/src/AETerminalStorageCells.cs)、[`AETerminalFiberNetwork.cs`](../mods/AETerminal/src/AETerminalFiberNetwork.cs) 与 [`AETerminalAirdrop.cs`](../mods/AETerminal/src/AETerminalAirdrop.cs)。

### 15.125 3D 房车车顶/车上射击命中自身底盘 2D 碰撞体触发 `BasicBullet.BulletBounce` 跳弹偏移 (`ZedRV` · `GameAssembly.dll` 反汇编实证 · 2026-11-27)
- **反汇编与源码实证（`GameAssembly.dll` · `BasicBullet.Init` `VA=0x18143C070` / `BasicBullet.UpdateHitCheck` `VA=0x18143D2B0` / `BasicBullet.OnHit` `VA=0x18143C280` / `BasicBullet.BulletBounce` `VA=0x1814394C0` / `BasicArrow.UpdateHitCheck` `VA=0x181437F80`）**：
  1. **车顶射击撞车底跳弹根因**：
     - 3D 房车车顶平台开启时，`Rv3DCabinController.SnapPlayerToCurrentBp` 按 48° 俯视投影将玩家定位到 `zBp ≈ 1.99~2.2m` 对应的 2D 世界坐标（相对底盘碰撞体外侧偏北 `~1.5–2.0m`）；玩家朝下/斜下/两侧开枪时，子弹在底盘 `Collider2D` 外部生成并以 `hit.fraction > 0` 穿入脚下房车底盘（Layer 18）；
     - 原版 `BasicBullet.UpdateHitCheck` 对非 Layer 9 目标读取 `hit.collider.GetInstanceID()` 检查是否命中 `bb.m_hitTargetIdSet`，未命中则调 `OnHit(bestHit)`；而 `OnHit` 对 Layer 18 载具即使通过 `BasicVehicle.ShouldIgnoreVehicleDamageFrom` 免疫了车损，**仍会无条件执行 `EmitHitParticles`（火花）+ `BulletPenetrate` + `BulletBounce`（金属跳弹）**，直接把实弹弹偏；
     - `RvCabinBallistics.OnBulletInitPostfix` 原先仅放行 `IsLocalInsideCabin`，致使 **车顶平台 (`IsLocalOnRoofDeck`)**、**车顶机枪塔**、**视觉假子弹 (`netVisualOnly`)** 及 **`BasicArrow` 弓弩箭矢** 完全遗漏注入自身房车 `Collider2D.GetInstanceID()` 到 `m_hitTargetIdSet`。
  2. **完整防御闭环与动态外框同步**：
     - 对处于本车任一车载位置（车厢内 / 车顶平台 / 车顶机枪塔 / 驾驶位）的玩家射出的实弹、视觉假弹、`playerSideDeviceSource` 设备弹及 `BasicArrow`（含 `fireCharacter == null` 延迟赋主缓冲），一律经 `AddOwnRvCollidersToHitSet` 将车辆本体、`vehicleCollider2D`、全部子 `Collider2D`、`vehicleCollisionHandler` 下子 `Collider2D` 及动态外框 (`_hullBoxCol` / `_slideColLeft` / `_slideColRight`) 写入 `m_hitTargetIdSet`；
     - 车顶平台 / 机枪塔 / 驾驶位走自由射界分支（不参与车厢装甲墙截断），同时维护 `_ownRvIgnoreMap`：每帧 `OnBulletFixedUpdatePrefix` 在原版 `UpdateHitCheck` 前同步动态外框并防止 `m_hitTargetIdSet` 被重置；`OnBulletOnHitPrefix` 兜底识别 `IsOwnRvCollider` 补添 ID 并返回 `result = false; return false;`，令子弹直穿无损耗且绝不触发跳弹火花。
- **标准实现**：见 [`RvCabinBallistics.cs`](../mods/ZedRV/src/RvCabinBallistics.cs)、[`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs)、[`RvRoofTurretSystem.cs`](../mods/ZedRV/src/RvRoofTurretSystem.cs) 与 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs)。

### 15.126 3D 实时旋转喷漆与痛车工坊 IL2CPP 实证防坑（Camera/Font/Canvas 裁剪、MonoBehaviour 局部函数及 3D 预览管线 · `ZedRV` · 2026-11-27）
- **Mono.Cecil + LibCpp2IL / 源码实证**：
  1. **原版 `VehicleSprayPanel` 失效原因与跨端方案**：
     - 原版 `VehicleSprayPanel` 仅调用 `BasicVehicle.CaptureCanonicalSnapshot` 对 `vehicleCamera` 拍一张固定俯视 2D 图再走平面 `ItemPaintCompositor`；真 3D 立体掏空内饰房车没有原版 2D 顶视一体图，无法喷涂左右侧面/车头/车尾与液压拓展舱。绕开策略为在中控涂装页及车外喷漆罐入口（`BasicVehicle.PlayerSprayPaintVehicle` Harmony Prefix 放行安检后拦截房车）直接切入自研真 3D 工坊 `Rv3DPaintStudio`。
  2. **Unity 2023.1.18f1 IL2CPP 易裁剪 UI/Camera 调用（`ZedRvGate` 实测检出）**：
     - `Camera.ViewportPointToRay(Vector3)`、`Font.GetDefault()`、`Canvas.set_pixelPerfect(bool)` 在本游戏 Release 构建中均无原生导出指针，直接调用触发 `STRIPPED_UNITY_CALLS`；
     - 解决方案：用透视投影公式 `(camFwd + camRgt * ((u * 2f - 1f) * tanHalf * aspect) + camUp * ((v * 2f - 1f) * tanHalf)).normalized` 纯托管构造 3D 射线；字体依次从原版界面 `Text`、`Font.CreateDynamicFontFromOSFont` 与场景活跃 `Text` 对象提取；删除 `Canvas.pixelPerfect` 设置。
  3. **`MonoBehaviour` 实例方法内严禁声明 C# 局部函数 (`local function`)**：
     - C# 编译器会把 `MonoBehaviour` 实例方法中的局部函数（例如 `RebuildOwnedDiyTexturesIfNeeded` 内的 `CreateOrUpdateTex`）降级生成无 `[HideFromIl2Cpp]` 特性的私有实例方法 `<...>g__...`，触发 `ClassInjector` 元数据/门禁报错（局部函数无法标注 `[HideFromIl2Cpp]`）；必须提取为类级私有方法并显式标注 `[HideFromIl2Cpp]`。
  4. **离屏 UGUI `CommandBuffer` 3D 工坊重建与游标防剔除铁律**：
     - `BuildOrRefreshCanvas()` 在界面复用或分辨率变化销毁重建旧 `Canvas` 时，**严禁遍历销毁持久共享 3D 材质纹理容器 `_ownedAssets`**（留给 `Dispose()` 统一释放），且 `EnsureStageCameraAndRt` 必须在未重建 `RenderTexture` 的分支下也无条件重新绑定 `_viewportRaw.texture = _stageRt`，防止二次打开工坊中央 3D 视口白板；
     - 地面转台与 3D 画笔/贴纸边框材质须设 `_Cull = 0` 双面渲染，且局部 Z 归零后由 `CommandBuffer` 阶段沿外法线统一抬高 `0.025m`，消除背面剔除隐形与 Z-fighting 闪烁；本地痛车导图采用 `WindowsOpenFileDialog.Show` 在后台 STA `Thread` 中弹窗防主线程卡死，所有自定义涂装图层独立保存为 `Application.persistentDataPath/ZedRV/paint/<uid>.png` 并在 `RvVehicleAttachment.OnDestroy` 销毁自有离灯/亮灯混合贴图防显存泄漏。
- **标准实现**：见 [`Rv3DPaintStudio.cs`](../mods/ZedRV/src/Rv3DPaintStudio.cs)、[`Rv3DMeshBuilder.cs`](../mods/ZedRV/src/Rv3DMeshBuilder.cs)、[`RvStatePersistence.cs`](../mods/ZedRV/src/RvStatePersistence.cs) 与 [`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs)。

### 15.127 IL2CPP 子线程禁调游戏文件窗、StreamingAssets 官方贴纸直读及全屏工坊镜头/角色双重锁定（实机热修实证 · `ZedRV` · 2026-11-27）
- **实机故障与底层机制实证**：
  1. **后台 STA 线程调用 `WindowsOpenFileDialog.Show` 导致进程无日志原生秒退**：
     - 游戏原版 `WindowsOpenFileDialog` 是生成在 `Assembly-CSharp.dll` 中的 IL2CPP 包装类；从未经 `il2cpp_thread_attach` 的普通 .NET `Thread` 中跨线程调用包装方法或其字符串封送逻辑会直接在原生层触发未捕获段错误（进程瞬退，无 `BepInEx` 异常栈）。
     - **唯一安全解**：完全绕开 `WindowsOpenFileDialog`，直接定义 x64 精准 152 字节 `[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct NativeOpenFileName` + `[DllImport("comdlg32.dll", CharSet = CharSet.Unicode)] GetOpenFileNameW` + `[DllImport("user32.dll")] GetForegroundWindow()`；在主线程抓句柄与文案，在纯托管 STA 后台线程内仅做纯 Win32 P/Invoke（显式清零 `AllocHGlobal` 缓冲区并用 `Encoding.Unicode.GetBytes` 末尾补 4 个 `0` 字节构造双 `\0\0` Filter 串），回到主线程再解码贴图。
  2. **官方内置贴纸不显示问题**：
     - 原版官方 8 张 `128×128 ARGB32` 贴纸实体位于 `ZEDZONE_Data/StreamingAssets/PaintDecals/*.png`；仅靠 `ItemPaintCompositor.LoadDecalPixels(id)`（依赖缓存键规范与前缀匹配，且白色线稿贴纸在暗底 UGUI 中容易融暗）易导致列表为空或视觉不可见。
     - **标准修复**：首选直扫 `StreamingAssets/PaintDecals/*.png` 读取全部原生 PNG 字节流并解码构建缩略图，兼备 `ItemPaintCompositor` 去重补充，且在 UGUI 缩略图槽位底层垫加中性灰底衬 `ThumbBg`。
  3. **全屏自研 UI 期间背景角色面向与镜头仍随鼠标偏移**：
     - 仅靠 `OnAnyBlockingPanelOpenPostfix` 检查部分模态标记或仅拦点击事件，未能覆盖 `CharacterInput.anyBlockingPanelOpenExceptConsole`、`CameraControl.canMoveCamera` 与 `CharacterInput.UpdateCharacterInput` 的逐帧鼠标朝向/移动同步。
     - **标准锁定组合**：同时对 `CharacterInput.anyBlockingPanelOpen` (Postfix=true)、`CharacterInput.anyBlockingPanelOpenExceptConsole` (Postfix=true)、`CameraControl.canMoveCamera` (Postfix=false) 与 `CharacterInput.UpdateCharacterInput` (Prefix return false) 全链路接管 `Rv3DPaintStudio.IsOpen`。
- **标准实现**：见 [`Rv3DPaintStudio.cs`](../mods/ZedRV/src/Rv3DPaintStudio.cs) 与 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs#L1152-L1185)。

### 15.128 Steam 创意工坊新建条目自动审核期 `AddItemPreviewFile` 写锁 (`EResult=15`) 与全图路网稀疏内存架构规范（`ZedRoadFix v1.0.3` 实证 · 2026-11-27）
- **实证现象与日志证据（`Steam/logs/workshop_log.txt` & `cloud_log.txt` + `ZedRoadFix` 内存审计）**：
  1. **新建公共条目后连传 6 张轮播图返回 `EResult=15 (AccessDenied)`**：使用 `ISteamUGC::CreateItem` 创建全新条目 `3846459735` 并于 16 秒内完成主包、封面 `preview.jpg`、简/繁/英三语元数据（均 `EResult=1`）及 `AddDependency(3834614258)`（`EResult=1`）后，`cloud_log.txt` 显示 `3846459735_preview_01..06` 已全部上传至 Steam Cloud，但 `SubmitItemUpdate` 提交通用画廊事务在 `committing` 阶段返回 `Access Denied (EResult=15)`（单图探测亦为 `15`），同期公共页面返回待审核状态。这是 Steam 对新建公开条目开启的自动内容检查短暂写锁，**严禁删除 `workshop_item_id.txt` 重新建项**；等待约 10~15 分钟解锁后直接带 `-RepairGalleryOnly -ForceRefreshGallery` 原地补传即可（须确保 `RepairGalleryOnly` 同样支持补绑 `AddDependency`）。
  2. **跨模组订阅路径兼容**：仅通过 `Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)` 找同级目录会在玩家通过 Steam 创意工坊（`...\workshop\content\1211600\<id>\ModName\`）订阅时漏掉本地 `Mods\` 或另一 ID 下的兄弟模组配置；必须同时按「同级 → `Application.dataPath` 上级 `Mods\` → `workshop\content\1211600` 下兄弟目录」三级回退检索。
  3. **全图字节掩码减重与不误炸 `BaseGrid`**：对 `6144×3840` 全图仅留存未读全图网格与稠密新建掩码会常驻浪费 ~45 MB 托管内存，按有变动区块存入 `Dictionary<long, byte[]>` 后实驻内存降至 ~1.3 MB；`BasicChunk.Init` 阶段清普通树（原版 `AutopilotStreetLayer.StampObstacles` 本就不记录普通树木）绝不能调用 `AutopilotRoutePlanner.InvalidateBaseGrid()`，清大废车也仅在 `AutopilotStreetLayer.s_current?.stamped` 已标记过对应区块时才触发作废。
- **标准实现 (`ZedRoadFix v1.0.3`)**：见 [`RoadLegacyAndNemesisBridge.cs`](../mods/ZedRoadFix/src/RoadLegacyAndNemesisBridge.cs)、[`RoadDrivingComfortPatches.cs`](../mods/ZedRoadFix/src/RoadDrivingComfortPatches.cs) 与 `publish_workshop.ps1`。

### 15.129 新存档出生点刷初始载具不可用 `Records.Count > 0` 判旧存档（野外随机刷车先行占坑陷阱 · `ZedRV` 实证 · 2026-11-27）
- **实机故障与日志实证**：
  - 玩家新开存档后出生点附近未刷出初始轻型露营房车。核查日志与 `RvManager` 状态存档可见：区块初始化在开局瞬间先于远处野外（例如区块 `(8, 1)`）生成了一辆可翻新野外破旧房车，使 `store.WildLightSpawnCount` 自增为 `1`（`RvManager.cs#L1737`）并将该记录写入 `store.Records`；紧接着 `TryTickStarterLightRvSpawn`（`RvManager.cs#L1390`）若笼统检查 `store.Records.Count > 0` 来识别“旧存档不打扰”，就会在全新存档第 0 分钟被该野外破车记录误判成旧存档，直接置位 `StarterLightRvSpawned = true` 并跳过赠车。
- **标准修法**：
  1. **剥离野外随机刷车计数**：计算 `wildSpawnedCount = Mathf.Max(0, store.WildLightSpawnCount) + Mathf.Max(0, store.WildHeavySpawnCount)`，仅当 `store.Records != null && store.Records.Count > wildSpawnedCount` 时视为存在非野外自带/玩家存档房车（`hasPlayerOrNonWildRv`），且结合 `gd.playTime` 分档（总游玩超过 `180f` 秒，或存在非野外房车记录且游玩超过 `30f` 秒）再执行旧档跳过保护（`RvManager.cs#L1447-L1449`）。
  2. **密集出生区搜位兜底**：`TryPickOutdoorStarterRvPosition`（`RvManager.cs#L1580-L1597`）在首次标准半径找不到空地时启用 `relaxedRadius` 放宽避障检测包络（缩减占地面半宽半高并放宽外围搜索半径），确保出生点周围障碍偏多时仍能落车（注：本次已完成源码修改与同步，游戏内开新档复测待实机确认）。
- **标准实现**：见 [`RvManager.cs`](../mods/ZedRV/src/RvManager.cs#L1390-L1605)。


### 15.130 载具上车不可重置满血击穿维修系统＋高价值自定义载具锁底防爆机制，及 2026-11-27 官方新版 `Tire.UpdateTire` 改名（`ZedTitanMech` 实证 · 2026-11-27）
- **实证闭环漏洞与官方版本变更**：
  1. **上车回满血击穿维修闭环**：若在 `BasicVehicle.OnCharacterGetInVehicle` Postfix 或召回逻辑中调用回满 `bodyworkData.hp` 与能量的初始化方法，玩家打残后仅需下机再上机即可免费秒回满血，直接架空龙门架维修、耗材与自修核心；必须拆分为「生成原型机专用回满 (`TopUpVitalStats`)」与「登舱维稳 (`EnsureHostVehicleSystemsHealthy`)」，且 `ConfigureHeadlightsAndTitle` 仅在 `hp < 0f` 时兜底初始化，严禁把 `0f`/受损血量重置回满。
  2. **高价值模块化载具锁底 `>= 1f` 进入过载瘫痪保护**：原版汽车零血触发 `DestroyVehicle()` 时会清毁载具对象；自定义多部件+大货舱载具若未在 `BasicVehicle.OnHit` Prefix/Postfix 及自定义子弹命中扣血处统一将血量钳制在 `ArmorDisableHpFloor = 1f`，并移除登舱前因 `vehicleBodyWorkHP <= 0f` 调用 `RemoveVehicleCleanly` 删机的分支，则会一爆丢光全部心血部件与战利品；触底后自动锁死熄火禁点火、冒烟告警，并在 `ToolSelectPanel` 提供「野外应急焊补（耗铁块 `×4` 恢复 `15%`/上限 `50%` 解除瘫痪）」，与基地龙门架 `100%` 大修衔接成完整闭环。
  3. **`2026-11-27` 官方新版将 `Tire.FixedUpdate` 重构为 `Tire.UpdateTire`**：`GameAssembly.dll`（`2026-11-27 04:13`）已移除 `Tire.FixedUpdate()` 并由 `Tire.UpdateTire()`（实测 `va=0x180bdf3f0`, `share=1`, 前 6B 为安全序言）替代，定制轮毂/机甲载具屏蔽轮胎逻辑须改挂 `nameof(Tire.UpdateTire)`。
- **标准实现 (`ZedTitanMech` v2.1.0)**：见 [`TitanMechAttachment.cs`](../mods/ZedTitanMech/src/TitanMechAttachment.cs)、[`ZedTitanMechPlugin.cs`](../mods/ZedTitanMech/src/ZedTitanMechPlugin.cs) 与 [`TitanCockpitHud.cs`](../mods/ZedTitanMech/src/TitanCockpitHud.cs)。

### 15.131 独立 JSON 侧边存档早于游戏本体存档锁定一次性事件触发未保存强退回档丢车（两阶段落盘确认与孤儿幽灵自愈 · `ZedRV` 实证 · 2026-11-27）
- **实机故障与状态实证**：
  - 玩家新建存档后出生点已成功刷新初始轻型露营房车，但**未触发游戏本体存盘即直接关闭游戏**，重新读取该存档时出生点房车彻底消失。
  - 排查存档快照 `<USER_LOCAL_DIR>` 证实：`TryTickStarterLightRvSpawn` 在刷出初始车瞬间就置位 `StarterLightRvSpawned = true` 并调用 `RvStatePersistence.SaveCurrentWorld()` 将该标牌及满电车档 `0ae9bae8bc8e` (`BatteryWh: 457.78`, `OwnerKey: "steam:..."`) 提前写死入独立 JSON。玩家直接退游后游戏本体世界/玩家车辆与区块均回滚至开局无车状态，但下次进入世界读取 `ZedRV` 独立 JSON 时因看到 `StarterLightRvSpawned: true` 而跳过生成，同时独立 JSON 中还多出一条在世界中并不存在的孤儿幽灵记录。
- **标准修法（两阶段主存档确认 + 未保存回滚自愈）**：
  1. **`RvWorldStore` 新增双字段 (`RvStatePersistence.cs#L295-L296`)**：`StarterLightRvUid` 与 `StarterLightRvWorldSaved`（刷出瞬间仅置 `StarterLightRvSpawned = true` 与 `StarterLightRvWorldSaved = false`，绝不封死）。
  2. **真正在游戏本体存盘时才永久上锁**：`EnsureAllLiveRvsPersistedInGameData`（被 `InGameController.SaveCurrentGameData` / `SaveWorldThenGameCoroutine` Prefix 调用）末尾执行 `ConfirmStarterRvWorldSavedOnDisk`（`RvManager.cs#L1214`, `#L1661-1682`），仅在主存档存盘流程中将 `StarterLightRvWorldSaved = true` 同步随盘写入，从而保证已正常保存过的存档永远不再重复刷车。
  3. **重进未满 180s 且 `!StarterLightRvWorldSaved` 时跨三端实测并自愈 (`RvManager.cs#L1441-1466`, `#L1537-1724`)**：若检测存活房车 (`_scratchRvs`)、`gd.playersVehicles` 列表以及玩家周围 `5×5` 区块（`mc.chunkDataCache.TryGetValue`）均无 `StarterLightRvUid` 或任何玩家归属房车，则调 `CleanupUnsavedStarterGhostRecords` 精准剥离幽灵记录（保留 `BatteryWh < 100f && string.IsNullOrEmpty(OwnerKey)` 的野外随机破车不误删，同时兼容清理不带 `StarterLightRvUid` 的旧版孤儿记录），重置标志并当场补发初始房车。
- **标准实现**：见 [`RvStatePersistence.cs`](../mods/ZedRV/src/RvStatePersistence.cs#L290-L298) 与 [`RvManager.cs`](../mods/ZedRV/src/RvManager.cs#L1214-L1724)。

### 15.132 官方超屏容器滚动视口与可滑动小视图（`InventoryGridScrollView` / `InventoryScrollIndicator` / `InventoryScrollMinimap`）机制与 `AETerminal` 接入铁律 (`GameAssembly.dll` 反汇编实证 · 2026-11-27)
- **实证来源**：通过 `LibCpp2IL + Iced` 反汇编 `InventoryGridScrollView`（`Fit`/`Configure`/`TopLeftPosition`/`PageToward`/`LateUpdate`/`HalfRange`/`ClampPosition`）、`InventoryScrollIndicator`（`Layout`/`LayoutMinimap`/`TryFitMinimap`/`TickMinimap`/`ShowMinimap`/`RebuildMapTexture`/`SeekMinimap`）、`InventoryScrollMinimap`（`OnPointerDown`/`OnDrag`）、`InventoryGridScrollRect.OnScroll` 与 `LootInventoryPanel`（`GetMaxVisibleGridSize`/`Refresh`/`SetRectPosition`），并经 `Mono.Cecil` 核对全部公有签名。
- **五大核心避坑法则**：
  1. **`GetMaxVisibleGridSize(xOffset)` 是可视视口总开关**：`LootInventoryPanel.SetRectPosition` 将其返回值直接传给 `InventoryGridScrollView.Fit(this, maxVis)` 决定是否启用原生滚动视口与小视图。第三方超屏面板必须对目标 `inventoryData` 后置覆写为精确单屏格像素尺寸 `(_viewCols * cellSize + 1f, _viewRows * cellSize + 0.5f)`（严禁在 `_fitStage != 0` 测量阶段介入，且空投偏移对齐期间不得取 `Mathf.Min(__result.x, ...)` 以免压出横向滚动条）。
  2. **坐标方向与 `PageToward` 符号陷阱**：`TopLeftPosition()` 返回 `(+halfX, -halfY)`，即**顶部为 `-halfY`，向下滚动查看下方物品时 `contentRT.anchoredPosition.y` 增大（向 `+halfY` 移动）**；而 `PageToward(Vector2Int dir)` 内部会对 `dir` 取反再累加位置，故 **`new Vector2Int(0, -1)` 才是向下翻页、`new Vector2Int(0, 1)` 才是向上翻页**，不可写反。
  3. **`Configure` 变行自动归顶重置陷阱**：每当 `gridSize` 发生变化，`InventoryGridScrollView.Configure` 都会把 `anchoredPosition` 强制拉回 `TopLeftPosition()` 并置 `openFlashPending = true`。因此局内局部刷新/重建窗口时必须在重建前记录 `scrollDownPx = contentRT.anchoredPosition.y - TopLeftPosition().y`，并在 `lp.Refresh()` 完成后恢复位置且清 `openFlashPending = false`、同时调用 `indicator.MarkOccupancyDirty()`。
  4. **`TryFitMinimap` 行数安全阈值（`minimapAllowed` 防熄灭）**：小视图按最小 `1px/格` 检查 `(rows + 4*pad + 8) <= visibleH` 且总面积 `<= 30%`，总行数过大时会令 `minimapAllowed = false` 导致小视图整块消失。故应动态钳位最大单页连续展开行数为 `Math.Max(visRows + 16, Math.Min(180, (int)Math.Floor(visRows * cellSize * 0.72f) - 20))`，极端超标再由外部分页兜底。
  5. **IMGUI 滚轮不拦截与小视图常显保活**：原版 `InventoryGridScrollRect.OnScroll` 仅在事件未提前被 `Event.current.Use()` 吞掉时生效；鼠标位于网格面板时必须放行滚轮事件，仅在鼠标悬停右侧自绘工具栏时由 mod 手动 `ClampPosition` 滚动并 `e.Use()`；如需小视图常显，可在按住鼠标拖物间隙以外维护 `showTimer` 与 `ShowMinimap(1.5f)`。
- **标准实现**：见 [`AETerminalPlugin.cs`](../mods/AETerminal/src/AETerminalPlugin.cs) 与 [`AETerminalAirdrop.cs`](../mods/AETerminal/src/AETerminalAirdrop.cs)。

### 15.133 只读影子窗口与 `BasicItemUI` 多路快捷转移刷物陷阱 & `InventoryPanel.OnItemDroppedOnPanel` 致命 ICF 禁区 (`AETerminal` · 源码与二进制反汇编实证 · 2026-11-28)
- **问题机制**：
  - 在远程空投配装界面的终端货架（`_isAirdropTerminalSession`）等采用 `SafeCopyItemData` 生成只读影子副本展示、且跳过逐帧 `ReconcileWindow()` 对账的容器界面中，仅挂载 `BasicItemUI.TryQuickTransferToOpenContainer` 并在 `BasicItemUI.OnPointerClick` 遇到 `Shift`/`Ctrl` 时 `return false` 放行给原版，会导致原版继续触发 `BasicItemUI.TryShiftTransferToOpenContainer`、`TryHandleSplitQuickTransferClick` 或 `TakeItemToPlayerFromSource`，将影子副本直接搬进玩家背包，而真实基地容器完全未扣减，造成无限复制漏洞；
  - **高危启动闪退禁区**：基类方法 **`InventoryPanel.OnItemDroppedOnPanel(BasicItemUI)` (`0x18040ca10`)** 在 `GameAssembly.dll` 中仅为 `3` 字节空壳（`xor al,al; ret; int 3...`），**`share=594, ret6=True`**，被 MSVC `/OPT:ICF` 与全游戏 `594` 个返回 `false` 的方法（如 `GameConfigs.IsChannelDisabledMonster`、`BasicAI.get_canVoxelClimb` 等）合并共用同一入口地址；一旦挂钩即会在游戏启动加载其他模组或配置阶段瞬间引发 `DMD<InventoryPanel::OnItemDroppedOnPanel>` 空引用与 `coreclr.dll` `0xc0000005` 闪退！
- **防坑铁律**：
  1. **只读影子槽点击必须在修饰键分支之前接管**：`HandleItemPointerClick` 在进入 `kb.leftShiftKey` / `leftCtrlKey` 放行前须优先判定 `_isAirdropTerminalSession && isTerminalSlot`，按下修饰键直接转走快捷装舱，绝不放行给原版；
  2. **多入口快捷转移与拖拽双击全面兜底封死（严禁挂钩 `InventoryPanel.OnItemDroppedOnPanel`）**：经 `LibCpp2IL + Iced` 二进制检验确认安全（均 `share=1, ret6=False, jcc6=False`）的拦截链路为：`BasicItemUI.TryShiftTransferToOpenContainer`、`TryHandleSplitQuickTransferClick`、`TakeItemToPlayerFromSource`、`TakeItemToPlayerForDeploy`、`OnLeftMouseButtonDoubleClick`、`OnRightMouseButtonDoubleClick`、`DropItem`、`DropOn`，双向防拖放必须改挂子类安全入口 **`BasicItemUI.DropOn_Default`**（以 `__2` 判定拖入目标面板）与 **`BasicItemUI.DropOn_MultiOnPanel`**（以 `__1` 判定目标面板），并配合 `AllowUserTransferIntoInventory` 在 `_isAirdropTerminalSession` 会话下拒绝存入；
  3. **编译即门禁**：[`build_aeterminal.ps1`](../mods/AETerminal/src/build_aeterminal.ps1) 已全面移除 `NetChatSync.OnClientReceive` 补丁并清空 `LegacyJccWhitelist`，改为与 `ZedRV` / `ZedTitanMech` 对齐的 `Append (!NetworkManager.isHost)` + `ShowSpeechBubble` + `OnHostReceive` 安全三挂钩方案，永久嵌入 Stage-3 `LibCpp2IL + Iced` 真正零白名单、零违规二进制安全硬门禁——任何补丁命中 `ICF share > 1` / `RET in 6B` / `JCC in 6B` / `Unresolved VA` 会立即删除坏产物并阻断编译。
- **标准实现**：见 [`AETerminalPlugin.cs`](../mods/AETerminal/src/AETerminalPlugin.cs) 与 [`build_aeterminal.ps1`](../mods/AETerminal/src/build_aeterminal.ps1)。

### 15.134 联机跨岛代理读盘、`secondIslandData` / `storyModeData` 取一岛 `mapId` 与 `FlushModifiedExternalDiskChunks` 写回陷阱 (`AETerminal` · `Mono.Cecil` 与源码审计实证 · 2026-11-27)
- **问题机制**：
  1. **客机跨岛后房主用当前二岛 `mapId` 检索一岛坐标**：主客机同在第一岛绑定基地并前往第二岛后，原联机协议（`AD_QRY`/`AD_TAKE`/`AD_RET`/`AD_UPG`）`meta` 仅传 `x|y|z` 而不带 `mapId`，`BuildSwitchableBaseList` 亦误将 `REMOTE_HOST` 的 `MapId` 覆写为当前 `mapData.mapId`；房主 4 个远程处理器又固定取当前所在地 `curMid`（二岛）传入 `CollectBoundTerminalTargetsForBase`，导致必定查出 `0` 容器；同时客机分支只要 `targetGameId == REMOTE_HOST_GAME_ID` 即无条件置 `sameLiveMap = true`，跨岛后易误判本地活跃图；
  2. **房主代理跨岛扣货漏掉外部磁盘落盘**：当被调用基地位于未加载的另一座岛屿（Mode C 外部 `.chunk`）时，房主 `OnHostHandleRemoteAirdropTake` 与 `OnHostHandleRemoteAirdropUpgrade` 此前给 `CollectBoundTerminalTargetsForBase` / `WithdrawItemsFromBoundTerminal` 传了 `null` 外部句柄且未调用 `FlushModifiedExternalDiskChunks`，跨岛取货或扣除升级材料只会改在内存反序列化副本上而不写入磁盘存档。
- **标准修法**：
  1. **向下兼容扩展 4 段 `meta` 协议 (`x|y|z|mapId`) + 保留 `PROP_AE_MAP_ID`**：客机 `AD_QRY` / `AD_TAKE` / `AD_RET` / `AD_UPG` 一并附带 `_boundMapId` / `originMapId`，且 `CollectBoundTerminalTargetsForBase` 的 `isRemoteClient` 分支比对 `targetMapId == curMapId`；
  2. **房主 7 级智能基地解析与老存档自学习 (`ResolveHostRemoteAirdropBaseTargets`)**：依次按「请求 `mapId` → 锚点解析缓存 → 当前 `curMid` → `_savedHomeBases` 坐标匹配 → `GameData.secondIslandData.inactiveMapConfigData.mapId` / `island2MapId` 与 `storyModeData.islandList` → 同存档其余已存基地 → 同存档所属目录且锚点 `3×3` 含非零 `.chunk` 的磁盘目录兜底」解析（严禁在 `MonoBehaviour` / `partial class` 实例方法内部写 C# 局部函数，辅助入队须抽为 `[HideFromIl2Cpp]` 静态方法），并通过 `AD_QRY_R` 的 `meta` 自动回授真实 `mapId` 更新客机内存与手中呼叫器属性，令老存档客机无需回一岛重绑；
  3. **远程代扣必传 `dirtyExternalChunks` 并刷盘**：`OnHostHandleRemoteAirdropTake` / `OnHostHandleRemoteAirdropUpgrade` 传入并调用 `FlushModifiedExternalDiskChunks(dirtyExternalChunks)`。
- **标准实现**：见 [`AETerminalAirdrop.cs`](../mods/AETerminal/src/AETerminalAirdrop.cs)。

### 15.135 跨模组软联动定量抽油（`VehicleFuelTransfer` 限容）与接管 `MinimapPanel._instance` 渲染屏幕对齐雷达的守则（`ZedTitanMech` v2.2.0 实证 · 2026-11-27）
- **实证要点**：
  1. **跨模组零硬依赖软检测＋油罐按需定量抽取**：禁止在子模组 `.csproj` 直接引用另一个功能模组 DLL（防止未装单模组时直接无法加载）；统一以 `InventoryItem` ID 字符串表匹配工业模组物品（如 `xiyue.industry.nuclear.rtg_cell`、`xiyue.industry.nuclear.fuel_pellet` 等）并在运行期探知是否启用工业规则。向原版可蓄液油罐抽油加注自定义反应炉时，调用 `VehicleFuelTransfer.AddFuelFromContainer(VehicleData, VehiclePartData, ItemData)` 前须在 `try/finally` 中暂将 `vd.vehicleFuelTankSize` 设为本次实际缺口且将 `ft.fuel = 0f` 后再写回，避免整桶倒空浪费或溢出。
  2. **接管原版小地图为相控阵雷达且保持屏幕朝向一致**：必须通过 `MinimapPanel._instance`（严禁访问 `.instance`）获取 `windowRoot`，将自绘雷达挂为 `windowRoot.transform` 的最顶层子节点并暂隐 `mapContent`、`markerLayer`、`placeLayer` 等内部图层而非关闭 `windowRoot` 自身；恢复时按记录的激活状态还原内部图层避免破坏原版开关记忆。雷达目标相对坐标与炮塔指针角度严禁直接写死世界 XY，须以 `CameraControl.mainCam ?? Camera.main` 的 `transform.right` / `transform.up` 正交点积投影到屏幕平面。
- **标准实现 (`ZedTitanMech` v2.2.0)**：见 [`TitanPowerFuelSystem.cs`](../mods/ZedTitanMech/src/TitanPowerFuelSystem.cs) 与 [`TitanReconRadarHud.cs`](../mods/ZedTitanMech/src/TitanReconRadarHud.cs)。

### 15.136 原版 `HeadgearHiddenMode` 三态隐藏机制与排查/UI 恢复入口 (`Assembly-CSharp.dll` + 实机日志实证 · `ZedArsenal` · 2026-11-28)
- **实证现象与根因**：
  - 玩家穿戴自定义或原版头盔/口罩后外观“不显示”，即便角色节点 `headDecorationObject` 已有 `renderers=1` 且 `sortingOrder` 已置顶仍看不见。核查实机日志 `[ZedArsenal] 头盔外观同步: ..., headgearHiddenMode=2` 及 `CharacterEquipmentData` / `PlayerPanel` 签名证实原版存在三态开关：
    - `HEADGEAR_SHOW_ALL = 0`（头盔、帽子与口罩全显示）
    - `HEADGEAR_HIDE_HAT_MASK = 1`（隐藏帽子与口罩，仍显示头盔）
    - `HEADGEAR_HIDE_HAT_MASK_HELMET = 2`（帽子、口罩、头盔全部隐藏）
  - 切换按钮绑定在 `PlayerPanel.HelmetToggleButtonOnClick()` / `RefreshHelmetToggleButton()`（即背包面板右侧人物剪影右下角三个圆角方按钮最上方的头盔图标开关），随存档持续记忆。
- **防坑要点**：
  - 自定义头饰模组除检查 `BindMainTex(sr)`、`CoverHair`、`HeadgearTopSortingOrder` 外，应在 `RefreshWornHeadDecorationSprites` Postfix 中仅于单次诊断日志 `LogInfo` 里记录 `human.HeadgearHiddenMode`（头盔受 `>= 2` 影响、口罩受 `>= 1` 影响）以供排查；切勿强行篡改玩家的 `HeadgearHiddenMode` 个人偏好，也不要在游戏画面内反复弹出 UI 提醒，以免干扰习惯常隐头饰的玩家并造成刷屏。
- **标准实现**：见 [`ArsenalArmorSystem.cs`](../mods/ZedArsenal/src/ArsenalArmorSystem.cs)。

### 15.137 `TerrainObject_SupplyBox` 信号枪空投鉴定、`TerrainObjectData.properties` 槽位索引与分层抽池二次稀释陷阱 (`GameAssembly.dll` 反汇编实证 · `ZedArsenal` · 2026-11-28)
- **反汇编与 Cecil 实证（`DropingFlare::OnFlareDroped` / `InGameController::TalkieAirDrop` / `TerrainObject_Furniture_Inventory::GenerateLootItems` / `ApplyLootBoost` / `TerrainObjectData::SetProperty`）**：
  1. **`TerrainObjectData.SetProperty(int index, string)` 与 `ItemData.SetProperty(string key, string)` 签名完全不同**：
     - `TerrainObjectData` 并无字符串字典键接口，而是变长 `string[] properties` 数组索引器（写入高位 `index` 时内部按 `index + 1` 重新分配数组并将未赋位填为 `""`）。原版 `TerrainObject_Furniture_Inventory::ApplyLootBoost` (`0x180637486`) 已实占 **`index = 25` (`0x19`)**，保险箱/门/作物等常用 `0..2`，`TerrainObject_BossArena` 用到 `20` (`0x14`)。自定义家具/空投去重持久化写 `TerrainObjectData` 时**绝对不可瞎占低位 `0..25`**，且 `TerrainObject_SupplyBox` 自身不读写 `properties`，可使用更高独立安全槽（如 `36`）。
  2. **区分“信号枪空投”与“对讲机剧情空投”唯一依据是 `TerrainObject_SupplyBox.explosionFlag`**：
     - 两者同为 `attr.id == 514` 的 `TerrainObject_SupplyBox`：对讲机剧情空投 (`InGameController::TalkieAirDrop`, `0x18126BFDE`) 显式设 **`explosionFlag = false`** 且塞入固定新手物品；信号枪空投 (`DropingFlare::OnFlareDroped`, `0x1813EF769`) 设 **`explosionFlag = true`** 并绑定 `FlareGunAirDropConfigs` 走 `GenerateLootItems`。战利品强化 Postfix 必须校验 `supplyBox != null && supplyBox.explosionFlag`，防止破坏新手对讲机教学补给。
  3. **空投箱不能套用常规军区 55% 降级规则与 `1..maxT` 合并重抽池**：
     - 此前 `ArsenalZoneLootSystem` 未给空投设立 `IsAirdropBox` 豁免标记，导致空投内随出的 Tier 3 武器/重甲有 `55%` 直接被降级成 Tier 2；同时 `RollReplacement` 查询 `1..3` 合并池与常规高指数 (`1.35f`) 反稀有度加权会让顶配重武占比被严重稀释；且 `specifyItemGenerationList` 直接走 `ItemManager.GetRandomDataByAttr` 绕过 `GetRandomLootItemData`。因此应同时：(a) 在 `OnAfterRollLootItem` 对 `IsAirdropBox` 免降级并按单层精确池 `_exactTierCandidateCache[(type, exactTier)]` 辅以平缓稀有度指数 (`0.72f`) 升档；(b) 在 `GenerateLootItems` Postfix 中于首次生成后扫描整箱真实掉落，于灾变/单岛空投给予高概率纯 Tier 3 补发（需显式过滤跨模组联动独占品）。
- **标准实现**：见 [`ArsenalZoneLootSystem.cs`](../mods/ZedArsenal/src/ArsenalZoneLootSystem.cs) 与 [`ZedArsenalPlugin.cs`](../mods/ZedArsenal/src/ZedArsenalPlugin.cs)。

### 15.138 双轨条件编译隔离未公开新功能发布工坊：共享 Helper 防误封、Steam `8000` UTF-8 字节上限与发包前四重防泄密门禁 (`AETerminal` · 实证 · 2026-11-28)
- **实证背景**：在不剥离本机 `v2.1.0` 开发版（含未公开 ME 磁盘驱动器/存储卡/光纤数据中继杆）源码的情况下，通过预处理符号 `AE_HIDE_ME_AND_FIBER` 独立编译提交纯旧功能+修 Bug 的 `v2.0.9` 公开工坊更新。
- **三大工程避坑铁律**：
  1. **严禁对被旧版复用的底层加载工具误加新功能开关拦截**：[`AETerminalStorageCells.cs`](../mods/AETerminal/src/AETerminalStorageCells.cs) 中的 `GetStorageAssetsSpriteDir`、`LoadExternalSpriteSafe` 与 `CreateBlueprintGhostSprite` 同时承担了公开版【避难所智能仓储终端】独立像素外观 `world_ae_smart_terminal.png` 的加载工作；必须保留它们可被调用，仅将新建筑/存储卡/光纤相关的 Harmony `AETerminalPatches` 包裹在 `#if !AE_HIDE_ME_AND_FIBER` 内（实测补丁总数从 `233` 降至 `199`），并在全部入口方法首行补 `ENABLE_ME_STORAGE_AND_FIBER` 守卫，同时为初始化看门狗与工具栏高度预留双分支，防止隐藏模式下卡住或底部留白；
  2. **编辑替换片段不可过短以免全文件误命中**：修改 `AETerminalPlugin.cs` 等大文件时，仅写 `if (!_isAirdropTerminalSession)` 这类高复用短条件作为替换目标会在多处展开，必须包含邻近上下文并立即回读复核；
  3. **Steam 创意工坊三语描述 UTF-8 `8000` 字节硬限与跨词撞车审计**：一个中文汉字占用 `3` UTF-8 字节，`description_bbcode.txt` 一旦达到 `8012` 字节即被 Steam 与 `publish_workshop.ps1` 拦截，改版文案需压在 `7900` 字节以内；发包前必须由脚本对暂存目录执行四重校验（DLL 反射验证 `MOD_VERSION` 与 `0` 新建 Harmony 补丁/类型、资源文件白名单清点、三语 BBCode 长度与正则清扫、`README_使用说明.md` 连带跨词如「外部磁盘存档/老家终端磁盘库存」排查）。
- **标准实现**：见 [`build_aeterminal.ps1`](../mods/AETerminal/src/build_aeterminal.ps1)、`publish_workshop.ps1`、[`AETerminalPlugin.cs`](../mods/AETerminal/src/AETerminalPlugin.cs)、[`AETerminalStorageCells.cs`](../mods/AETerminal/src/AETerminalStorageCells.cs) 与 [`AETerminalFiberNetwork.cs`](../mods/AETerminal/src/AETerminalFiberNetwork.cs)。

### 15.139 `BasicVehicle` 车灯冷缺＋无手电触发裸 `AddComponent<Light2D>()` 致开灯 `GetTopMostLitLayer()` 卡死（`ZedTitanMech` 全仓三处光源清除实证 · 2026-11-28）
- **实机故障与日志实证（关联 `15.78`、`15.120`）**：
  - 玩家驾驶机甲未装配手电、且宿主车辆未开过车灯（`headlight_Left/Right == null`）时，按下机甲开灯按键瞬间游戏画面彻底冻结卡死；检查 `Player.log` 实证连续抛出 **`906` 次** `NullReferenceException` at `UnityEngine.Rendering.Universal.Light2D.GetTopMostLitLayer ()` → `RendererLighting.CanCastVolumetricShadows` → `Render2DLightingPass.Execute`。
  - 根因：`CreateSingleChestSpotlight` 在模板缺失时退回裸 `AddComponent<Light2D>()` 且开启 `volumeIntensityEnabled = true`，开灯激活即触发空 `m_ApplyToSortingLayers` 阻塞渲染管线；同类潜伏回退还存在于火神炮枪口闪光回退与战斗脉冲光 `SpawnPulseLight`。
- **全仓统一避坑标准**：
  1. **严禁保留任何裸 `AddComponent<Light2D>()` 回退**（含武器枪口光与战斗粒子脉冲光）：统一通过五级安全模板克隆工厂 `TitanMechVfx.InstantiateSafePointLight2D` 获取合法模板（车灯模板 → `FX/URPLight2D` / `FX/CharacterDefaultLight` → `playerCharacter.handFlashLight` → 场景非全局 `Point Light2D`），无可用模板时宁可延迟重试或跳过脉冲点光也不裸建；
  2. **显式关闭阴影与体积光照 + 激活前 `HasValidSortingLayers` 绝对门禁**：克隆或自建子灯光统一配置 `shadowsEnabled = false`、`shadowIntensity = 0f`、`volumetricEnabled = false`、`volumeIntensityEnabled = false`、`volumeIntensity = 0f`，经过 `BuildSafeSortingLayers` 补齐有效层表并校验 `Length > 0`、`RebuildLight2DGeometry`（`MarkForUpdate` + `UpdateMesh(true)` + `UpdateBoundingSphere`）后才允许 `SetActive(true)`。
- **标准实现 (`ZedTitanMech` Stage 2B-25)**：见 [`TitanMechVfx.cs`](../mods/ZedTitanMech/src/TitanMechVfx.cs) 与 [`TitanMechAttachment.cs`](../mods/ZedTitanMech/src/TitanMechAttachment.cs)。

### 15.140 `LateUpdate` 独立键轮询绕过 `Priority.First` Harmony Prefix 且漏判 `isDriving` 致载具与穿戴头盔热键串触发（`ZedArsenal` × `ZedTitanMech` 协同实证 · 2026-11-28）
- **跨模组实机现象与根因**：
  - `ZedTitanMechPlugin.OnHumanLightOnAndOffPrefix` 虽已挂载 `Priority.First` 在 `HumanCharacterController.LightOnAndOff` 前拦截 `KeyCode.L` 并返回 `false` 专切机甲探照灯，但玩家佩戴 `ZedArsenal` 的 GPNVG-18 夜视头盔上机按 `L` 时，依然会连带开闭头盔夜视。
  - 根因在于 `ArsenalArmorSystem.TickLightFallbackLate()` 在 `ZedArsenalHotkeyManager.LateUpdate()` 内直接监听 `Input.GetKeyDown(KeyCode.L)`：只要 `_lastLightHandledFrame != Time.frameCount`（因为 `ZedTitanMech` 拦住了 `OnBeforeLightOnAndOff`，该字段未置位），`LateUpdate()` 兜底就会绕过所有 Harmony Prefix 强制切换 GPNVG-18；且 `ArsenalArmorSystem.OnBeforeLightOnAndOff` 与 `UnderbarrelSystem.OnBeforeLightOnAndOff` 均未判断 `human.isDriving`。
- **跨模组防坑协同标准**：
  1. **头戴/身佩级热键在独立 `Update/LateUpdate` 兜底轮询中必须显式判定 `!player.isDriving`**，或按统一修饰键约定严格分流：驾驶期间单按 `L` 永远让位给载具/机甲灯光；`Shift+L` 在驾驶态定向接管 GPNVG-18 开关并返回 `false` 阻断汽车误切大灯；
  2. **手持武器下挂灯光 (`UnderbarrelSystem`) 在 `isDriving` 状态同样强制 `return true` 让路**，避免坐上驾驶位后误切挂灯。
- **标准实现 (`ZedArsenal` + `ZedTitanMech`)**：见 [`ArsenalArmorSystem.cs`](../mods/ZedArsenal/src/ArsenalArmorSystem.cs)、[`ArsenalAttachmentsAndUnderbarrel.cs`](../mods/ZedArsenal/src/ArsenalAttachmentsAndUnderbarrel.cs) 与 [`TitanMechAttachment.cs`](../mods/ZedTitanMech/src/TitanMechAttachment.cs)。

### 15.141 原版图鉴空壳物品陷阱与房车驻车对外供电 (V2L) 电网接入避坑（`ZedRV v2.0.1` 实证 · 2026-11-28）
- **配方死锁实证 (`codex_data.json` 审计)**：
  - 官方 `ItemAttr` 图鉴中存在玩家在纯原版下完全无法获得、或被后期科技/首领强锁的高危材料 ID：`1082 工业电机`（`genRoom=false, genField=false, recipes=0, 0 怪物掉落/拆解来源`，纯属官方未实装空壳）、`1078 谐波减速器`（`genRoom=false, genField=false, unlockByDefault=false`，需机加工台解锁）及 `86 高功率供电模块`（`genRoom=false, genField=false, recipes=0`，仅击杀 `73 工厂守卫机甲` 屠宰掉落）。
  - **硬性选料纪律**：今后为任何模组设计纯原版主线/核心载具合成或拼装配方前，**必须先检索 `ZedZoneCodex/codex_data.json`** 核查所有候选原版 ID 的 `genRoom` / `genField` / `recipes` / `unlockByDefault`，确保核心流程材料 `100%` 可靠搜刮或默认解锁合成（例如 `ZedRV v2.0.1` 将【重工领航者】原版总装配方中的 `1082/1078/86` 替换为 `64 合金零件`、`29 精密零件`、`85 电瓶`，全项 `genRoom=true`；同时保持《废土重工》联动图纸不变）。
- **驻车对外供电 (V2L) 与原版电网对接避坑 (`ProductionManager` / `ProductionData`)**：
  1. **`ProductionManager.MarkElectricGridDirty()` 是 `static` 静态方法**（`Mono.Cecil` 实证 `IsStatic=True`），不可写成 `ProductionManager.instance?.MarkElectricGridDirty()`；开关 V2L、车辆移动自动断电、低电滞回暂停/恢复时必须通过静态调用触发实时重算，避免等原版刷新计时。
  2. **`RvManager` 热循环严禁嵌套复用 `_scratchRvs`**：`PowerAllParkedRvConsumers()` 遍历 `pm.electricConsumingPDList` 前已调用 `RvVehicleAttachment.PruneAndCollect(_scratchRvs)`，循环体内若嵌套调用同样会清空并覆写 `_scratchRvs` 的 `IsWorldPositionPoweredByAnyParkedRv()` 会立即破坏外层遍历，必须直接遍历本地已收集列表。
  3. **四重边界保护防刷电/穿帮**：遍历 `pm.electricConsumingPDList` 时强制跳过 `!pd.craftFinishFlag`（未完工蓝图禁止通电）与 `pd.powerSwitchOff`（已关机设备不计耗电），且先放行原版发电机电网已供足电（`powerInputSufficientFloat >= 0.99f && gridSupplyFactor >= 0.99f`）的电器不抢负载；外放电仅在 `ExternalPowerExportOn && BatteryWh > 2f && 静止无驾驶员` 时开启（轻型 `9m/350W`、重型 `12m/900W`），移动或上车瞬间于 `TickWaterAndSolar` 立即自动切断并保存。
- **标准实现 (`ZedRV v2.0.1`)**：见 [`RvCatalogAndAssets.cs`](../mods/ZedRV/src/RvCatalogAndAssets.cs)、[`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs)、[`RvManager.cs`](../mods/ZedRV/src/RvManager.cs) 与 [`RvHudAndUpgradeUI.cs`](../mods/ZedRV/src/RvHudAndUpgradeUI.cs)。

### 15.142 官方 2026-11-27 二代换弹与拉栓/拉机柄动作系统 (`GameConfigs.gunReloadAnimV2`)：`PostRackCapable` 漏检 `ammoPlusOne` 漏洞、`UpdatePostReloadRack` 内联上膛与 6 段拉栓音画时间轴实证 (`GameAssembly.dll` 反汇编 · `ZedArsenal` · 2026-11-28)
- **底层反汇编实证（Steam buildid `26956485` · `GameConfigs..cctor` / `BasicRangedWeapon` / `HumanCharacterController.UpdateHand_RangedWeapon`）**：
  1. **`gunReloadAnimV2` 默认开启，但 `PostRackCapable()` (`0x1815BA600`) 漏检 `weaponAttr.ammoPlusOne`**：
     - `GameConfigs..cctor` (`0x181444E60`) 在 `+0xDEC` 写入 `gunReloadAnimV2 = true`（指令 `18144BD62`）。`PostRackCapable` 仅检查 `weaponAttr != null`、`weaponAttr.feedingType == 0 (Magazine)`、`weaponAttr.gunActionType != 2 (BoltAction)`、`weaponAttr.movingPartRange > 0.001f`、`HasUsableMovingPart()` 及 `ReloadAnimV2Usable()`，**完全未判断 `weaponAttr.ammoPlusOne`**。
     - `UpdatePostReloadRack()` (`0x1815C1770`) 在空仓换弹分支（`!isPlusOne`，`t >= 0.68f`）内联了直接从 `weaponData.floatData[3]`（当前弹容）扣 1 发并调用 `ItemData.SetProperty` 置膛内 `+1`（同类逻辑亦见 `ChamberRoundAfterRack @ 0x1815A9390`）。结果导致**开膛待击武器**（如 `PKM / M240B / AA-12` 及原版 `M249 / 汤普森 / 乌兹 / MAC-11`）和自定义**电磁/激光/强酸弹匣武器**在换完弹匣 `0.15s` 后被人物强拉枪机并硬扣 1 发变成非法膛内 `+1`。
     - **标准避坑解法**：`PostRackCapable` 为干净独立函数（`ICF_share=1`，前 12 字节 `48-89-5C-24-08-57-48-83-EC-20-80-3D` 无跳板风险），在 `PostRackCapable` Postfix 中对 `!attr.ammoPlusOne` 及特殊重武强制 `ref bool __result = false`，即可闭环阻断 `TrySchedulePostReloadRack`、`PostRackStillValid`、`UpdatePostReloadRack` 与 `TryGetPostReloadRackSupportHand` 全链路，同时完整保留所有闭膛 `+1` 枪械的拉机柄与验枪动作。
  2. **6 段式拉栓与泵动动作时间轴 vs 原版 `UpdateFiring` 播音老逻辑**：
     - `EvaluateBoltCycle` (`0x1815A99A0`) 按归一化进度 `(Time.time - fireTimeFlag) / Mathf.Max(0.01f, fireInterval * fireIntervalFloat)` 在 `t=0.20` 起抬栓、后拉退壳回膛直至 `t=0.55..0.75..0.85..1.0`；`TryGetPumpForendSlideV2` (`0x1815BFDC0`) 驱动 `gunActionType == 2 && weaponType == ShotGun (0)` 泵动撸护木。
     - 原版 `UpdateFiring` (`0x1815C0930`) 仍旧把 `boltActionClip` 放在 `Time.frameCount == fireFrameFlag + 5` 播放，高帧率下依然被枪声掩盖；自定义拉栓音控制器应按真实射击间隔的 `0.20f`（栓动限幅 `[0.10, 0.24]`）或 `0.16f`（泵动限幅 `[0.08, 0.20]`）延后起播以贴合副手抬栓起手，并严禁改动与开火共用的 `weapon.audioSource.pitch`。
- **标准实现**：见 [`ArsenalCrossoverVfx.cs`](../mods/ZedArsenal/src/ArsenalCrossoverVfx.cs)（`BoltActionAudioController`）与 [`ZedArsenalPlugin.cs`](../mods/ZedArsenal/src/ZedArsenalPlugin.cs)。

### 15.143 杜绝 Steam 创意工坊退订残留：72+ 扩展物品纯内存直接注册（`ModHandler_*` 细粒度 API + 非泛型 `JsonUtility.FromJsonOverwrite` + `ModLoader.LoadAll` 清缓存抗重载 + 启动自动清理历史落盘）与 `ItemManager::GenerateGunSprite` 跨 PPU 缩放实证（`ZedArsenal v2.0.0 Stage 1A` · 2026-11-28）
- **问题根源与退订残留陷阱**：
  - 早期模组为图省事往游戏目录 `Mods\Ammo\ / GunPart\ / Magazine\ / RangedWeapons\<modGuid>\` 写入 `mod.json`、`sprite.png`、`audio/*.wav` 迎合 `ModLoader.LoadAll()` 扫描；但由于这些运行期派生文件夹不属于 Steam 创意工坊订阅内容清单，玩家在创意工坊退订模组后这些文件夹仍残留硬盘被原版继续加载，造成“退订清不干净”。
- **反汇编实证与纯内存替代方案 (`Assembly-CSharp.dll` / `UnityEngine.JSONSerializeModule.dll`)**：
  1. **官方 4 类 Handler 细粒度接口全部 `public` 且等价于 `Load()` 核心链路**：`ModHandler_Ammo`、`ModHandler_Magazine`、`ModHandler_GunPart` 与 `ModHandler_RangedWeapon` 的 `CreateEmpty()`、`BuildItemAttr(...)`、`RegisterToItemManager(...)`、`LoadAndRegisterSprites(d, absPngPath)` 均为公开方法；其中 `ModHandler_Ammo::BuildItemAttr` (`0x181665AA0`) 与 `ModHandler_Magazine::BuildItemAttr` (`0x181677DD0`) 内部已完整包含 `SanitizeAmmoWeight`、`ModSanitize` 校验及 `ApplyRepairRecipe` / `ApplyCraftRecipe`。
  2. **避开 `ModHandler_RangedWeapon.Load(assetsDir, json)` 误区**：`ModHandler_RangedWeapon::Load` (`0x18167D240`) 末尾会尾调用 `ModAudioRegistry::RegisterFromModData(d, modDir)` 查找 `modDir\audio\fireClip.wav`，若改为纯内存直读应调 `BuildItemAttr + RegisterToItemManager + LoadAndRegisterSprites(d, absSrcPng)` 跳过 `RegisterFromModData`，统一由自定义音频逻辑从模组自身 `assets\sfx\` 调用 `ModAudioRegistry.LoadClipFromFile` 与 `ModAudioRegistry.Register` 注册。
  3. **IL2CPP JSON 反序列化与防重门禁**：使用非泛型 `UnityEngine.JsonUtility.FromJsonOverwrite(json, modData)` 配合 `handler.CreateEmpty()`，严禁对原生 `BaseModData` 子类乱用未生成特化的泛型 `FromJson<T>`；同时纯粹内存化后绝不能再保留 `if (ModLoader.loadedMods != null && ModLoader.loadedMods.Count > 0)` 守卫（单装本模组时 `loadedMods.Count` 可为 `0`）。
  4. **抗 `ModLoader.LoadAll()` 清缓存重入机制**：反汇编 `ModLoader::LoadAll` (`0x1816825A0`) 实证其会清空 `ModLocaleManager` 与 `ModAudioRegistry`（不清空 `ItemManager.itemAttrDic` 和 `ModSpriteRegistry`）。因此在每次 `EnsureRegisteredInItemManager` 重入检查时，即便 `itemAttrDic` 已存在物品，仍须检测 `ModLocaleManager.GetForLang(guid, cnCode/enCode) == null` 自动回灌中英文缓存，并通过 `_weaponSlotAudioCache` 与 `_weaponFireVariantPools` 内存池幂等恢复 `ModAudioRegistry`。
  5. **历史残留安全清零准则**：启动与 `ModLoader.LoadAll` Prefix 自动清理老玩家硬盘遗留的派生包，**清理逻辑必须逐层校验文件夹名精确 `StartsWith("xiyue.arsenal.", OrdinalIgnoreCase)`** 及专属隐藏缓存 `ZedArsenalInternalCache`，严禁误删用户手装的其他第三方 Mod 或父类目录。
- **同步实证：原版合枪跨 PPU 自动重采样机制 (`ItemManager::GenerateGunSprite @ 0x18155A840`)**：
  - `ItemManager::GenerateGunSprite` 内联枚举各个已装配件 Sprite 后会调用 `ItemManager::RescaleSpritePixels(partSprite, baseGunPpu, out w, out h, ...)` 自动按目标枪身 PPU 等比缩放合图；同时 `ModHandler_RangedWeapon::LoadAndRegisterSprites` (`0x18167CC40`) 在 `ppu > 64` 时会打 `LogWarning` 但照常调用 `ModSpriteRegistry.RegisterPPU(id, ppu)`。这为后续高清配件密度提升（`ppu=128` 2× 密像素）兼容原生挂枪大小奠定了底层实证基础。
- **标准实现**：见 [`ArsenalCustomWeapons.cs`](../mods/ZedArsenal/src/ArsenalCustomWeapons.cs) 与 [`ZedArsenalPlugin.cs`](../mods/ZedArsenal/src/ZedArsenalPlugin.cs)。

### 15.144 原版配件贴图在 `resources.assets` 严格锁定 `PPU=64` 与枪托升格 `h=14` 无缝平移公式（`ZedArsenal v2.0.0 Stage 1B` · 2026-11-28）
- **原版贴图基线实证**：扫描 `resources.assets` 全部原版 `800~881` 枪械配件，确认合枪用的武器配件 Sprite 100% 为 **`ppu = 64`**（尺寸涵盖 `12×12` / `16×16` / `18×12` / `24×12` / `32×12` / `36×12` / `40×12` / `48×12` / `32×16`；仅 `sharedassets0.assets` 含少数独立 `32×32 @ ppu=128` 展示图）。统计 `20` 张常用原版配件的像素指标：有效洁净色阶通常为 `6~37` 色，哑光枪钢均值亮度集中在 `30~60` 沉暗区间。
- **避免像素化质感劣化法则**：
  1. **枪配件应保持与枪身同频的 `PPU=64`**，严禁盲目抬高配件自身 `PPU`（否则 `GenerateGunSprite -> RescaleSpritePixels` 对非 `64 PPU` 合枪时使用 Nearest 抽点产生锯齿）；真正消除《零希沃特》廉价感的关键是先用高清写实概念母版锁定三维结构，再通过 **BOX 面积降采样 + 原版暗枪钢色彩校准 + 焦点像素（红点/光纤/镜片/激光窗）保护量化到 `15~26` 洁净色阶 + 彻底剔除漫画外扩死黑框**。
  2. **枪托扩高到 `h=14` 的精确接缝保持公式**：原 `h=12, worldOffY=0.08` 时底缘定位为 `(gunstockOffset_y + 0.08)*64`、顶行 `y_img=0` 对应世界偏移上沿 `+11px`；升格 `h=14` 保持缓冲管顶轴齐平时，需将 **`worldOffY` 精准减去 `2/64`（即设为 `0.0488f`）**，而宽度由 `22px` 增至 `24px` 时右接缝不变则 `worldOffX` 同样减 `2/64`（`-0.0888f -> -0.1200f`），且新图最右列 `x = w-1` 必须确保缓冲管对接像素稳占 `y=2..5` 区间与旧件/切托枪匣无缝咬合。
  3. **极小尺寸开孔件处理**：如 `26×12`、`28×12` 的多室制退器/补偿器开孔仅高 `2~3px`，切勿将内孔直接打穿全透明导致上下金属壁剩下 `1px` 虚线断裂，应转为极暗枪膛内阴影色（约 `lum 34~42`）；反之 `SureFire 3-Prong` 等开放式多叉口则应在右半端锁定 `1px` 清晰透明横缝（例如 `y=2 / 4 / 6` 为叉齿、`y=3 / 5` 透明）。
- **标准实现**：见 `ArsenalV2PartsStudio/build_arsenal_v2_parts_from_hd.py` 与 `parts_v2_catalog.json`。

### 15.145 工业电网/芯片倍率公式与多档发电机余燃时长必须收敛唯一真源，严禁跨文件硬编码（`ZedIndustry v1.0.22` · 2026-11-28）
- **历史缺陷定位**：
  - 早期工业模组将芯片加速倍率（`1f + 0.375f * s` 与自动化里遗留的 `1f + 0.35f * s`）、加速增耗/节能公式分散硬编码在 `IndustryPowerAndGrid`（3 处）、`IndustryMachineRuntime`（1 处）、`IndustryAutomationEngine`（6 处）与 `IndustryMachineUI`（3 处）共 13 个分散位置，且 `DrawHoverTooltip` 与 `GetGeneratorMaxFuelSec` 仅按二元三目运算符判断 `M_NUCLEAR_REACTOR ? ... : 240f`。
  - 这导致一旦引入新发电档位（`M_TURBINE_GEN = 889673`）或重构《通用机械》式非线性芯片查表，旧硬编码分支会默默错算显示与余燃进度条分母，甚至令 `30,000W+` 大负载数字撑破 540px 侧栏与总控制台标签。
- **标准规范解法**：
  1. 在 [`IndustryPowerAndGrid.cs`](../mods/ZedIndustry/src/IndustryPowerAndGrid.cs) 统一定义静态查表与 `CalcSpeedMultiplier` / `CalcSpeedPowerMultiplier` / `CalcEnergySavingMultiplier` / `CalcEffectivePowerMultiplier` / `CalcCapBufferMaxWh` / `FormatWatts`（`>= 10kW` 自动切 kW）；
  2. 在 [`IndustryMachineRuntime.cs`](../mods/ZedIndustry/src/IndustryMachineRuntime.cs) 提供统一的 `GetGeneratorFuelDurationSec` / `GetGeneratorFuelDurationByKey`，让燃烧进料、进度条分母与悬浮窗同源取值，彻底杜绝新增发电设施落回 `240s` 错值。

### 15.146 Unity 2023 IL2CPP 音频防裁剪与软暂停/切后台持续放歌机制（`GameAssembly.dll` 反汇编实证 · 2026-11-28）
- **实证来源**：排查 `ZedRV` 车载音乐在打开背包等软暂停界面及 Alt+Tab 切出游戏画面时静音问题，经 `Mono.Cecil`、Cecil Stripped Gate 与 `LibCpp2IL + Iced` 反汇编 `InGameController.PauseGame` (`0x18126A2D0` / `0x18126A420`) 及 `GameController.UpdateFocusAutoPause` (`0x18124E4B0`)。
- **三大核心结论**：
  1. **`AudioSource.set_ignoreListenerPause` 与 `AudioSource.set_ignoreListenerVolume` 已被 Unity 裁剪**：虽然 `BepInEx/interop` 存根存在声明，但 `GameAssembly.dll` 实际已剥离，必须走 Cecil Stripped Gate 检查并严禁调用（调用即在运行期缺失/触发门禁拦截）。
  2. **软暂停与失焦不改全局音量**：玩家打开背包、容器、工作台、大地图及切出窗口（`UpdateFocusAutoPause`）时，游戏本体仅调用 `GameController.SetTimeScale(0f)`，**从未修改 `AudioListener.volume`**；唯有呼出 ESC 系统总暂停菜单时 `InGameController.PauseGame` 才会执行 `AudioListener.set_volume(0f)`。故车载音乐等独立 `AudioSource` 切勿因 `Time.timeScale <= 0.001f || IsVanillaBlockingUIOpen()` 而置 `mute = true`，只需用 `player != null`（在局内即发声），同时严格将飘音符与“外放引怪噪音 (`TickMusicZombieNoise`)”留在 `!isGamePausedOrBlocking` 护栏内。
  3. **`Application.runInBackground` 完好留存 (`0x1837E83E0` / `0x1837E8990`)**：仅当局内存在正在发声的歌曲时动态切换 `Application.runInBackground = true` 保证切后台音轨与自动切歌不停顿，暂停/停止播放或回主菜单立即还原原值。
- **标准实现 (`ZedRV`)**：见 [`RvMusicSystem.cs`](../mods/ZedRV/src/RvMusicSystem.cs)。

### 15.147 `CharacterInput.UpdateDrivingInput` 直调 `OpenHeadLight`/`CloseHeadLight` 与自定义载具同帧双重反转抵消 + `.tmesh` 分型灯位共用规范（`GameAssembly.dll` 反汇编实证 · `ZedTitanMech` · 2026-11-28）
- **反汇编与实机日志实证**：
  1. **驾驶态车灯热键并不走 `HumanCharacterController.LightOnAndOff`**：反汇编证实驾驶状态下按 `"Lights"` 键由 `CharacterInput.UpdateDrivingInput`（`VA=0x1810EEE80`, `0x1810EF2AD/2BF`）直接依据 `vehicleData.isHeadLightOn` 调用 `BasicVehicle.OpenHeadLight()` 或 `CloseHeadLight()`（且不检查 `Shift`）。若自定义载具仅对这两个方法挂 `Postfix` 去同步字段且未置位同帧防重标志 `_lastHeadlightHotkeyFrame`，而在自身 `Update` 又轮询 `Input.GetKeyDown(KeyCode.L)`，同帧就会先被原版 `Postfix` 翻一次、再被自定义 `Update` 翻回原样并连发提示，导致灯光永久锁死切换不动！
  2. **多型号 `.tmesh` 模型灯片与 2D 点光必须复用统一的分型坐标真值**：手工升级多款高精 `.tmesh` 外观后（如 `torso_standard` / `torso_recon` / `torso_fortress`），原有硬编码前表面 Z 与 2D 挂灯基准点不仅严重浮空于空气中，还会导致 3D 发光片与 2D 射出光锥分家。
- **避坑标准**：
  1. **`BasicVehicle.OpenHeadLight` / `CloseHeadLight` 必须挂 `[HarmonyPrefix]` 截断返回 `false`**：本地驾驶且 `!shiftHeld` 时统一经 `ToggleHeadlightsFromHotkey()` 原子切换并写同帧标记，`Shift+L` 时直接忽略并返回 `false`，从根源拦截原版 `RefreshHeadLightDisplay()` 与同帧双重抵消；
  2. **分型 `.tmesh` 灯位与 2D 光源复用单一查询函数**：根据 `.tmesh` 实测顶点端面中心、法线朝向与灯罩半径在单一 `[HideFromIl2Cpp]` 方法内按部件 ID 返回局部坐标/旋转/缩放，同步喂给 3D 发光节点与 2D `Light2D` 投影点。
- **标准实现 (`ZedTitanMech` Stage 2B-27)**：见 [`ZedTitanMechPlugin.cs`](../mods/ZedTitanMech/src/ZedTitanMechPlugin.cs) 与 [`TitanMechAttachment.cs`](../mods/ZedTitanMech/src/TitanMechAttachment.cs)。

### 15.148 `ChunkData.InitVehicles` / `InitVehiclesIncremental` 跳过 `isPlayersVehicle == true` 致滞留区块载具隐身 + 同配装多机甲指针去重与读档自愈规范（`GameAssembly.dll` 反汇编实证 · `ZedTitanMech` · 2026-11-28）
- **反汇编与存档解码实证**：
  1. **区块加载两处都会直接跳过 `isPlayersVehicle == true` 的车辆**：经 `LibCpp2IL + Iced` 反汇编验证，`ChunkData.InitVehicles` (`VA=0x180537760`, `0x1805378E7`: `cmp byte ptr [rbx+26h],0`) 与分帧协程 `ChunkData.<InitVehiclesIncremental>d__157.MoveNext` (`VA=0x18055DD10`, `0x18055DED4`: `cmp [rbx+26h],bpl`) 均严格跳过 `VehicleData.isPlayersVehicle != false` 的记录。当玩家已拥有 `BasicVehicle.maxPlayersVehicleCount == 5` 辆车，或因生成代码提前写入 `vd.isPlayersVehicle = true` 导致 `SetPlayersVehicle(true)` / `SetVehicleChunk()` 早退时，`VehicleData` 会滞留在 `.chunk` 的 `vehicleDataList` 里且不进 `.game` 的 `playersVehicles`，读档时因这处校验被永久跳过“隐身”。
  2. **跨模组借用持久化框架时的 `inventoryId` 同配装陷阱**：部分载具模组（如每车带唯一 UID）可用 `inventoryId` 区分不同实体；但若 `inventoryId` 仅序列化部件配方/弹药/燃料（如 `ZedTitanMech` 的 `ZED_TITAN_MECH:v3|...`），玩家造出的两台同配装满状态机甲拥有完全相同的 `inventoryId`。若在存活期列表比对或清理中使用字符串判等，会把同配置的不同机甲误认作同一台甚至相互顶替或误删！
  3. **IL2CPP 实例属性误访问坑**：`BasicVehicle` 上的 `vehicleZLevel` 是只读/静态配置字段（不可在实例上写 `bv.vehicleZLevel`），实时读取实例所属楼层应使用实例属性 `bv.ZLevel`。
- **避坑标准**：
  1. 活体内存查重、插入和多区块清理一律以 IL2CPP 托管对象 **`vd.Pointer`** 判等，并在任何新增/删除 `chunkData.vehicleDataList` 操作后立即置 `chunkData.pendingSaveFlag = true`；
  2. 在 `InGameController.SaveCurrentGameData` 与 `InGameController.SaveWorldThenGameCoroutine` 挂载 `[HarmonyPrefix]`，存盘前统一收敛每台存活机甲：在 `playersVehicles` 内则清出区块列表；不在其内（或 5 车槽位已满）则强制置 `vd.isPlayersVehicle = false` 并写回最新坐标所属 `ChunkData.vehicleDataList` + `pendingSaveFlag = true`；
  3. 仅在读档自愈阶段做 `.game` 与 `.chunk` **跨文件反序列化比对**时，采用 **`IsMechVehicleData + inventoryId + zLevel + 2.5m 坐标容差`** 与现有活体/玩家列表核对防重，确认非重复后把遗留 `isPlayersVehicle == true` 修正为 `false` 交由原版 `InitVehicles` / `InitVehiclesIncremental` 正常恢复。
- **标准实现 (`ZedTitanMech` Stage 2B-28)**：见 [`TitanMechManager.cs`](../mods/ZedTitanMech/src/TitanMechManager.cs) 与 [`ZedTitanMechPlugin.cs`](../mods/ZedTitanMech/src/ZedTitanMechPlugin.cs)。

### 15.149 3D→2D 投影后的 `Light2D` 切忌再叠 `fwdPush` 致光锥悬空 ＋ 点光内收灯筒根部与 `.tmesh` 灯珠前缘 Z 校正规范（`resources.assets` & 网格实证 · `ZedTitanMech` · 2026-11-28）
- **实机与逆向实证**：
  1. **投影后再前推会直接把光锥推离模型**：`ProjectMechWorld3DToMap2D(_torsoNode.TransformPoint(lampLocal))` 本身就会把 3D 胸灯灯玻璃精确投影到 2D 屏幕对应的像素上；若再在世界 2D 上追加 `+ _torsoDirWorld2D.normalized * 0.75f`，会把光锥尖端生生推到机甲前方 `0.75m` 的空地上，与胸口之间形成黑空隙。
  2. **`fromVehicleHeadlight` 继承原版 `180°` 外角与针尖暗角陷阱**：解析 `resources.assets` 中 `VehicleHeadLight`（`pid=51481`）证实原版车灯点光角度为 **`InnerAngle=70° / OuterAngle=180°`**（`InnerRadius=14 / OuterRadius=28`）。旧代码仅在 `!fromVehicleHeadlight` 时重写角度，导致克隆车大灯时漏掉 `InnerAngle/OuterAngle` 收敛；同时 `Point` 光源在顶点处宽度为 `0`，必须把 2D 光源顶点适当内收进 3D 灯筒根部（`x * 0.72f, y, z - 0.18f`）并统一覆盖 `InnerAngle=64° / OuterAngle=128° / InnerRadius=10f / OuterRadius=26f / Falloff=0.60f`，才能既让光束离开胸口玻璃外沿时已具备灯口宽度、又不向机甲侧后方漏光。
  3. **`.tmesh` 灯玻璃 Z 上界必须用开关灯贴图差值定位**：直接目测或估计灯玻璃中心 `Z` 容易偏小 `3~8mm` 使 3D 发光片被玻璃三角面 Z-buffer 遮挡；将 `tex_olive_on.png` 与 `tex_olive_off.png` 做逐像素亮度差过滤即可精确定位三款躯干（`torso_standard` / `torso_recon` / `torso_fortress`）灯玻璃前缘 `Z` 上界并稳妥外浮 `+0.012m`。
- **标准实现 (`ZedTitanMech` Stage 2B-29)**：见 [`TitanMechAttachment.cs`](../mods/ZedTitanMech/src/TitanMechAttachment.cs)（`GetActiveTorsoChestLampLocalSpec`、`CreateSingleChestSpotlight`、`SyncHeadlightTransforms`、`SyncSingleChestSpotlight`、`ProjectMechWorld3DToMap2D`）。

### 15.150 `ItemAttr.itemSize` 模板共享不可单实例改格暨可见折叠枪托与 `h=14` 挂点校准规范（`Mono.Cecil` 实证 · `ZedArsenal` · 2026-11-28）
- **底层实证**：`ItemAttr.itemSize` 存储于 `ItemManager.itemAttrDic[itemId]` 的共享模板对象上，而非按每个持有 `ItemData` 实例独立保存。若在运行时修改某把折叠枪托武器的 `itemSize`，会导致同一模板 ID 的所有未折叠枪械在背包空间网格计算中发生占地冲突甚至读档/整理丢物。
- **避坑标准**：
  1. 折叠枪托状态（如 `SIG MCX` 与 `PT-1` 折叠托）必须存入实例自定义属性（如 `ZA_STOCK_FOLDED = "1"`），并在 `ItemData.GetItemTextureCacheNameString` 追加后缀（如 `_sf1`），驱动 `ItemManager.GenerateGunSprite` 为折叠与展开生成各自独立的组合精灵缓存；
  2. 以 **可见收折贴靠机匣贴图 + `moveSpeedFloat *= 1.08f` + `LateUpdate` 压缩 `player.wallMuzzleLowerBlend *= 0.45f` 减轻近墙压枪卡枪** 兑现实战价值；
  3. 枪托画布高度统一由 `12px` 升格为 `14px` 时，`worldOffset.y` 需按 `PPU=64` 像素对齐基准（如 `+0.0488f`）同步平移并联合真枪预览核查 1px 接缝（如 `AWM` `barrelOffset.y = 0.1231f`、`M-99` `gunstockOffset.y = 0.1310f`）。

### 15.151 `BasicRangedWeapon.InitWepaonAttrs` 官方拼写、`GameController` 无 `IsBlockedByUI` 与主枪开火防误扣独立下挂武器耐久（`Cecil / LibCpp2IL + Iced` 实证 · `ZedArsenal` · 2026-11-28）
- **底层实证**：
  1. **原生方法名精确拼写**：`BasicRangedWeapon.InitWepaonAttrs()` 在游戏本体元数据中为 **`InitWepaonAttrs`**（`Wepaon`），而非 `InitWeaponAttrs`；同样 `BuffData.buffEndtTime` 多了一个 `t`，编写代码或 Harmony 补丁前须先经 Cecil 核查。
  2. **原生不存在 `GameController.IsBlockedByUI()`**：`GameController` 并无该静态或实例方法；模组独立热键防穿透门禁应组合检查 `player.isDriving`、`Time.timeScale <= 0.01f`、各自定义面板开关、原生 `PlayerPanel.instance` / `ButtonsPanel._instance` / `LootInventoryPanel._instance` / `CraftPanel._instance` 的 `activeInHierarchy`、`InputField` 焦点以及（仅针对鼠标按键时）`EventSystem.current.IsPointerOverGameObject()`。
  3. **`UnderbarrelSystem.OnAfterFire` 会误扣独立下挂武器耐久 + `AddBuff_Overlay` 时间基准为游戏天数**：主步枪每次击发均会触发 `UnderbarrelSystem.OnAfterFire` 对 4 槽下挂扣减 `costShots`；对于 `M203 / Masterkey / M9 刺刀` 这类通过侧键单独触发的下挂武装，须在 `Fire` 前记录余耐快照并在 `OnAfterFire` 原位还原，仅在实际发射榴弹/霰弹或刺刀突刺时主动扣减其自身耐久。此外经反汇编 `BasicCharacterController.AddBuff_Overlay` 实证：`m_addedInGameTime` 使用 `gameData.inGameTime`（**`1.0f = 1 游戏天`**，约 1 游戏小时传 `0.0417f`）。
- **标准实现 (`ZedArsenal` Stage 1C)**：见 [`ArsenalTacticalV2Controller.cs`](../mods/ZedArsenal/src/ArsenalTacticalV2Controller.cs) 与 [`ArsenalAttachmentsAndUnderbarrel.cs`](../mods/ZedArsenal/src/ArsenalAttachmentsAndUnderbarrel.cs)。

### 15.152 [MapPanel / 区块坐标 / 自定义带内胆物品] `MapPanel` 半区块居中坐标系、危险共享/短方法禁 Hook 清单、`ButtonsPanel` 前插时机与任意物品 `inventoryData` 原生持久化实证（ZedIndustry v1.0.23 新增）

- **底层反汇编实证（`LibCpp2IL + Iced + Mono.Cecil` 对 `ZED ZONE` 当前游戏二进制核验）**：
  1. **`MapController.GetChunkCoordinateByPosition(Vector2)` (`VA=0x180449F90`) 是四舍五入半区块居中而非向下取整**：先计算 `worldPos / chunkWidth` 再执行 `Mathf.RoundToInt`；因此第 `(cx, cy)` 号区块的世界中心点为 `(cx * cw, cy * ch)`，而其覆盖的真实世界矩形边界为 `[(cx - 0.5f) * cw, (cx + 0.5f) * cw] × [(cy - 0.5f) * ch, (cy + 0.5f) * ch]`。若误按 `[cx * cw, (cx + 1) * cw]` 绘制地图区块网格，会导致玩家脚下所在区块与网格框错位半个区块！
  2. **`MapPanel` 世界 ↔ 屏幕像素精确投影流**：`MapPanel.WorldToRootAnchored` 内部固定加上 `MapPanel.worldPositionOffset + mp.MapContentPivotOffset()`，再经 `mp.mapParent.TransformPoint(...)` 与 `RectTransformUtility.WorldToScreenPoint(mp.MapEventCamera, ...)` 得到屏幕点；逆向取鼠标世界坐标需先调用 `RectTransformUtility.ScreenPointToLocalPointInRectangle`，再经 `mp.MapLocalToWorld` 还原。
  3. **`ButtonsPanel.ShowButtons(RectTransform, List<Button>)` 必须用 `Prefix` 插入**：方法体入口会销毁上一轮留在 `this.buttonList` 里的所有旧按钮，随后将本轮 `m_buttonList` 全部按钮 `SetParent(buttonGrid)`、设置尺寸并执行 `MeasureCellHeight` + `UpdatePlacement` 自动计算弹窗大小。若写在 `Postfix` 追加按钮，会错过 `UpdatePlacement` 与格子高度重算，导致弹窗边界截断；注入点必须在 `Priority.First` 的 `Prefix` 内向 `m_buttonList` 插入克隆按钮。
  4. **高危共享/极短方法禁 Hook 红线（新增实证黑名单）**：
     - **`InventoryPanel.OnItemDroppedOnPanel`** 实测被 ICF 共享（`sh=594, ret6=True`），**绝对禁止 Hook**；
     - **`MapPanel.OnDisable`** 实测前 6 字节含 `ret`（`ret6=True`），**绝对禁止 Hook**，退而用 `PDAPanel.ClosePanel` + `IndustryManager.Update()` 同步检测 `!mp.gameObject.activeInHierarchy` 清理状态。
     - 安全替换方案为组合 Hook：`InventoryData.PassesFeatureLimit` / `TryAddItem*` / `InventoryPanel.AddItem` / `InventoryFillPicker`（`Init` / `RefreshPanel` / `OnClickItemButton`）以及 `MultipleInventoryPanel.OpenInventories`，前置二进制门禁已验证全部 `100` 个靶点均为 `sh=1, ret6=False, j6=False`。
  5. **`InventoryData.PassesFeatureLimit` 空列表直放行与 `ZedZoneSerializer.WriteItemData` 原生内胆持久化**：
     - 原版 `PassesFeatureLimit` 仅在 `featuresLimit != null && featuresLimit.Count > 0` 时逐条校验特性标签，空列表直接返回 `true`，因此自定义容器限流必须同步注入 `PassesFeatureLimit` 与各个加物入口并显式比对 `ItemData.itemSO.id`（配合 `StackMax = 1` 与 `CanMergeStack` / `IsInstanceEquivalent` 阻断，防止不同区块坐标的岩芯管或不同存储状态的雷达误合并）；
     - 反汇编 `ZedZoneSerializer.WriteItemData` (`VA=0x183b853d0`) 证实无论物品是否背包类道具，都会调用 `ZedZoneSerializer.WriteInventoryData` 序列化 `ItemData.inventoryData`（即 `10×6` 岩芯样本舱可零自定义存档字段原生跨读档持久化）。
- **标准实现 (`ZedIndustry v1.0.23`)**：见 [`IndustryOreMapSystem.cs`](../mods/ZedIndustry/src/IndustryOreMapSystem.cs)、[`IndustryWorldGen.cs`](../mods/ZedIndustry/src/IndustryWorldGen.cs) 与 [`ZedIndustryPlugin.cs`](../mods/ZedIndustry/src/ZedIndustryPlugin.cs)。

### 15.153 [体素存档 / 热路径防卡死] 2026-11-28 `VoxelGrid.ExportTo` 3 参数签名变更导致 `MissingMethodException` 暨 `LoadChunkData` 重试风暴防线（`Cecil / LibCpp2IL + Iced` 实证 · `ZedNemesis v0.5.8` · 2026-11-28）

- **底层实证（`Mono.Cecil` + `LibCpp2IL` + `BepInEx\LogOutput.log` 联合定位）**：
  1. **11/28 新版体素 API 破坏性变更**：游戏本体在体素存档中新增归属权列表 `ChunkData.voxelRunOwners` (`List<ulong>`) 与 `VoxelGrid.m_runOwners` (`List<ulong>`)，同步新增 5 参数 `VoxelGrid.BindStorage(runs, materials, damageKeys, damageValues, owners)` 与 O(1) 原生 `VoxelGrid.Clear()`，并**删除了旧版 2 参数 `VoxelGrid.ExportTo(List<uint>, List<byte>)`**，改为 **3 参数 `VoxelGrid.ExportTo(List<uint>, List<byte>, List<ulong>)`**。
  2. **冷分支旧引用也会在 JIT 入口即炸**：即便运行正常时 `!sharedStorage` 导出分支不会被执行，只要方法体内留有对已删除 2 参数 `ExportTo` 的 IL 引用，.NET JIT 在首次进入 `StampVoxelBuildingsForChunk` 入口瞬间便会直接抛出 `MissingMethodException`。
  3. **高频热路径异常吞错触发卡死风暴**：`TryBuildCitadelChunk` 挂载于 `ChunkDataManager.LoadChunkData` Postfix，其原先 `catch` 吞掉异常后未能写入 `PROP_CITADEL_BUILT` 标记；每当 `TimeController.Update` 或游戏逻辑重调 `LoadChunkData` 时均会重复执行全套 96×96 清地/铺地再抛出同一异常，致使 `LogOutput.log` 深度抓凶实测 `Vanilla:TimeController.Update` 单次飙升至 **`3334.18ms`**、实机反复卡死十几秒。
- **工程避坑规范**：
  1. 游戏每次更新后必须立刻用 `Mono.Cecil` 对模组 DLL 跑一遍全跨程序集 `MemberReference.Resolve()`（忽略 CLR 多维数组合成伪方法）与 Binary Harmony Gate，确认零缺失引用；
  2. 所有体素绑格与导出逻辑须连同初始化 `ChunkData.voxelRunOwners`、核对 `grid.m_runOwners.Pointer` 并调用 5 参 `BindStorage` 与 3 参 `ExportTo`；整块清空旧体素优先用 O(1) `grid.Clear()` 替代 `192×192` 循环 `SetColumnRange`；
  3. 在 `LoadChunkData` 等高频钩子中执行重型筑块时必须设置双重防护：成功定型后写入会话级 **`_verifiedBuiltChunks` (`HashSet<Vector2Int>`) O(1) 短路缓存**（仅在 `ResetSession()` 清空），任何异常立即触发 **`_failedBuildCooldownUntil` (`60f`) 失败熔断冷却** 并限频告警，严禁失败后无限原位重试。
- **标准实现 (`ZedNemesis v0.5.8`)**：见 [`NemesisVoxelFortressBuilder.cs`](../mods/ZedNemesis/src/NemesisVoxelFortressBuilder.cs)（`StampVoxelBuildingsForChunk` / `EnsureChunkVoxelLists`）与 [`NemesisIronCitadel.cs`](../mods/ZedNemesis/src/NemesisIronCitadel.cs)（`TryBuildCitadelChunk` / `OnChunkInitialized` / `ResetSession`）。

### 15.154 模组全屏 UGUI 工坊开启时的 `GraphicRaycaster.Raycast` 白名单隔离暨模块化多贴图载具稀疏 Copy-on-Write Undo 与无 Mask 智能重着色规范（`ZedTitanMech Stage 2B-30` · 2026-11-28）
- **核心架构与避坑实证**：
  1. **`GraphicRaycaster.Raycast` Prefix 绝不能一刀切屏蔽自家 UGUI 工坊 Canvas**：许多同时存在自绘 IMGUI 面板（如 `TitanFactoryUI`）的模组会在 `GraphicRaycaster.Raycast` Prefix 中根据冷却屏蔽计时 `_blockWorldInputUntil` 或通用 UI 标志直接 `return false` 拦截全部 UGUI；若同模组新增基于 UGUI `Canvas / Button / RawImage` 构建的独立全屏 3D 工坊（如 `Titan3DPaintStudio`，`sortingOrder = 560`），未做名称白名单放行或打开瞬间未清理 IMGUI 残留冷却计时，会导致工坊内所有 UGUI 按钮无法点击。
     - **标准解法**：在 `OnGraphicRaycasterRaycastPrefix(GraphicRaycaster __instance, PointerEventData __0)` 内，当 UGUI 工坊开启时按 `__instance.gameObject.name == "ZedTitan_3DPaintStudioCanvas"` 精确放行自家工坊并继续阻断一切底部游戏原版 UGUI；同时在 `Open()` 时清除 `TitanFactoryUI.ClearWorldInputShield()`、在 `Close()` 时重设 `ArmWorldInputShield(0.30f)` 防退出穿透点击地面。
  2. **多模块独立贴图载具的无缝画布、按需稀疏撤销与跨换装持久化**：与全车共用单一图集的房车不同，模块化机甲 `5` 大槽位各持有独立 `1024×1024` 贴图；若按整机深拷贝 `5` 张贴图，24 步 Undo 将额外占用 ~480MB 托管堆内存，且换下单一武器部件时也不应破坏其余部位。
     - **标准解法**：采用 `PartPaintCanvas`（每装上的 HD `PartId` 一份工作图层）＋ 世界空间 `StudioNodeItem` 联合射线/画刷投影，实现单笔跨模块零接缝绘画及单部位锁定/一键纯色填涂；`UndoStep` 采用 Copy-on-Write 仅克隆本笔触实际被触及的 `PartId` 图层，换底色主题或质感模式 `0` 图层拷贝开销；磁盘以 `custom_paints/<paintUid>/<partId>.png` 分件保存（空层即删）。
  3. **无独立 `_mask.png` 贴图时基于开关灯差值 + HSV/亮度特征的智能保护与双态同步**：对缺乏独立遮罩的 HD 贴图，直接通过 `oliveOn - oliveOff` 像素差识别胸灯玻璃、结合高饱和青/红通道识别光学镜与能源条，区分笔刷细节保护与主题重着色保护（额外保留工程黄黑警示条与极暗结构缝），同步输出开灯/关灯双套动态贴图以保障局内 `[L]` 切换胸灯时自定义涂装与胸灯自发光同步保留。
- **标准实现 (`ZedTitanMech` Stage 2B-30)**：见 [`TitanPaintThemes.cs`](../mods/ZedTitanMech/src/TitanPaintThemes.cs)、[`TitanPaintPersistence.cs`](../mods/ZedTitanMech/src/TitanPaintPersistence.cs)、[`Titan3DPaintStudio.cs`](../mods/ZedTitanMech/src/Titan3DPaintStudio.cs) 及 [`TitanMechAttachment.cs`](../mods/ZedTitanMech/src/TitanMechAttachment.cs)。

### 15.156 [IL2CPP 性能 / 3D 实时涂装] 禁止百万次 `Il2CppStructArray[i]` 跨边界逐元素写入，须采用 `Span.CopyTo` + 脏矩形合成与 `8×8×8` 空间分簇（`ZedTitanMech Stage 2B-31` · 2026-11-28）
- **实机卡顿根因**：
  1. 在 `BepInEx + Il2CppInterop` 中，`Il2CppStructArray<Color32>` 的索引器 `ilBuf[p] = managedBuf[p]` 每次读写都会跨越托管/IL2CPP 互操作边界；对 `1024×1024`（`1,048,576` 像素）逐元素赋值再叠加全图重新合成，单笔即可造成 `150~400ms` 主线程卡顿。
  2. 对 `15,000+` 三角形的高精 `.tmesh` 模型在每次鼠标拖动与悬停时全量遍历、现场乘矩阵、现场计算细节保护 HSV、并 `Array.Clear` 清理多部位大缓冲（`20MB`），叠加后令喷涂严重卡顿，而纯旋转视角不触发画布写入故表现流畅。
- **标准高性能解法**：
  1. **原生连续内存块拷贝 (`Span.CopyTo`)**：`Il2CppStructArray<T>` 直接提供 `.AsSpan()`，使用 `srcManaged.AsSpan(off, len).CopyTo(ilBuf.AsSpan().Slice(off, len))` 或全图 `src.AsSpan().CopyTo(il.AsSpan())` 实现亚毫秒级块搬运；
  2. **脏矩形 (`DirtyRect`) 局部合成**：笔刷与贴纸记录每次受改动像素外包盒 `[dMinX..dMaxX, dMinY..dMaxY]`，仅对脏矩形区域运行 `CompositePartPixelsRegion` 和逐行 `Span.CopyTo`；
  3. **静态世界三角预烘焙 + 32 面空间簇 (`TriCluster`) + `ushort` Stamp-ID 去重 + `byte[]` 细节掩码表**：加载工坊时一次算好世界空间三角形/法线/UV 常量、`ProtectedMask` 并按 `8×8×8` 桶排序分簇；落笔时仅自增 `ushort` ID 彻底避免 `Array.Clear`。
- **标准实现 (`ZedTitanMech` Stage 2B-31)**：见 [`TitanPaintThemes.cs`](../mods/ZedTitanMech/src/TitanPaintThemes.cs)（`CompositePartPixelsRegion`）与 [`Titan3DPaintStudio.cs`](../mods/ZedTitanMech/src/Titan3DPaintStudio.cs)（`BakeNodeTrianglesAndClusters` / `BeginNextStrokeId` / `SyncPreviewTexturesIfDirty`）。

### 15.155 [昼夜光照 / `Light2D` 运行时构造] `LightingManager.instance` 实为 `null`（真正昼夜与路灯由 `TimeController` 驱动）暨安全克隆点光源规范（`LibCpp2IL` + `LogOutput.log` 实证 · `ZedNemesis v0.5.9` · 2026-11-28）

- **底层实证（`GameAssembly.dll` 反汇编 + `BepInEx\LogOutput.log` 实测）**：
  1. **`LightingManager.instance` 在实机主世界中常驻为 `null`**：`LogOutput.log` 48 项原版耗时监控实测 `LightingManager.LateUpdate` 命中 `0` 次，全游戏真正的昼夜环境光、街灯与车灯定时均由 **`TimeController.instance`**（`allLightOpenFlag`、`globalLight`、`globalLight2DIntensity`）在 `SetLightingFloat()` / `AdvanceWorldTime()` 中更新（并驱动 `LightTimer.OnTimeUpdate`）。若以 `LightingManager.instance?.globalIntensity < 0.68f` 判黑夜，会因 `null` 恒退回默认亮日 `1.0f`，导致夜晚探照灯不亮、3D 灯头泛白及 AI 夜间缩视距全数失效。
  2. **裸建 `AddComponent<Light2D>()` + 开启体积光隐患**：Unity 2023 URP 2D IL2CPP 下直接 `new GameObject` 后 `AddComponent<Light2D>()` 容易缺失安全层配置、开启 `volumeIntensityEnabled = true` 或修改半径角度后未刷新网格与包围球，导致 2D 光照无效或被错误剔除。
- **工程避坑规范**：
  1. **权威昼夜读取链路**：判断是否夜间统一优先读取 **`TimeController.instance.allLightOpenFlag`**（与原版全城路灯 100% 同步）及 **`TimeController.instance.globalLight`**（`intensity * RGB亮度`，次选 `tc.globalLight2DIntensity`），再以 `LightingManager.instance` 与 `GameData.inGameTime` 作为低优先级兜底；
  2. **自定义 `Light2D` 强制走原版模板克隆链**：依次尝试 `Resources.Load<GameObject>("FX/URPLight2D")` → `"FX/CharacterDefaultLight"` → `player.handFlashLight` → 场景非 `Global` 的有效 `Light2D`，剔除子物体与 `LightTimer` 等多余组件、注入排除 `Roof`/`Bake` 的完整 `SortingLayer` 白名单、关闭 `shadowsEnabled` / `volumetricEnabled` / `volumeIntensityEnabled` 并清空 `lightCookieSprite`，每次配置参数或激活时显式调用 `MarkForUpdate() + UpdateMesh(true) + UpdateBoundingSphere()`。
- **标准实现 (`ZedNemesis v0.5.9`)**：见 [`NemesisCitadelSystems.cs`](../mods/ZedNemesis/src/NemesisCitadelSystems.cs)（`GetAmbientGlobalIntensity` / `IsNightOrDusk` / `CreateSafeClonedPointLight2D` / `RebuildLight2DGeometry`）与 [`NemesisCitadelBuildings.cs`](../mods/ZedNemesis/src/NemesisCitadelBuildings.cs)（`BuildInteriorLight` / `Tick`）。

### 15.157 [HUD 锚点布局 / 通缉首领触发] 原版 `MinimapPanel` 屏幕坐标反算锚点暨击杀 Boss 触发通缉防重入锁规范（`ZedNemesis v0.6.0` · 2026-11-28）

- **避坑要点与实证**：
  1. **将 IMGUI 控件精确锚定在原版 UGUI 右上角小地图（`MinimapPanel`）正下方**：原版小地图在不同分辨率、UI 缩放或折叠状态下屏幕位置不同，硬编码右上角偏移极易出现遮挡或悬空；同时顶部中央 `Boss` 血条区在撤走原顶部通缉栏后应回收纵向偏移避免无谓留白。
     - **标准解法**：通过 `MinimapPanel.instance` 与 `MinimapPanel.HudVisible` 检查面板当前可见性与展开状态（`visualVisible` / `expanded` / `windowRoot` / `visualRoot`），对目标 `RectTransform` 调用 `GetWorldCorners(_minimapCorners)` 并依据所属 `Canvas.renderMode` 转换世界角点到屏幕坐标，取 `Screen.height - minY` 作为底部起始 `Y`（向下留白 `8px` 并右缘对齐）；当小地图折叠、隐藏或无有效包围矩形时优雅回退至右上角安全区。
  2. **“升满通缉触发 Boss 战”时的击杀回调重入陷阱**：若达到 `5★` 时触发 Boss 战，而击杀 Boss（或护卫）瞬间阵营击杀事件（如 `OnNemesisHumanKilled`）又会调用 `ReportPlayerCrimeAgainstIronOrder` 刷新 `5★` 通缉，若仅判断“当前是否已有存活 Boss”，在刚击杀 Boss 的瞬间会立刻刷出第二只 Boss。
     - **标准解法**：在通缉状态机中维护防重入锁 `_fiveStarBossTriggeredThisWanted`：本轮通缉内一旦成功触发 `5★` 首领战即置 `true`，击杀原 Boss 时保持锁定绝不再刷；仅当通缉彻底重置（`ResetAllState` / `ClearWantedStars`）或自然降星至 `< 5` 时清除标志，既杜绝连环刷 Boss，也支持消星脱战后日后重回大本营升 `5★` 召唤增援统帅。
- **标准实现 (`ZedNemesis v0.6.0`)**：见 [`NemesisFactionDiplomacy.cs`](../mods/ZedNemesis/src/NemesisFactionDiplomacy.cs)（`_fiveStarBossTriggeredThisWanted` / `GetCurrentWantedStarCap` / `ResolveWantedHudRect` / `DrawWantedHud`）、[`NemesisIronCitadel.cs`](../mods/ZedNemesis/src/NemesisIronCitadel.cs)（`FindSecondIslandHqContaining` / `IsSafeBossSpawnPoint` / `TriggerFiveStarBossEncounter`）与 [`NemesisManager.cs`](../mods/ZedNemesis/src/NemesisManager.cs)（`threatTopY`）。

### 15.158 [手持道具 / 传送带物理 / 多层管网] `ThrowHoldingItem`/`DropHoldingItem` 右键误丢拦截、`BasicCharacterController.extraVelocity` 安全推动角色与丧尸及 `DeployableItem_Turret` 无 `zLayer` 陷阱（ZedIndustry v1.0.24 新增）

- **底层机制与避坑实证（`Mono.Cecil` + `LibCpp2IL + Iced` 核验）**：
  1. **非工具类手持 `Material` 默认左键无反应、右键直接丢出**：当模组道具以 `ItemType.Material` 注册且支持装备至手持槽（`HumanCharacterController.EquipHoldingItem`）时，左键不会触发近战挥击而右键会走 `ThrowHoldingItem` / `DropHoldingItem` 将手持物体掷出。若要实现类似《通用机械》配置扳手的自定义手拉管线与模式切换，**必须同时挂载**：
     - `HumanCharacterController.OnMouseDown_Leven` / `OnMouseHold_Leven` / `OnMouseUp_Leven`（实证 `sh=1, ret6=False, j6=False`）；
     - `HumanCharacterController.ThrowHoldingItem` / `DropHoldingItem` / `UseHoldingItem`（全部 `sh=1, ret6=False, j6=False`），在持扳手且非UI拦截态返回 `false` 彻底封堵误丢；
     - 配合 `ShortcutManager.SelectShortcut` + `ButtonsPanel.ShowButtons` + `BasicItemUI.OnLeftMouseButtonDoubleClick`，让快捷栏数字键、左键菜单和双击都能直接切出手持扳手。
  2. **`DeployableItem_Turret` / `BasicItem` 无 `zLayer` 属性**：`DeployableItem` 继承自 `BasicItem -> MonoBehaviour`，其上仅有体素台阶高度 `standVz` 与 `itemData`，并不存在类似 `TerrainObject.objectData.zLayer` 的楼层字段；建管网端点索引时对活跃炮台（`activeInHierarchy`）应归属玩家当前所在渲染楼层 `player.characterData.zLevel`。
  3. **传送带安全推人与丧尸陷阱（禁止改写 `transform.position`）**：通过 `GameController.instance.characterList` 遍历活体玩家、NPC 与丧尸（过滤 `deadFlag` / `netDeadFlag` / `scriptedMoveFreezeActive` / `hc.isDriving`），使用 `Vector2.MoveTowards(c.extraVelocity, targetVel, dt * 16f)` 叠加向非运动学 `c.m_rigidbody.velocity` 沿带方向差值加速。全部走 Unity 2D 碰撞解算，遇到墙体/路障/铁丝网自然顶住绝不穿墙。
  4. **接地排序层获取**：从 `MapController.instance.tilemap_surfaceDecal.GetComponent<Renderer>()` 读出地面最高装饰贴图层的 `sortingLayerID` 与 `sortingOrder`，将传送带、管网、在途货品依次置于 `sortingOrder + 2 .. + 7`，保证贴地清晰且位于人物脚下与建筑下方；两点拖拽幽灵预览则取玩家 `srList[0]` 排序层加偏移渲染在机器之上。
- **标准实现 (`ZedIndustry v1.0.24`)**：见 [`IndustryConduitSystem.cs`](../mods/ZedIndustry/src/IndustryConduitSystem.cs)、[`IndustryPowerAndGrid.cs`](../mods/ZedIndustry/src/IndustryPowerAndGrid.cs) 与 [`ZedIndustryPlugin.cs`](../mods/ZedIndustry/src/ZedIndustryPlugin.cs)。

### 15.159 [音频 / 离屏 3D 渲染 / .NET 6 压测] Unity 2023 IL2CPP 音频样式裁剪、`RenderTexture.active` 恢复保护与零硬依赖跨模组 3D 资产规范（`ZedNemesis v0.7.0` · 2026-11-28）

- **避坑要点与实证**：
  1. **Unity 2023.1.18f1 IL2CPP 裁剪白/黑名单扩展（Stage-2 `Mono.Cecil` 抓包实证）**：
     - `AudioSource.panStereo`（`get/set`）与 `GUIStyle.fontStyle`（`set`）在本游戏 IL2CPP 构建中**已被裁剪**，一旦引用即会阻断 IL 安全门禁；
     - 可用原生通道路线（经门禁验证 `[native=True]`）：使用 [`UnityEngine.UnityWebRequestModule.dll`] + [`UnityEngine.UnityWebRequestAudioModule.dll`] 下的 `UnityWebRequestMultimedia.GetAudioClip` 与 `DownloadHandlerAudioClip.GetContent` 异步加载 `.ogg` 音乐，配合 `AudioSource.volume` 与 `AudioSource.timeSamples` 实现多阶段 Boss 战歌「首遍前奏 + 无缝副歌循环」及车尾音距离衰减，同时以 `GUI.skin.label` 基础字号与描边实现安全 HUD，彻底避开被裁剪属性。
  2. **离屏 3D `CommandBuffer` + `RenderTexture` 必须保存并恢复 `RenderTexture.active`**：
     - 在使用多组独立 48° 正交 `CommandBuffer` 离屏渲染 `TMSH` 3D 模型（3D 无人战车、空中炮艇与坠毁残骸、13 骨骼重装机甲）时，任何直接修改 `RenderTexture.active` 的通道都必须在 `try { ... } finally { RenderTexture.active = prevActive; }` 中严格还原上一激活缓冲，防止污染原版 URP 2D 主管线渲染状态。
  3. **零硬依赖跨模组资产自包含烘焙法则**：
     - 复刻兄弟模组（如 `ZedTitanMech` / `ZedArsenal`）的机甲造型或重武器体验时，绝不引用其运行时 DLL 或假定其已安装；应离线提取并重烘为专属阵营涂装的独立 `.tmesh` + `tex_*_iron.png` 打包进自身 `assets/boss_3d/`，同时独立拷贝火神加特林音效至 `assets/sfx/`，并在武器发放处以软兼容查表配合原版 M249 (`421`) 兜底。
  4. **`.NET 6.0` Mod 反射压测脚本的宿主选择**：
     - 直接通过 `[Reflection.Assembly]::LoadFrom` 挂载 .NET 6.0 编译的 Mod DLL 执行离线压测（如 `run_voxel_citadel_stress.ps1`）时，Windows PowerShell 5.1 (.NET Framework 4.8) 加载 `dotnet\System.Private.CoreLib.dll` 会抛出 `Could not load type 'System.Object' from assembly 'System.Private.CoreLib, Version=6.0.0.0'`；必须使用 `.NET 6+` 宿主（`pwsh.exe (PowerShell 7)`）运行，并注意排除 `Mono.Cecil.ArrayType` 的合成方法（`.ctor`/`Get`/`Set`/`Address`）以免误报跨程序集缺失。
- **标准实现 (`ZedNemesis v0.7.0`)**：见 [`NemesisBossAudio.cs`](../mods/ZedNemesis/src/NemesisBossAudio.cs)、[`NemesisBoss3DRigs.cs`](../mods/ZedNemesis/src/NemesisBoss3DRigs.cs)、[`NemesisBossEntities.cs`](../mods/ZedNemesis/src/NemesisBossEntities.cs)、[`NemesisBossDirector.cs`](../mods/ZedNemesis/src/NemesisBossDirector.cs) 与 `build_nemesis_boss_3d.py`。

### 15.160 [联机载具同步 / 草层遮挡 / 原版冷链 / 拓展舱边沿] `NetVehicleSync.HostSendSpawnTo` 置空 `inventoryData`、`TerrainGrassCell.frontRenderer (+60)` 覆盖车身与 `FoodRefrigeration` 冷链实证（`LibCpp2IL` 实证 · `ZedRV v2.0.3` · 2026-11-28）

- **底层机制与避坑实证（`GameAssembly.dll` + `Iced` 反汇编实证）**：
  1. **联机 `MsgVehicleSpawn` 剥离 `VehicleData.inventoryData` 致客机识别失效**：`ZedZone.Net.NetVehicleSync.HostSendSpawnTo` (`RVA=0xE0DFC0`) 在调用 `SerializeVehicleData` 发送生成包前会先保存并临时将 `vehicleData.inventoryData`（`+0x40`）清空为 `null`。若模组仅依赖 `vd.inventoryData.inventoryId` 识别自定义载具，房主端正常但客机收到的 `VehicleData.inventoryData` 为 `null`，会将房车/改装车退化显示为原版卡车。
     - **标准解法**：新增独立静默 `NetChatSync` 身份映射通道（如 `__ZEDRV_VID__:MAP|netId|uid|kind|...`），通过安全 Postfix 挂载 `NetVehicleSync.HostSendSpawnTo`（房主推送）与 `NetVehicleSync.OnClientReceiveSpawn`（客机认领 `ClientTryGetVehicleByNetId` 并兜底重请求），同时配合定期检查与 `ScanAndAttachLiveRvs` 保底同步状态与外观（`DoorOpen` / `SlideOutExpanded` / `PaintId`）。
  2. **草地前景渲染器 `frontRenderer (sortingOrder = +60)` 导致车内草穿模**：原版 `TerrainGrassCell` 拥有两套 `MeshRenderer`——`backRenderer`（`sortingOrder = -50`，低于 3D 地板 Quad `-20`）与 `frontRenderer`（`sortingOrder = +60`，高于人物 `0` 与近景墙壁 `+25`）。每帧 `TerrainGrassController.UploadPressers()` 清空 `framePressers` 后仍会激活附近 `frontActiveCells` 的 `frontRenderer`，角色走近或踩入车厢触发的压草事件也会把整片 `12×12` 草块前景层推到地板和家具之上。
     - **标准解法**：停靠载具不再间歇误调 `TerrainGrassController.PressGrass(...)`；通过 Harmony Postfix 挂载 `TerrainGrassController.UploadPressers()`，每帧对包围盒与任一在屏房车底盘/展开拓展舱（`zLevel == 0`）相交的 `frontActiveCells` 将 `cell.frontRenderer.enabled = false`，保留 `backRenderer (-50)` 在地板之下、车辆开走即刻恢复原版前遮挡。
  3. **原版食物冷链保鲜与蓝色冷藏 UI 图标体系**：原版食材过期进度不依赖 `ItemData.durability`，而是基于生产时间戳与 `ItemData.properties[0]` 冷链顺延时间。`TerrainObject_Production_Fridge.UpdateRefrigeration` 推进逻辑为：仅当 `NetSim.advanceWorldEvents == true` 且通电时，按游戏时间差 `delta * (1 - agingRate)` 调用 `FoodRefrigeration.ApplyColdCredit(inv, credit, gd.inGameTime)`；背包 UI 中的蓝色冷藏标识由 `FoodRefrigeration.ComputeInventoryChillScope(inv)` 返回 `ChillScope.Active (2)` 驱动（且在有/无电状态切换时须调用 `FoodRefrigeration.ClearDisplayCache()`）。
     - **标准解法**：为 3D 迷你冰箱及由房车/V2L 供电的 2D 迷你冰箱接入 `ApplyColdCredit`（按 `gd.inGameTime` 累积推进、`0.20f` 老化倍率）与 `ComputeInventoryChillScope` Postfix（注意 2D 冰箱仅当原版 `fridge.isRefrigeratingForDisplay` 为 `false` 但房车/V2L 实际供电时补充推进，防与原版逻辑叠倍）。
  4. **拓展舱视觉折叠与物理可交互阈值撕裂防线**：`Rv3DCabinController` 中 `IsSlideOutPhysicallyOpen` 阈值为 `0.88f`，但家具交互锚点刷新旧代码仅监听跨过 `0.82f` 边沿，导致再次展开越过 `0.82f` 时因 `<= 0.88f` 跳过注册、随后涨过 `0.88f` 却再无刷新机会而使家具永久不可互动。须同时监测 `0.82f`、`0.88f` 双边沿与到达目标 `0f/1f` 终点帧，且激活动作同步刷新实时世界坐标与包围盒。
- **标准实现 (`ZedRV v2.0.3`)**：见 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs)、[`RvManager.cs`](../mods/ZedRV/src/RvManager.cs)、[`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs)、[`Rv3DFurnitureManager.cs`](../mods/ZedRV/src/Rv3DFurnitureManager.cs)、[`RvFurnitureSystem.cs`](../mods/ZedRV/src/RvFurnitureSystem.cs) 与 [`RvStatePersistence.cs`](../mods/ZedRV/src/RvStatePersistence.cs)。

### 15.161 [1 岛 ↔ 2 岛无船直切 / 地图配置交换] `SecondIslandData.inactiveMapConfigData` 交换链、`UpdateMapSize` 尺寸映射表及切岛载具防丢流 (`LibCpp2IL + Iced` 实证 · `ZedDevToolkit` · 2026-11-28)

- **底层实证（`GameAssembly.dll` 反汇编 + `Mono.Cecil` 核验）**：
  1. **原版双岛活跃配置交换模型**：`GameData.isOnSecondIsland` (`0x18146E740`) 等价于 `secondIslandData != null && activeIslandIndex == 1`；活跃岛屿放在 `gd.mapConfigData` (`+0x080`)，非活跃另一座岛始终保存在 `gd.secondIslandData.inactiveMapConfigData` (`+0x0A8`)。首次登 2 岛（`gd.secondIslandData == null`）须按原版 `SecondIslandVoyageManager.TryDepart` 逻辑调 `SecondIslandVoyageManager.GetSecondIslandSeed(gd)` + `SecondIslandGenerator.CreateSecondIslandConfig(seed)` 创建 `SecondIslandData`（赋 `island2MapId`、`inactiveMapConfigData`、`bossDefeated = new Il2CppStructArray<bool>(3)`、`progressLayoutVersion = 3`）；已存在则于出发前校验 `SecondIslandRebuild.NeedsRebuildOnDepart(gd)` 并调 `RebuildBeforeDeparture(gd)`。若仅做“人物测试直传”而不想吞掉玩家在岸边维修的小船，严禁调 `TerrainObject_RepairableBoat.DetachFromChunkData` 或写入 `travelingBoatTod`。
  2. **`StoryModeManager.UpdateMapSize` (`0x1804BE490`) 精确 5 档尺寸映射**：切岛时必须先将 `gd.mapConfigData.mapSize` 同步写入静态 `MapController.mapSizeX / mapSizeY` 再重载地图：`2 -> 64×40`、`1 -> 32×20`、`0 -> 16×10`、`-1 -> 6×4`、`-2 -> 8×6`。
  3. **`MapController.InitMapTextureForSwitch` (`0x181382250`) 完整建图与双标志完成判定**：协程启动后会依次自动执行 `TerrainTileSetSwitcher.ApplyForCurrentIsland()`、`ChunkDataManager.ClearCache()`、海水/地形/道路（`GenerateRoadsFromEdgeListCoroutine` → `BuildRoadCenterIndex`）、湖泊、基地图、`FogTextures`、`SecondIslandRadiation.BuildMaskCoroutine` 与 `SporeFogField.BuildCoroutine`，并在结束瞬间设置 `mc.dataInitialized = true (+0x7A8)` 且 `mc.isMapSwitchMode = false (+0x7A9)`。IL2CPP 下可直接用 `mc.StartCoroutine(mc.InitMapTextureForSwitch())` 搭配 `MonoBehaviour.Update()` 纯 C# 轮询该双标志位等待完成，规避托管 `IEnumerator` 协程互操作封装。
  4. **无丢车 & 无 UI 懒加载闭环顺序**：切岛前若玩家在地下先切回地面 `0` 层，若正在驾车须先 `player.GetOutVehicle()` 再触发存盘与 `BasicVehicle.ReleasePlayersVehiclesForIslandSwitch()`（将玩家载具退回原岛 `ChunkData`），随后再 `mc.CleanupForMapSwitch()` -> 交换配置并置 `activeIslandIndex` -> 通过 `StoryModeManager._instance` 或手动安全销毁非玩家角色/尸潮 -> 重设尺寸、`mc.mapData`、`mc.ReloadMapData()`、`ColorPaletteFeature.instance?.ClearGlobalTone(0f)` -> 通过 `PDAPanel._instance.GetComponentInChildren<MapPanel>(true)`（禁读任何 UI 的懒单例属性）将 `mp.isPanelInitialized = false` -> 跑完 `InitMapTextureForSwitch` 后选安全陆地落点（2 岛取 `SecondIslandGenerator.GetPlayerDisembarkPosition` / `TryGetBeachLandingWorldPosition`，1 岛取 `InGameController.TryGetPlayerBornWorldPosition` / `homeBoatPos`，并用 `IsInOcean` + `FindNearestLandPosition` 兜底）-> `RefreshChunks(true)` 等待目标区块就绪 -> `RefreshTerrain` + `NavigateManager.RebuildAllInRange_Sync` + `GOAPNPCManager.PlaceTravelCompanionsNear` + 刷 `MinimapPanel._instance` 并落盘存一次。
- **标准实现 (`ZedDevToolkit`)**：见 [`DevIslandTeleport.cs`](../mods/ZedDevToolkit/src/DevIslandTeleport.cs)、[`ZedDevToolkitPlugin.cs`](../mods/ZedDevToolkit/src/ZedDevToolkitPlugin.cs) 与 [`DevToolkitPanelUI.cs`](../mods/ZedDevToolkit/src/DevToolkitPanelUI.cs)。

### 15.162 [Boss BGM 静音压制 / 全游戏 SortingLayer 表 / 大型基地防失联] `BGMController` 四路音源静音与恢复、`GameController.bgmVolume` 防平方衰减及巨型空中单位置顶与跟踪轨迹（`Cecil` + `globalgamemanagers` 实证 · `ZedNemesis v0.7.1` · 2026-11-28）

- **底层实证（`Assembly-CSharp.dll` / `UnityEngine.AudioModule.dll` Cecil 核查 + `globalgamemanagers` 扫描）**：
  1. **`BGMController` 4 路音源与独立 `GameController.bgmVolume`**：
     - `AudioCategory` 枚举仅含 `Sfx=0 / Vehicle=1 / Ambience=2 / UI=3`（不存在 `Music`），音乐总开关对应独立属性 `GameController.instance.bgmVolume`（而非 `soundVolume`）。若再把 `AudioController.CategoryVolume(Sfx/Ambience)` 与 `gc.soundVolume` 连乘并叠乘 `0.72f` 系数，会把 Boss 配乐衰减成极微弱背景声；正确做法是只读取 `GameController.instance.bgmVolume`（做适度感知抬升 `Pow(bgmVol, 0.72f)`，静音时严格归 `0`）。
     - 实证 `AudioSource.get_mute / set_mute` 在本游 Unity 2023 IL2CPP 中具备原生 `NativeMethodInfoPtr_*`（未被裁剪），可对 `BGMController.instance` 下的 `audioSource`、`audioSource_location`、`audioSource_combat`（保留 `audioSource_Ocean` 环境海浪）每帧设 `mute = true` 彻底静音原版 BGM，战后恢复 `mute = false` 并调用 `BGMController.instance.ApplyVolumeSettings()` 无损续播。
  2. **游戏全量 `SortingLayer` 次序与高空单位防屋顶遮挡**：
     - 实证 `globalgamemanagers` 的 2D `SortingLayer` 从低到高依次为：`Default → Surface → FX_BG → Character → FX_FG → Roof → Bake`。使用 `Character` 层在高大建筑附近飞行时极易被上层屋顶图元压住；对不参与地面 2D 照明的高空 Boss 飞行器与空中血条（如 `NemesisBossGunshipEntity`），通过 `SortingLayer.NameToID("Roof")`（`sortingOrder = 12000+`）可稳定浮于全图屋顶之上，而地面投影与锁定红圈仍留在地面 `Character/Surface` 排序层。
  3. **超大型基地 (`192×192` 格) 空中单位严禁锚定基地中心盘旋**：
     - 在大型城塞激战中玩家常拉扯离开基地几何中心 `30~70m`；若将炮艇机盘旋中心硬绑 `hqSite.GetWorldCenter()`，会导致大飞机飞出屏幕之外且玩家永远无法命中却仍被远程点名。空中作战载具必须使用平滑阻尼跟随 `playerPos` 的可视椭圆轨道并按 `AltitudeY` 压低北向偏移（辅以距离极限强拉回与离屏边缘 `GUI.Box` 指引牌），同时确保原生步枪模板查表使用真实类名 **`BasicRangedWeapon`**（不存在 `BasicWeapon`）。
- **标准实现 (`ZedNemesis v0.7.1`)**：见 [`NemesisBossAudio.cs`](../mods/ZedNemesis/src/NemesisBossAudio.cs)、[`NemesisBoss3DRigs.cs`](../mods/ZedNemesis/src/NemesisBoss3DRigs.cs)、[`NemesisBossEntities.cs`](../mods/ZedNemesis/src/NemesisBossEntities.cs)、[`NemesisCombatEffects.cs`](../mods/ZedNemesis/src/NemesisCombatEffects.cs) 与 [`NemesisBossDirector.cs`](../mods/ZedNemesis/src/NemesisBossDirector.cs)。

### 15.163 [自定义实弹拦截穿透 / 对象池指针复用污染 / `PlayClipAtPoint` 3D 静音] `BasicBullet.FixedUpdate` 空命中推进逃逸、`BasicBullet.Init` 指针清理及 2D 12 声道音效池规范（`GameAssembly.dll` 反汇编 + `LogOutput.log` 实证 · `ZedNemesis v0.7.3` · 2026-11-28）

- **底层实证（`LibCpp2IL + Iced` 反汇编 `BasicBullet.FixedUpdate` `VA=0x18143AC80` / `UpdateHitCheck` `VA=0x18143D2B0` / `DestroyBullet` `VA=0x18143A480` & 实机日志）**：
  1. **`UpdateHitCheck` 置空 `vanillaResult = default` 时 `BasicBullet.FixedUpdate` 当帧仍会强行推进并拉出穿体曳光**：
     - 反汇编证实：`BasicBullet.FixedUpdate` 在调用 `UpdateHitCheck()` (`+0DE`) 返回后直接以 `RaycastHit2D.op_Implicit` (`+0FE`) 判断命中；一旦模组为吞掉或改写无碰撞体自定义实体的碰撞把 `vanillaResult` 设成 `default`，原版不会立即中断 `FixedUpdate`，而是当帧照常执行 `+110..+26C`（`transform.position += right * bulletSpeed * fixedDeltaTime` + `BulletTrailEffect`）——高速步枪（`bulletSpeed = 300~350`）单帧即可冲过并画出 `5~7m` 长尾曳光线横穿小车/机甲表面。
     - **标准解法 (`FinalizeBulletImpactVisuals` + `FixedUpdate` Prefix)**：在绘完至命中点 `exactHitPt` 的精短曳光后，将 `bullet.positionTemp` 与 `bullet.bulletTrailPositionTemp` 锁回 `exactHitPt`、`bulletSpeed = 0f`、`bulletDamage = 0f`、`bounceTime = 0`、`penetrateTime = 0`，并登记到停止拦截集合 `_stoppedBulletPtrs` 供 `BasicBullet.FixedUpdate` Prefix 直接返 `false` 阻断后续步进与检测（切勿设 `bullet.enabled = false` 以免污染对象池！），同时按沿弹道先后 `hitAlongT` 与 `vanillaHitDist` 排序只结算最先击中的实体（配合表面半径退距求交与多高度覆盖圆）。
  2. **对象池复用同 `BasicBullet.Pointer` 未清除导致后发实弹真·穿透漏判**：
     - 原版子弹销毁后回池复用于新开枪的子弹，`Pointer` 地址完全复用；若未在 `BasicBullet.Init` Postfix 清理 `_stoppedBulletPtrs` 与各单位/无人机/哨塔的 `_hitBulletPtrs`，新弹一进 `UpdateHitCheck` 即被当成“已击中过该实体”的旧指针跳过，直接从其身体穿过命中后方墙体与敌兵。须统一挂钩 `BasicBullet.Init`（已实测无 ICF/RET6/JCC6 风险）执行生命周期重设。
  3. **俯视角 `AudioSource.PlayClipAtPoint` 因相机 Z 轴远距被 3D 对数衰减压致几近无声**：
     - 实机日志证实全部 `12/12` 通用 SFX + `9/9` Boss SFX + `4` 火神 WAV 已正常加载，但游戏主相机的 `AudioListener` 位于高空负 Z 轴（约 `-10..-30`），而 `AudioSource.PlayClipAtPoint(pos)` 生成在 `z = 0` 的是 `spatialBlend = 1.0f, minDistance = 1.0f` 纯 3D 临时音源，衰减 `-28 ~ -38 dB` 并被全屏 BGM 完全盖死。
     - **标准解法 (`NemesisSfx2DBank`)**：参照 `ZedRV/RvTurretAudio.cs` 与 `ZedArsenal/ArsenalArmorAudio.cs` 建立常驻 `DontDestroyOnLoad` **12 声道 2D 轮询音效池**（`spatialBlend = 0f`、遵守 `15.6`/`15.28` 原生只写白名单），手算 2D 平面距离衰减（`<= 10m` 满响度，`10m~maxDist` 平滑降至 `0.25×`）并读取 `GameController.soundVolume` 与 `AudioController.CategoryVolume(AudioCategory.Sfx)`（叠加 `Pow(..., 0.78f)` 响度曲线），彻底消除任何 `PlayClipAtPoint` 调用；同时给 `LoadClipFromFile` 配上基于 `AudioClip.Create + SetData` 的 16/24/32-float 手动 RIFF/WAVE 解析兜底防官方缓存上限丢音。
- **标准实现 (`ZedNemesis v0.7.3`)**：见 [`ZedNemesisPlugin.cs`](../mods/ZedNemesis/src/ZedNemesisPlugin.cs)、[`NemesisBossEntities.cs`](../mods/ZedNemesis/src/NemesisBossEntities.cs)、[`NemesisTacticalProps.cs`](../mods/ZedNemesis/src/NemesisTacticalProps.cs)、[`NemesisCombatEffects.cs`](../mods/ZedNemesis/src/NemesisCombatEffects.cs)、[`NemesisAudioSynth.cs`](../mods/ZedNemesis/src/NemesisAudioSynth.cs) 与 [`NemesisBossAudio.cs`](../mods/ZedNemesis/src/NemesisBossAudio.cs)。

### 15.164 [离线 RT 3D 剪影受击 / `BasicArrow` 弓弩弹道 / `vanillaHitDist` 误屏蔽] 48° 正交骨骼 2D 凸包实时同步、`prevSq` 高速弹丢段及 `BasicArrow` 无 `DestroyBullet` 停飞规范（`Assembly-CSharp.dll` Cecil + 实机排障实证 · `ZedNemesis v0.7.4` · 2026-11-28）

- **底层实证（`Mono.Cecil` 扫描 `BasicBullet`/`BasicArrow` + 实机受击排障）**：
  1. **多骨骼离屏 RT 实体绝不可仅用几个固定静态圆当受击箱**：以 48° 正交离屏 `CommandBuffer` 渲染 13 骨骼机甲时，实际 2D Quad 高度（`torso_hull` / `left_shoulder_gl` / 挥动右臂炮管）和左右展开宽度随转向、步态及倾斜大幅变化，居中静态小圆必然导致肩部、头部、手臂炮管“看得见却穿弹”。
     - **标准解法 (`NemesisBoss3DRigs.cs`)**：加载 `.tmesh` 时按 26 主/对角方向 + 8 象限极值提取轻量化三维表面采样壳（零 GPU 读回、每部件 20~56 点）；将骨骼矩阵计算与 RT 渲染节流解耦（矩阵每帧更新，RT 保持 36ms 节流），对每个部件按相机俯仰公式 `wx = qPos.x + px*scaleX`、`wy = qPos.y + ((py - focusY)*cos48 + pz*sin48)*scaleY` 实时投影并求外扩 2D 凸包与射线精准求交，做到与 `ZedTitanMech` 同源的“所见即受击”。
  2. **高速弹道段截断与 `vanillaHitDist` `Trigger`/自身载具误屏蔽陷阱**：
     - `BasicBullet.FixedUpdate` 对超高速弹（如 `ZedTitanMech` 火神炮 `bulletSpeed=760`）单帧步长超过 `16m` (`prevSq >= 256f`)；若拦截判定把 `prevSq` 上限写死在 `256f` 或未以 `startPos` 兜底首帧，子弹会直接“瞬移跳过”无碰撞体目标；应放宽至 `2500f` 并在 `bestAlongT > vanillaHitDist + 0.25f` 比对前通过 `ResolveEffectiveVanillaHitDist` 排除 `col.isTrigger`、射手自身及其驾驶载具碰撞体，防止身旁门区 Trigger 或自身机甲碰撞盒误屏蔽远处目标命中，同时在 `FinalizeBulletImpactVisuals` 补停 `bullet.targetWorldPosition = stopPos` 并置 `trailRenderer.emitting = false`。
  3. **`BasicArrow`（弓弩箭矢）与 `BasicBullet` 同等拦截但无 `DestroyBullet()`**：
     - `BasicArrow` 直接继承 `MonoBehaviour`（不继承 `BasicBullet`），命中判定为 `UpdateHitCheck()`/`FixedUpdate()`/`Init()`，无 `DestroyBullet()`、`bounceTime`、`bulletSpeed`，对应字段为 `arrowSpeed`、`damage` 与内部标志 `m_consumedFlag`。必须与 `BasicBullet` 一并挂钩 `Init` / `FixedUpdate` / `UpdateHitCheck`，拦截命中后清零 `arrowSpeed`/`damage`/`penetrateTime`、置 `m_consumedFlag = true` 并设 `trailRenderer.emitting = false` + `Destroy(arrow.gameObject)`，再登记 `_stoppedBulletPtrs` 防止对象池/残帧穿刺。
- **标准实现 (`ZedNemesis v0.7.4`)**：见 [`NemesisBoss3DRigs.cs`](../mods/ZedNemesis/src/NemesisBoss3DRigs.cs)、[`NemesisBossEntities.cs`](../mods/ZedNemesis/src/NemesisBossEntities.cs)、[`NemesisTacticalProps.cs`](../mods/ZedNemesis/src/NemesisTacticalProps.cs)、[`ZedNemesisPlugin.cs`](../mods/ZedNemesis/src/ZedNemesisPlugin.cs) 与 [`NemesisIronCitadel.cs`](../mods/ZedNemesis/src/NemesisIronCitadel.cs)。

### 15.165 [非碰撞体拦截弹道隐身 / 站桩开枪误瞬移 / Boss 双武器与短窗吸收] `FinalizeBulletImpactVisuals` 曳光补绘、`NavigateManager + GOAPAgent` 真实寻路卡死验证及长距风筝节拍防秒（`Assembly-CSharp.dll` Cecil + 实战排障 · `ZedNemesis v0.7.5` · 2026-11-28）

- **底层机制与避坑要点**：
  1. **非碰撞体 3D 轮廓命中禁用 `trailRenderer.emitting = false` + 秒删以免弹道隐身**：
     - 对无人车、钢铁机甲、空中炮艇机等无物理碰撞体的离屏 3D 实弹拦截（`!hasRaycastHit`），子弹可能在刚发射后的首帧或极短跨度内命中；此时立即置 `bullet.trailRenderer.emitting = false` 并调用 `DestroyBullet()`（或箭矢 `Destroy(arrow.gameObject)`）会直接中断并摧毁尚未拉出长度的原生 `TrailRenderer`，造成玩家只看到命中火花却看不见子弹/箭矢飞掠弹道。
     - **标准解法**：移除子弹与箭矢截停时的 `trailRenderer.emitting = false`，补充 `bullet.SetBulletWorldPosition(stopPos)`，并在 `!hasRaycastHit`（含 `BasicArrow`）时以 `prev2`/`startPos` 截断（≤12m/10m）补发射一条短时（`0.105~0.12s`）渐隐可见曳光线。
  2. **Boss/总司令防卡死跃迁必须联动真实寻路探测，严禁开火站桩期间原地瞬移**：
     - 若总司令或机甲正处于有效交战区间且直线视线通畅（`HasLineOfSight`）开火，仅因战术坐标轮换使 `Vector2.Distance(pos, desiredPos) > 3.2f` 且原地停驻 ≥3s 就强行传走，会导致 Boss 站在空地上边打边无故瞬移。
     - **标准解法**：记录活跃开火时间戳 `_lastCombatFireTime`（3.6s 豁免）及移动意图标志 `attemptedMove`，站在有效射程与无遮挡视线内开火时直接重置停滞计时；仅在确认脱靶/无视线/试图移动却受阻时，每 `0.45s` 节流结合 `NavigateManager.instance.GetWaypoints(myVec3, goalVec3, true, false, zLevel)`、`GOAPAgent.CheckPathReachable(goal)`/`cantFindPath`/`isStuck` 与本地 8 方向物理射线+重叠探测（`CountOpenWalkDirsAround`）核实确实无路可通才突围跃迁，落位后立即调用 `_agent?.ResetStuckDetection()` 清零卡死态。
  3. **人型 Boss 双武器互斥与短窗口爆发吸收封顶**：
     - 拥有签名技能武器的角色（如 `IronCommanderBoss` 的火神加特林）必须在 `TickActiveWeaponCombat` 开头依据特技激活态与冷却窗口做硬互斥，避免同时叠加普通手持枪械连射导致瞬间爆表伤害；对于钢铁机甲与武装炮艇机等重型单位，在单发折减之外追加 `0.15~0.20s` 短时间窗累计掉血上限，从机制上杜绝高射速/多弹丸攻击在一个瞬时窗口内融化 Boss。
- **标准实现 (`ZedNemesis v0.7.5`)**：见 [`NemesisTacticalProps.cs`](../mods/ZedNemesis/src/NemesisTacticalProps.cs)、[`NemesisHumanUnit.cs`](../mods/ZedNemesis/src/NemesisHumanUnit.cs)、[`NemesisBossEntities.cs`](../mods/ZedNemesis/src/NemesisBossEntities.cs) 与 [`NemesisBossDirector.cs`](../mods/ZedNemesis/src/NemesisBossDirector.cs)。

### 15.166 [跨装等 DPS 失衡 / 硬截断导致高 DPS 倒挂与手感锁死] 1.0 秒三档递增分段软上限抗连射防秒甲、`partDmgFloat`/`defenseFloat` 共用护盾流与弱点豁免规范（`ZedArsenal` / `ZedTitanMech` / `ZedNemesis` 火力实证 · `ZedNemesis v0.7.6` · 2026-11-28）

- **底层机制与避坑要点**：
  1. **严禁使用“固定极短硬截断窗 (`0.15~0.20s`)”或“固定漏桶排空”抵抗高射速武器**：
     - 跨模组装备环境中，普通步枪（`ZedArsenal` SCAR-H 约 `1,000~2,500 DPS`）与顶级重武（M134 加特林 25Hz `~6,375 DPS`、`ZedTitanMech` 30mm 火神炮 `520`/发约 `~8,965 DPS`）存在 `4~8 倍` 差距；单纯翻倍血量会导致普通枪弹药枯竭而神装依旧 1~2 秒蒸发 Boss。反之若只做刚性硬封顶（窗满即 `return 0`），不仅让多段伤害打在护盾/机身突然“跳 0”破坏反馈，甚至在固定间隔采样下引发高射速吃满硬顶导致**超高 DPS 实际输出反而倒挂落后于慢射武器**的悖论。
     - **标准解法 (`NemesisCombatEffects.ApplySoftBurstWindowCap`)**：以 `1.0s` 滚动计算实际净伤窗口并实施**三档严格正斜率平滑压缩**：
       - 第 1 档（`<= softCap`）：`1.00x` 全额伤害，保障常规点射与单发武器完整体验；
       - 第 2 档（`softCap ~ hardCap`）：超额部分按 `0.25x` 折算，中高速连射依然稳步领先；
       - 第 3 档（`> hardCap`）：超载倾泻部分按 `0.06x` 持续叠加，**绝对单调递增**（已离线验证 `1000 < 2500 < 4000 < 6500 DPS` 在 4 类高危敌军模型上零反转），既让每枪都稳定跳血，又从数学上锁死任何神装在一梭子内蒸发 Boss 的可能。
  2. **人型单位 `partDmgFloat`、`defenseFloat` 与外骨骼护盾必须与软上限在统一入口前后有序串联**：
     - 在 `HumanCharacterController.OnHit` 前置钩子 `OnHumanHitPrefix` 中，先通过 `ApplyPostPartDamageCap` 按最大生命百分比单发截断后再经 `ApplySoftBurstWindowCap` 折算并除回 `pMul`，外骨骼护盾 `_exoShieldHp` 随后扣除 `cappedPrePart * pMul`——保证护盾与本体共用同一个 `1.0s` 防秒窗，且爆头与破防/打背弱点在接入窗口前叠加 `1.55x~1.65x` 宽松乘区，激励战术走位而不至于令弱点失效。
  3. **离屏编译产物与 `Il2CppInterop` 静态构造离线核验界限**：
     - 含 `UnityEngine.Color` 等代理值类型构造函数的静态类（如 `NemesisCatalog`）或调用 `UnityEngine.Time.time`（IL2CPP ECall）的函数在脱离游戏主进程的 `.NET 6` 控制台无法触发 `.cctor` / 实调，否则在 `IL2CPP.il2cpp_domain_get()` 抛 `0xC0000005`；离线校验应改用 **`Mono.Cecil` 直读 IL 字面量指令与全跨程序集调用点 (`CallSites`)** + 独立数学函数验证。
- **标准实现 (`ZedNemesis v0.7.6`)**：见 [`NemesisCombatEffects.cs`](../mods/ZedNemesis/src/NemesisCombatEffects.cs)、[`NemesisCatalog.cs`](../mods/ZedNemesis/src/NemesisCatalog.cs)、[`NemesisHumanUnit.cs`](../mods/ZedNemesis/src/NemesisHumanUnit.cs)、[`NemesisUnitController.cs`](../mods/ZedNemesis/src/NemesisUnitController.cs) 与 [`NemesisBossEntities.cs`](../mods/ZedNemesis/src/NemesisBossEntities.cs)。

### 15.167 [总装台吞料 / 原版电炉双仓复用 / 实例属性触发 IL2CPP 门禁 / 壁挂缩放被动画重置] `ChunkData` 无 `zLevel` 寻位、`attr.stackNumber` 分批退料、`MultipleInventoryPanel` 零宿主复用及 `ProductionManager` 电炉算法（`Assembly-CSharp.dll` + `GameAssembly.dll` 反汇编实证 · `ZedRV v2.1.0` · 2026-11-29）

- **底层机制与避坑要点**：
  1. **重型载具总装防吞料：先寻位并生成实车，确认后再扣料 + 按 `attr.stackNumber` 分批返还**：
     - 经 `Mono.Cecil` 核验，`ChunkData` **不存在 `zLevel` 属性**；地面层校验须在发起端确认 `ZedZone.Net.NetZLayers.LocalZLevel() == 0`，再通过 `MapController.GetChunkCoordinateByPosition` + `GetChunkByCoordinate` 验证 `BasicChunk` / `ChunkData` 已加载，围绕总装台四向紧邻点与 `4.5m~19.5m` 多圈搜索通过 `IsFootprintOutdoorAndDry` 与 `HasRvSpawnObstacle` 的露天平地，并**先 `SpawnRv(..., explicitZLevel: 0)` 成功后再执行 `ConsumeIngredients`**，任何失败均零扣料。
     - **返还不可堆叠物品陷阱**：将 `refund` 直接写入单个 `ItemData.itemNumberFloat` 后调用 `AddItemToPlayer`，一旦目标物品 `attr.stackNumber <= 1`，多余数量会被直接丢弃导致材料被“吞”。所有退料函数（如 `RefundIngredients`）必须按 `Mathf.Max(1, attr.stackNumber)` 循环拆分批次生成并依次发放或按楼层掉落。
     - **联机客机远程总装**：客机无法在世界直接创生联网车辆，须通过聊天通道发送 `ASMREQ` 由房主代为寻位并 `SpawnRv(..., placeRemoteInTrunkOnly: true, explicitZLevel: 0)`，确认生成后回发 `ASMOK` 触发客机本地扣料与补发遥控器；失败或 `6.5s` 超时走 `ASMFAIL` 保证零损耗。
  2. **`MultipleInventoryPanel.OpenPanel` 零宿主安全复用与 `InventoryData.TryAddItem` 三参真实签名**：
     - 经 `GameAssembly.dll` 反汇编核实 `MultipleInventoryPanel.OpenPanel(List<InventoryData>, TerrainObject_Production m_productionOwner)` 仅存储 `productionOwner` 指针（`[rsi+40h]`）供原版后续判断，传入 `null` 不会产生空引用解引用，搭配 `PlayerPanel.instance?.OpenPanel()` 可安全充当自研车载熔炉的输入/输出双仓面板。
     - **防错签名**：`Assembly-CSharp.dll` 中 `InventoryData.TryAddItem` 的常规重载为 3 个参数 `(ItemData m_itemdata, bool executeOnChange, bool executeStack)`（另有 `out bool` 4 参重载），不存在 4 参传整型的版本。
  3. **原版电炉熔炼速度与 `meltYieldFloat` 小数进位闭环**：
     - 经反汇编 `ProductionManager..cctor` / `UpdateElectricFurnace` / `MeltOneMaterial` / `MeltOneMaterialFractional`：`defaultMeltMaterialTime = 0.041666f`（1 游戏小时），`electricFurnaceMeltMaterialTime = defaultMeltMaterialTime / 3.0f`（`0.0138887f` 游戏天 / 个），`meltYieldFullThreshold = 0.999f`。
     - 仅当输入物满足 `attr.meltItems != null && attr.meltItems.Length > 0 && attr.meltYieldFloat > 0.0001f` 时启动熔炼；低于 `meltYieldFullThreshold` 时把产物余数按 `Record.ArcFurnaceCarry` 持久化累进并在 `>= 1f - ProductionManager.meltCarryEpsilon` 时吐出整件产物；当输出仓满导致无法放置时立即停止并保留当前原料，确保零损矿、非空拆装前拦截不丢物。
  4. **`MonoBehaviour` 实例属性触发 Cecil 门禁与壁挂家具动画缩放保真**：
     - 在继承 `MonoBehaviour` 的类型（如 `RvVehicleAttachment`）上声明带 `get`/`set` 或 `=>` 的实例属性，C# 编译器会生成缺少 `[HideFromIl2Cpp]` 的 `get_*`/`set_*` 方法，触发 `MISSING_HIDE_FROM_IL2CPP` 门禁失败；应改用普通字段或标有 `[HideFromIl2Cpp]` 的显式方法。
     - 拓展舱内（`Zone 1/2`）挂载缩放型壁挂家具时，`UpdateSlideOutFoldAnimation` 必须以 `inst.BaseScale` 为基准乘以折叠系数 `foldT`，严禁在完全展开分支硬赋 `Vector3.one` 覆盖定制缩放；壁挂吸附同时需按半宽 `GetWallMountHalfWidth` 过滤太窄墙段并内缩端距，从而自动避开门窗洞口。
- **标准实现 (`ZedRV v2.1.0`)**：见 [`RvCatalogAndAssets.cs`](../mods/ZedRV/src/RvCatalogAndAssets.cs)、[`RvManager.cs`](../mods/ZedRV/src/RvManager.cs)、[`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs)、[`Rv3DFurnitureManager.cs`](../mods/ZedRV/src/Rv3DFurnitureManager.cs) 与 [`RvHudAndUpgradeUI.cs`](../mods/ZedRV/src/RvHudAndUpgradeUI.cs)。

### 15.168 [多人动态血量缩放失效四大暗坑 & `NetPlayerSync.remotePlayerCount` 静态特性] 天数隐形膨胀 + 实体构造 `0.8f` 最低夹断 + 百分比软封顶 `TTK≈1/softPct` 定律与固定值回盾失真（`Assembly-CSharp.dll` + `Mono.Cecil` 实证 · `ZedNemesis v0.7.7` · 2026-11-29）

- **底层机制与避坑要点**：
  1. **`ZedZone.Net.NetPlayerSync.remotePlayerCount` 是公共静态属性而非实例属性**：
     - 经 `Assembly-CSharp.dll` `Mono.Cecil` 实测：`NetPlayerSync.remotePlayerCount` 对应 `get_remotePlayerCount` 标记为 `GetStatic=True`（返回 `System.Int32`）；在 C# 源码中若写成 `nps.remotePlayerCount` 会直接触发 `error CS0176`。安全写法为先判 `ZedZone.Net.NetPlayerSync.instance != null`，再用类型名访问 `ZedZone.Net.NetPlayerSync.remotePlayerCount`，并以 `1 + Mathf.Max(0, remote)` 零开销获取在线人数。
  2. **隐形天数加血乘区 + 分散入口遗漏导致“按人数降血”对后期档案毫无感知**：
     - 若 Boss 战入口与据点守军仍残留 `1.0f + Mathf.Min(0.85f, day * 0.025f)`（二岛中后期直接 `×1.50~1.85`），而 `SpawnEnemyNearPosition` 与 `OnZombieInitPostfix` 又只读原始 `GlobalHpScale = 1.0f`，单人玩家实际面对的是近乎双倍或满额 3 人血池；必须把全模组所有刷怪入口统一收口至单一 `ComputeEffectiveEnemyHpScale()` 并清除天数隐形乘区。
  3. **载具/Boss 构造函数的 `Mathf.Clamp(hpScale, 0.8f, ...)` 隐形底线彻底卡死单人低倍率**：
     - 当以 3 人 = `1.00f` 为基准把单人设到 `0.38f` 时，若无人车、重装机甲或炮艇机构造函数里仍写着 `Mathf.Clamp(hpScale, 0.8f, 2.8f)`，单人系数会被静默卡死在 `0.80f`（只降了 20% 而非 62%！）。缩放基准下调时必须同步检查全部构造器与持久化恢复函数（含 `Bind` / `EnsurePostStartLoadoutAndStats`）的下限夹具并降至 `0.15f~0.20f` 以下，同时把脱战固定每秒回盾量改为 `_exoShieldMaxHp * k` 等比回复。
  4. **百分比软封顶 `TTK ≈ 1 / softPct` 与血量缩放耦合定律**：
     - 当防秒甲窗口以 `maxHp * softPct` 为阈值时，只把 `maxHp` 缩小为 `0.38×` 也会把 `softCap` 同比缩为 `0.38×`，导致高配玩家单人输出的满伤上限依然停在旧时长；在重设人数倍率阶梯时必须同步重调 `softPct / hardPct`，并在 `1P / 3P` 两种血量基准下分别验证多档 DPS 的严格单调性。
- **标准实现 (`ZedNemesis v0.7.7`)**：见 [`NemesisManager.cs`](../mods/ZedNemesis/src/NemesisManager.cs#L538-L604)、[`NemesisBossDirector.cs`](../mods/ZedNemesis/src/NemesisBossDirector.cs#L128-L134)、[`NemesisBossEntities.cs`](../mods/ZedNemesis/src/NemesisBossEntities.cs#L59-L65)、[`NemesisHumanUnit.cs`](../mods/ZedNemesis/src/NemesisHumanUnit.cs#L728-L780) 与 [`NemesisUnitController.cs`](../mods/ZedNemesis/src/NemesisUnitController.cs#L2026-L2047)。

### 15.169 [自定义载具检视界面 `VehicleInspectionPanel` 无痛替换 / 像素级多模块拾取] 复用原生结构防抢开关、精确缓存还原 `vehicleConditionUI` 子树及零 `EventTrigger` `byte[]` 像素拾取（`Assembly-CSharp.dll` Cecil + 实战实证 · `ZedTitanMech v2.2.0` · 2026-11-29）

- **底层机制与避坑要点**：
  1. **严禁另起弹窗覆盖或销毁 `VehicleInspectionPanel.vehicleConditionUI` 原版节点**：
     - 原版检视面板自带时间暂停控制（`pausedByPanelFlag`、`RestorePausedTimeScale`）、关闭电源按钮及热键管理，且同一局内玩家会在普通小汽车、房车与机甲间频繁切换打开同一全局实例 `VehicleInspectionPanel._instance`。若直接 `Destroy` `vehicleConditionUI` 下子节点或强改全局文本，切换回普通车时会永久丢帧丢图。
     - **标准解法**：挂钩 `VehicleInspectionPanel.OpenPanel(BasicVehicle)` 与 `RefreshDescriptionText()` Postfix（已核 `BINARY_HARMONY_TARGETS_CHECKED` 全绿无 ICF/RET6/JCC6 风险），加上每帧读 `_instance` 的 `TickUpdate()`；开启机甲时缓存顶栏标题 Text 与当帧处于 `activeSelf == true` 的 `vehicleConditionUI` 直接子物体到独立列表并 `SetActive(false)`，将自定义 `RawImage` + 底部 `DiagFooter` 作为同级铺满子对象激活；当切换到普通载具或关闭面板时立刻关闭机甲覆盖层、只复原缓存列表内的原生节点并还原标题原文本，且每次仅在布局向量差 `> 0.25f` 与状态指纹变动时重算 `sizeDelta` 与上传 `Texture2D`，避免每帧 UGUI Layout 重建掉帧。
  2. **零裁剪 UGUI 像素级部件悬停/点选与防 `ToolSelectPanel.OpenPanel` 双重注入**：
     - Unity 2023 IL2CPP 裁剪了 `EventTrigger` 与部分交互接口，在需要为非矩形异形结构（如机甲左右不规则武装、小型探照灯、双足/履带）做精确悬停与点击时，最轻量安全的做法是在光栅化画布时同步写入一块等大小 `byte[W * H]` 部件 ID 掩码，每帧通过 `RectTransformUtility.ScreenPointToLocalPointInRectangle` 映射到逻辑像素并支持 2px 舒适容差，既零额外 `RaycastTarget` 控件又可直接扫描掩码边界绘制 1px 悬停/选中像素外轮廓。
     - 点击部件复用 `ToolSelectPanel.instance.OpenPanel(ToolSelectData)`（传入宿主 `veh.gameObject` 使坐标定位正常）时，若插件已在 `ToolSelectPanel.OpenPanel` Prefix 为车辆统一注入过全局右键菜单，会造成部位菜单内重复杂乱项；须使用短生命周期静态旗标（`try { SuppressDefaultMechToolInjection = true; tsp.OpenPanel(tsd); } finally { SuppressDefaultMechToolInjection = false; }`）精准隔离。
  3. **UnityEngine.UI `Text` 换行枚举准确名称**：
     - `Text.verticalOverflow` 的枚举类型为 **`VerticalWrapMode`**（`VerticalWrapMode.Truncate` / `Overflow`），而非 `VerticalOverflow`。
- **标准实现 (`ZedTitanMech v2.2.0` Stage 2B-32)**：见 [`TitanInspectionPanelUI.cs`](../mods/ZedTitanMech/src/TitanInspectionPanelUI.cs)、[`ZedTitanMechPlugin.cs`](../mods/ZedTitanMech/src/ZedTitanMechPlugin.cs#L1023-L1118) 与 [`TitanMechManager.cs`](../mods/ZedTitanMech/src/TitanMechManager.cs#L33-L90)。

### 15.170 [零新增 `.tmesh` 动态提取 3D 车厢内饰覆层 / 双 Pass 遮挡与外漆隔离 / 软暂停期间原版电炉复用] 从 CPU 顶点提取内壁与地板平面、拓展舱 UV 跨缝对齐及电炉零宿主子控件生命周期隔离（`ZedRV v2.1.1` · 实证沉淀 · 2026-11-29）

- **底层机制与避坑要点**：
  1. **严禁将车内墙纸/地板纸塞进车身外漆大合集图集**：
     - 车身 1024×1024 外漆图集已经由外漆换色、痛车涂装与大灯高光共享，强行混用既分辨率不足又会因双面共享像素导致外墙痛车污染内壁。
     - **零磁盘新增资产解法**：在加载 `.tmesh` 时（`Rv3DMeshBuilder.BuildInteriorOverlayMeshesForBundle`），直接从 `NodeCpuData` 反算 BP 坐标（`MapPointUnityToBp`），结合**三角面几何法线与顶点平均法线同向过滤（点积 `> 0.90f`）+ 精确平面坐标容差（`<= 0.015m`）**动态抽出各墙面/地板内表面（天然保留已挖空的门窗洞口），沿 Unity 内法线微抬 **`+0.0035m`** 消除 Z-fighting；地板 UV 对重型左右拓展舱额外施加 **`slideShiftX = +0.92f / -0.92f`**，拓展伸出后地砖/拼花跨越主舱与侧舱接缝仍严丝合缝。
  2. **内饰独立材质门禁 & 双 Pass `WallSortEntry.OverlayMr` 联动**：
     - 将内壁/地板覆层子物体挂为对应原节点 `go.transform` 的直接子物体（自动跟随拓展舱滑移、折叠缩放与启停显隐），并在未选用墙纸/地板纸时 `SetActive(false)` 零开销。
     - **致命暗坑防护**：`Rv3DMeshRig.ApplySharedMaterial` 与 `EnsureMaterialsValid` 默认遍历 `AllRenderers` 统一赋车身漆/喷漆材质；若不把 `InteriorWallRenderers` 与 `InteriorFloorRenderers` 加入豁免名单，任何换色/喷漆都会瞬间把壁纸和地板覆盖成车身外漆！同时在 `Rv3DCabinController.RenderDualPass` 分拣前景/背景墙体时同步把激活的 `w.OverlayMr` 加入 `fgWalls` / `bgWalls`，否则玩家走动时会出现内墙壁纸穿帮或反向遮挡。
  3. **Unity 2023 IL2CPP `Material` 平铺缩放 API 实测真伪**：
     - 通过 `Mono.Cecil` 实测 `UnityEngine.CoreModule.dll`：`Material.set_mainTextureScale`、`Material.SetTextureScale`、`Material.SetVector`、`Texture.set_wrapMode`、`Texture.set_filterMode` 均为 `Native=True` 未被裁剪，而 **`Material.get_mainTextureScale` 与 `Material.GetTextureScale` 已被裁剪 (`Native=False`)** —— 严禁只读回查材质 `Scale`，只能写不可读，状态以持久化字段为准。
  4. **单人软暂停开启原版电炉双仓的公平推演 & `InventoryFillPickerTrigger` 复用污染**：
     - 玩家打开原版 `MultipleInventoryPanel` 打开自建电弧熔炉双仓时，单人模式下 `GameController.isSoftPaused == true` 会令 `inGameTime` 停滞；须在 `TickArcFurnace` 中按 `rawGameDt` 无值且 `softPaused && panelOpen` 分支，以 `realUnscaledDt / dayLengthFloat` 推进等效游戏日时长并按实际瓦数公平扣电，同时调用 `RefreshArcFurnaceLivePanels(true)` 实时刷新格子图标与标题。
     - 给原版 `MultipleInventoryPanel` 输入仓面板动态挂载的 `InventoryFillPickerTrigger` 在关闭或下次被输出仓复用同一 `InventoryPanel` 实例时依然残留在子节点上；必须在打开输出仓及关闭面板时主动禁用记录在 `_spawnedArcPickers` 中的自建触发器，防止输出仓误出现“自动填入”触发按钮。
- **标准实现 (`ZedRV v2.1.1`)**：见 [`RvInteriorSurfaces.cs`](../mods/ZedRV/src/RvInteriorSurfaces.cs)、[`Rv3DMeshBuilder.cs`](../mods/ZedRV/src/Rv3DMeshBuilder.cs#L1475-L1660)、[`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs#L2634-L2654)、[`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs#L3330-L3615) 与 [`Rv3DPaintStudio.cs`](../mods/ZedRV/src/Rv3DPaintStudio.cs)。

### 15.171 [`DescriptionTipPanel` 原版悬停浮窗复用与静态签名] `CloseIfTarget` 为静态方法 + 像素图零射线动态锚点精准呼出原版黑框完好度浮窗（`Assembly-CSharp.dll` Cecil + 实战实证 · `ZedTitanMech v2.2.0 Stage 2B-33` · 2026-11-29）

- **底层机制与避坑要点**：
  1. **`DescriptionTipPanel.CloseIfTarget(RectTransform)` 为 `public static` 方法**：
     - 经 `Mono.Cecil` 核实：`CloseIfTarget(RectTransform)` `IsStatic=True`，而 `ShowDescription(RectTransform, string, Vector2, bool)`、`RefreshTextIfTarget(RectTransform, string)`、`ClosePanel()` 均为实例方法。若写成 `DescriptionTipPanel._instance?.CloseIfTarget(rt)` 会触发 `CS0176` 编译失败；安全写法是关闭时仅检查静态实例字段避免触发懒加载，即 `if (DescriptionTipPanel._instance != null) DescriptionTipPanel.CloseIfTarget(rt);`。
  2. **无独立 `UI` 控件时的原版 `DescriptionTipPanel` 异形部件精准停靠方案**：
     - 当图形来自单张整图 `RawImage`（而非拆分按钮）时，可在 `RawImage` 下挂一个零 `Graphic` 的透明子 `RectTransform` (`PartTipAnchor`)；光栅化绘制时顺便收集每个部件 `DiagPart` 的画布包围盒 `(MinX, MinY, MaxX, MaxY)`，悬停某部件时将 `PartTipAnchor.anchorMin/anchorMax` 动态映射到该部件归一化矩形，再调用 `DescriptionTipPanel.instance.ShowDescription(_tipAnchorRt, "部件名称: ...\n部件完好度: ...%", new Vector2(-1f, 0f), false)`（文字变动用实例 `RefreshTextIfTarget`），即可让原版黑底浮窗精确贴靠在对应异形部件左侧且享受到原版自动 `ClampToScreen()`。
- **标准实现 (`ZedTitanMech v2.2.0` Stage 2B-33)**：见 [`TitanInspectionPanelUI.cs`](../mods/ZedTitanMech/src/TitanInspectionPanelUI.cs)。





### 15.172 [原版 `InventoryFillPicker` 点击选料触发机制 / 3D 痛车 `paint_mask` 误锁内饰与外挂 / 原地修补 `.tmesh` 防穿模零 UV 漂移 / `CommonOptionPanel` 单行防腰斩]（`Assembly-CSharp.dll` + `GameAssembly.dll` 反汇编实证 · `ZedRV v2.1.2` · 2026-11-29）

- **底层机制与避坑要点**：
  1. **复刻原版电熔炉“点击原料栏弹出【选择要放入的物品】选框”必须配置 `itemFeatureLimit`（`InventoryFillPicker.Supports` 反汇编实锤）**：
     - 反汇编 `MultipleInventoryPanel.CreateInventoryPanel (VA=0x181598800)` 与 `InventoryFillPicker.Supports (VA=0x1809C9200)`、`InventoryFillPickerTrigger.OnPointerClick (VA=0x1809C77B0)` 实证：原版在每次 `CreateInventoryPanel` 创建 `CommonInventoryPanel` 后会自动调用 `InventoryFillPicker.Supports(inv)`，仅当 **`inv != null && inv.itemFeatureLimit != null && inv.itemFeatureLimit.Count > 0 && !inv.rejectQuickTransfer`** 为真时才会挂接 `InventoryFillPickerTrigger`；且每次点击都会在 `OnPointerClick` 开头再次校验完全相同的三个条件，若缺失直接静默 `return`。
     - **标准做法**：仅手挂 `InventoryFillPickerTrigger` 无效！必须给原料仓 `InventoryData.itemFeatureLimit` 显式写入 `ItemFeatureType.Meltable` (`9`) 且置 `rejectQuickTransfer = false`（输出仓保持 `rejectQuickTransfer = true` 禁用触发器，并统一调用 `cp.ShowCollectAllButton()`）；同步设标准 **`10×4`** 尺寸并用 `ItemAttr.itemSize` 计算旧档最大占用右下角防止旧物品丢失。
  2. **3D 痛车图集多材料区误锁与 `TriCluster + AsSpan` 局部脏矩形加速**：
     - `rv_hd_baker.py` 生成的 `tex_paint_mask.png` 中，不仅车窗玻璃/轮胎/车灯被标为 `PAINT_CODE_PROTECTED = 0`，**车厢内壁 (`cabin_inner_wall`)、木地板 (`cabin_wood_floor`)、防撞杠、尖刺、装甲、百叶窗、护栏** 同样为 `code == 0`；此外重型内壁灰偏冷蓝 (`(96,102,110)`, `(b-r)/b ≈ 12.7%`)，不可仅靠 `b - r >= 10` 猜玻璃，而应**按节点角色分流 (`wheel_* / solar` 整节点锁 + `cab/roof/wall/door` 仅检验精确 `isLamp || ((b-r)*100 >= b*24 && g > r)` + 地板/外挂/炮塔 100% 放行)**，同时对 `code == 0` 的涂鸦开启纹理亮度保留调制 (`luma * 1.42f + 0.22f`) 以保留木纹与金属倒角质感。
     - 通过移植 `ZedTitanMech` 的 **双画布 (`_bodyCanvas` + `_turretCanvas`) + `BakedTri` / `32`-tri `TriCluster` 空间剪枝 + 悬停射线防抖 + `Copy-on-Write` 稀疏 Undo + `AsSpan().CopyTo()` 局部脏矩形行上传**，彻底消除高面数车身/炮塔 3D 涂装卡顿。
  3. **`.tmesh` 原地零 UV 漂移穿模修补与 `CommonOptionPanel` 单行长度规范**：
     - 若仅调整高模局部部件高度或轮径防止避震柱/轮胎穿出车厢地板，直接读取 `.tmesh` 二进制仅改顶点 XYZ（不改动法线/UV/图集，同步更新 `build_rv_hd_assets.py` 源参数与 `manifest.json` 轮半径），可保证老玩家已存的 1024×1024 自定义痛车涂装 **100% 像素级零偏移**；筛选避震顶点须同时限制 X/Y/Z 区间避免误伤车尾外部梯架。
     - 原版 `CommonOptionPanel` 每个选项行均为固定单行高，超过单行宽度后文本折行会导致首行被上边缘腰斩截断；选项标题与按钮文字须控制在单行安全宽度内，多材料清单须每行最多 2 项材料拆行展示。
- **标准实现 (`ZedRV v2.1.2`)**：见 [`Rv3DPaintStudio.cs`](../mods/ZedRV/src/Rv3DPaintStudio.cs)、[`Rv3DMeshBuilder.cs`](../mods/ZedRV/src/Rv3DMeshBuilder.cs)、[`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs)、[`Rv3DFurnitureManager.cs`](../mods/ZedRV/src/Rv3DFurnitureManager.cs)、[`RvFurnitureSystem.cs`](../mods/ZedRV/src/RvFurnitureSystem.cs) 与 `build_rv_hd_assets.py`。

### 15.173 [原版电熔炉 `20×10` 容器对标 / IMGUI `wordWrap` 切字陷阱 / 3D 墙纸置底＋透明涂装叠层三层架构与 `Material.SetOverrideTag` 裁剪踩坑]（`GameAssembly.dll` 反汇编 + `Mono.Cecil` 门禁实证 · `ZedRV v2.1.3` · 2026-11-29）

- **底层机制与避坑要点**：
  1. **原版电熔炉双仓统一读取 `20×10` 规格 (`TerrainObject_Production_ElectricFurnace`)**：
     - 反汇编 `TerrainObject_Production_ElectricFurnace.get_materialInventoryData (VA=0x1806AD090)` 与 `get_outputInventoryData (VA=0x1806AD350)` 实证：两者的 `InventoryData.set_inventorySize` 均从 `[rbx+1FCh]` 取同一尺寸配置，且实机双仓与背包界面对齐尺寸为 **`20 列 × 10 行`**。自研电熔炉应以 `(20, 10)` 作为最低下限并调用 `ComputeRequiredInvSize` 兼容老存档溢出物品，且容器 `inventoryTitleName` 应控制在简短字数内，防止碰撞右上角「全部拾取」「整理」「X」按钮。
  2. **IMGUI 固定行高混用 `wordWrap = true / false` 的双重文字截断陷阱**：
     - 固定单行高度（如 `20f~22f`）若配合 `wordWrap = true` 与 `TextAnchor.MiddleLeft`，一旦文本超过单行宽度折为两行，居中对齐会把首尾行各切掉半截；而需要换行的耗材清单若误用了 `wordWrap = false`（如 `_stGood`），当材料齐备变绿字时会直接冲出卡片右侧截断。
     - **标准做法**：将头部状态拆分为独立单行样式 `_stBodySingle`（`wordWrap = false, MiddleLeft`）并截短长物品名保留左右安全间距；可变长度耗材行统一使用 `wordWrap = true, UpperLeft` 配合 `style.CalcHeight(new GUIContent(txt), iw)` 动态撑高卡片。
  3. **「墙纸/地板纸置底 + 3D 涂装贴纸置顶」三层叠合架构 & `Material.SetOverrideTag` IL2CPP 裁剪坑**：
     - 为兼顾壁纸无损 `0.5×~6.0×` 平铺与玩家直接在壁纸/地板上自由彩绘贴纸：内壁/地板网格共分三层——底层为主车体网格，中层为抬高 **`+0.0035m`** 的世界米平滑平铺墙纸/地板层（不透明 `BaseUnlit`），顶层为抬高 **`+0.0068m`**（严格高于墙纸防 Z-fighting，远低于 3D 游标 `+0.025m`）的透明涂装叠层（直接保留原始车身图集 `cpu.Uvs` 坐标）。
     - 顶层透明材质优先 `Shader.Find("Sprites/Default")`，备选 URP Unlit 透明混合（`_Surface=1, _ZWrite=0, renderQueue=3000, _Cull=2`）；经 `Mono.Cecil` 实测 **Unity 2023 IL2CPP 已裁剪 `UnityEngine.Material::SetOverrideTag(string, string)` (`STRIPPED_UNITY_CALLS`)**，严禁调用！
     - 双层夹心渲染（`Rv3DCabinController.RenderDualPass`）中须将 `WallSortEntry.PaintOverlayMr` 与 `w.OverlayMr` 同步分拣进 `fgWalls` / `bgWalls`；仅在激活任意墙纸/地板时同步上传透明涂装贴图及 `AsSpan` 脏行。
- **标准实现 (`ZedRV v2.1.3`)**：见 [`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs)、[`RvHudAndUpgradeUI.cs`](../mods/ZedRV/src/RvHudAndUpgradeUI.cs)、[`Rv3DMeshBuilder.cs`](../mods/ZedRV/src/Rv3DMeshBuilder.cs)、[`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs) 与 [`Rv3DPaintStudio.cs`](../mods/ZedRV/src/Rv3DPaintStudio.cs)。

### 15.174 [`GameController` 与 UI 面板真实暂停检测成员 & `ZedIndustry` `PLATFORM_ARSENAL_CNC` 接管跳过坑]（`Mono.Cecil` + `ZedArsenal v2.0.0 Stage 2B` 实证 · 2026-11-29）

- **底层机制与避坑要点**：
  1. **`GameController` 与 UI 面板实有暂停/界面阻塞检查字段**：
     - 实测 `Assembly-CSharp.dll` 中不存在 `GameController.isGameOver`、`GameController.gamePaused`、`GameController.gameStopFlag` 与 `CharacterBackpackPanel`；
     - 在军械等热键控制器中判定暂停与界面遮挡，统一使用 **`gc.isSoftPaused || Time.timeScale <= 0.01f`**，并检查 `PlayerPanel.instance`、`WeaponModifyPanel.instance`、`BuildPanel.instance`、`ConstructionPanel.instance`、`CraftPanel.instance` 的 `.gameObject.activeInHierarchy` 与模组自绘 UI `.IsOpen` 属性。
  2. **`ZedIndustry\IndustryCrossoverBridge.cs` 对 `(CraftPlatform)90` (`PLATFORM_ARSENAL_CNC`) 的跳过陷阱**：
     - [`IndustryCrossoverBridge.cs`](../mods/ZedIndustry/src/IndustryCrossoverBridge.cs#L153-L173) 第 `154` 行在扫描并收编联动配方前会执行 `if (... || r.craftPlatform == IndustryCatalog.PLATFORM_ARSENAL_CNC) continue;`。如果 `ZedArsenal` 在创建新武器/新弹匣配方时直接硬填 `(CraftPlatform)90`，反而会被跳过、无法进入 `_arsenalCncOutputIds` 列表在 `889670 军工精密枪械数控工坊` 中显示；且该循环仅对 `attr.modGuid == "com.xiyue.zedzone.arsenal"` 或旧静态表生效。
     - **标准做法**：`ZedArsenal` 联动配方统一先挂接在常规 `CraftPlatform`（`advancedLathe` / `simpleLathe` / `workbench` / `ChemicalBench` / `reloader`），保证双模兜底与现有接管逻辑顺畅运行；待后续协调更新 `ZedIndustry` 时，再扩充其 `xiyue.arsenal.*` 识别规则统一收编全枪械进入 `889670`。
- **标准实现 (`ZedArsenal v2.0.0 Stage 2B`)**：见 [`ArsenalDynamicWeaponsV2Controller.cs`](../mods/ZedArsenal/src/ArsenalDynamicWeaponsV2Controller.cs) 与 [`ArsenalIndustryBridge.cs`](../mods/ZedArsenal/src/ArsenalIndustryBridge.cs)。

### 15.175 [多人联机木偶机甲与 `MsgVehicleSpawn` 空背包 / `VisualOnly` 远程动作 / `ItemAttr` 与 `TerrainObjectAttr` 本地化字段实证陷阱]（`Assembly-CSharp.dll` Cecil 审计 + `ZedTitanMech v2.3.0 Stage 2B-34` · 2026-11-29）

- **底层机制与避坑要点**：
  1. **`NetVehicleSync.OnClientReceiveSpawn` 下发 `MsgVehicleSpawn` 时 `vehicleData.inventoryData` 为空与木偶车 `rb.velocity` 抢占陷阱**：
     - 客户端收到原版 `MsgVehicleSpawn` 生成载具时，原生协议不会自动把模组写入载具货舱物品列表序列化字符串带过去；若机械体只靠扫描 `vehicleData.inventoryData` 读配装，客机端会全退回默认制式机甲，必须新增 `EnsureMechAttached(veh, overrideLoadout)` 与静默 `NetChatSync` (`__ZEDTITAN__:`) 协议直接注入完整 5 部位构型、主题、血量与燃料。
     - 客机上由远程玩家驾驶的载具由原生 `NetVehicleSync.DrivePuppetVehicle` 驱动位移：本地物理步进必须检测 `IsRemoteSeatedDriver` 并跳过 `rb.velocity` 覆写、燃油消耗与纳米自修；开火/震踏/酸池/蜂群必须走 `VisualOnly` 分支只播 3D 表现与拟音而不触发二次 `ApplyHostileAoEDamage` 或噪声警报；同时自定义 3D 涂装 PNG 超过 `120KB` 须在内存重采样压至 `512×512` 并每帧限发 `2` 片分块防卡顿，且本地角色编号回退设为 `-1`（避免撞原版有效编号 `0`）。
  2. **`NetChatSync` 静默传输三点联防 & 客机龙门架握手**：
     - 借用 `NetChatSync` 发送前缀为 `__ZEDTITAN__:` 的同步帧时，必须同时 Patch `NetChatSync.Append(int, string, string)`、`ShowSpeechBubble(int, string)` 与 `OnHostReceive(MsgChat, NetPeer)` 吞掉系统聊天与头顶气泡，且避免用易冲突的本地文件名或聊天显示字符，协议用 `~` 分隔；客机龙门架从零总装与整机拆解须通过 `ASMREQ`/`DISREQ` 6.5s 事务向房主申请权威扣物、生成与退料，客户端界面在 `IsClientOnly()` 下不可把 `AssembleNewMechOnFactory` 返回 `null` 误报为失败。
  3. **`ItemAttr` / `TerrainObjectAttr` 运行时三语本地化与静态提示词漏翻陷阱**：
     - 经 Cecil 实测 `ItemAttr` **不存在 `chineseName` 字段**（应写 `itemName` / `itemName_Runtime` / `modLocaleName` / `ItemName` 与 `itemDescription_WithLanguage` / `modLocaleDescription`，切语言后调用 `InvalidateDescriptionCache()`），而 `TerrainObjectAttr` 仅含 `chineseName`、`englishName`、`chineseDescription`（**不存在 `englishDescription` 字段**！）。
     - `LanguageRegistry.IsCurrentChinese()` 为权威中文语言入口，切换语言时需同步重置动态 HUD 缓存标签与检视面板缓存（防止把中文化缓存文本覆盖回检视标题），并用全仓 UTF-8 正则校验 `ExactToastMapEn` 确保所有静态及带数值插值的弹出提示零漏翻。
- **标准实现 (`ZedTitanMech v2.3.0` Stage 2B-34)**：见 [`TitanNetSync.cs`](../mods/ZedTitanMech/src/TitanNetSync.cs)、[`TitanL10n.cs`](../mods/ZedTitanMech/src/TitanL10n.cs)、[`ZedTitanMechPlugin.cs`](../mods/ZedTitanMech/src/ZedTitanMechPlugin.cs) 与 [`TitanFactoryUI.cs`](../mods/ZedTitanMech/src/TitanFactoryUI.cs)。

### 15.176 [联机自定义 3D 痛车/壁纸全量同步：`NetChatSync` `0xC8` (200 字符) 截断硬红线、内容指纹差分补拉 & `ImageConversion.EncodeToJPG` 未裁剪实证]（`GameAssembly.dll` 反汇编 + `ZedTitanMech` 对照审计 + `ZedRV v2.1.4` 实证 · 2026-11-29）

- **底层机制与避坑要点**：
  1. **`NetChatSync.SendChat` (`0x180C506C0`) 与 `NetChatSync.OnHostReceive` (`0x180C50310`) 仍强制 200 字符 (`0xC8`) `Substring` 截断（同 `15.22`）**：
     - 对最新 `GameAssembly.dll` 重跑 `LibCpp2IL + Iced` 反汇编实证：`SendChat` 在 `0x180C50811/0x180C5081F/0x180C50828`、`OnHostReceive` 在 `0x180C5044F/0x180C50460/0x180C50469` 均执行 `cmp dword [rax+10h], 0C8h` $\rightarrow$ `mov r8d, 0C8h` $\rightarrow$ `call String.Substring`，发送端自身无发包频率冷却限流，而 `OnClientReceive` (`0x180C50050`) 直接转发到 `NetChatSync.Append` 不做截断；
     - **对机甲 `ZedTitanMech/TitanNetSync.cs` 的审计隐患记录**：机甲模块定义了 `PaintChunkChars = 420`（叠加包头整条超 470 字符），会直接撞上 200 字符硬截断导致联机传痛车残包丢包；且机甲 `ClientRequestCustomPaintIfMissing` 仅按 `File.Exists(path)` 判缺与 `PaintUid` 未随改绘刷新，无法感知同一台机甲原地重绘后的新版 PNG（房车新实现必须彻底规避这两个隐患）。
  2. **防截断安全分片 + FNV-1a 32 位内容指纹差分同步方案（`ZedRV v2.1.4`）**：
     - 独立静默通道 `__ZEDRV_P__:`（同时拦截 `NetChatSync.Append` / `ShowSpeechBubble` / `OnHostReceive`），先用最坏 4 位数片号估算包头总长后动态计算 `maxSlice`，在数学上强制每条信令（含前缀）**严格 `<= 192` 字符**，每帧平滑发送最多 `5` 片；
     - 用 `M` 轻量元数据帧汇总「底色漆 + 写实光影 + 墙纸/地板预设(`@preset`)/平铺倍率 + 4 槽（`0=车身/内饰/外挂3D痛车`, `1=车顶机枪塔涂装`, `2=自定义导入墙纸`, `3=自定义导入地板`）8 位 FNV-1a 32 位十六进制内容指纹 `h0..h3`（`"0"` 代表空）」。端上仅对本地指纹与远端不一致且 2 秒内无活跃入站分片的槽位通过 `G~origin~uid~mask` 精确补拉；
     - 压缩字节一次定型避免接力端二次压缩导致指纹漂移；对带透明通道的痛车/炮塔 PNG 保真传输（超过 `120KB`/`195KB` 时降采样至 `512`/`384` PNG），对不透明的自定义墙纸/地板贴图利用 IL2CPP 已实证未裁剪的 **`ImageConversion.EncodeToJPG`（`VA=0x18388B160`, 2 参数重载，Q=82）** 缩减为 256px JPG，接收端落盘为 `net_<hash8>.png` 实现跨重连直接复用指纹；客机修改上传至房主时，房主本地应用同时保持源客机 `originId` 透传全服其余客机。
- **标准实现 (`ZedRV v2.1.4`)**：见 [`RvPaintNetSync.cs`](../mods/ZedRV/src/RvPaintNetSync.cs)、[`RvInteriorSurfaces.cs`](../mods/ZedRV/src/RvInteriorSurfaces.cs)、[`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs)、[`Rv3DPaintStudio.cs`](../mods/ZedRV/src/Rv3DPaintStudio.cs)、[`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs)、[`RvManager.cs`](../mods/ZedRV/src/RvManager.cs) 与 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs)。

### 15.177 [模块化机甲全协议严守 `NetChatSync` `<=192` 字符（含拆离满 16 箱弹药 `AR` 与短码构型 `M/U/DISOK`）& 5 槽 FNV-1a 内容指纹差分改图/清图同步闭环]（`ZedTitanMech v2.3.1 Stage 2B-35` · 2026-11-29）

- **底层机制与避坑要点**：
  1. **模块化载具不可直传本地存档长串 `SerializeInventoryId` 进聊天联机频道**：
     - 接续 `15.176` 对 `NetChatSync.SendChat` / `OnHostReceive` 200 字符（`0xC8`）截断实证：对于带多部位与大弹药仓的模块化机甲，不仅自定义 PNG 分片（旧 `420` 字符）会超限，若在 `M`/`U`/`DISOK` 协议里直接携带本地持久化长串（5 部位完整字符 ID + 至多 16 箱弹药），单条亦达 `250~620` 字符并会在 200 字符处被原版静默截断，导致满弹构型与整机拆解彻底失效。
     - **标准做法**：本地存档仍保留原格式 `SerializeInventoryId` 不变；所有联机通道改用紧凑短码——17 部件映射 2 位短码 `t0..c2`、4 弹药映射 `0..3`、10 主题映射下标 `0..9`、弹药仓拆分为独立 `AR` 消息；并让 `ApplyNetFullState` 接收 `updateAmmoRack: false` 时显式保留既有 `AmmoRack` 避免 `M`/`U` 包误清空弹仓；全协议 13 种报文经最坏极限校验全部严格 `<= 192` 字符（实测最高 `DISOK=171`），并在 `SendChatPacket` 设 `> 198` 告警拒发门禁。
  2. **5 槽内容指纹差分（原地改图覆盖 & 单槽清空擦除）**：
     - 仅靠 `File.Exists(paintUid, partId)` 判定无法感知原地重绘或单槽擦除；必须引入 32 位 FNV-1a 内容指纹 `ComputeHash8`（空层为 `"0"`）+ `(SourceSig, Hash8, WireBytes)` 缓存 + 二级降采样（`>120KB` 压 512px、`>195KB` 压 384px 且收发双端对已缩放图不再重复编码，保障字节级哈希一致）。
     - 打开 `Titan3DPaintStudio` 调用 `CapturePaintSnapshotBeforeEdit` 按 `mech.Pointer` 记录编辑前 `PaintUid` 与 5 槽指纹，保存时触发 `BroadcastPaintAfterLocalEdit` 仅向变化槽位发起 `PC` 增量推流或 `tot=0` 清空指令；接收端收到 `PM` 时当 `hash == "0"` 立即删盘擦除旧层，当本地指纹不符且 2 秒内无新传输到达则在 `0.45s` 后通过 `PG` 按 5-bit 掩码合并补拉。
- **标准实现 (`ZedTitanMech v2.3.1` Stage 2B-35)**：见 [`TitanNetSync.cs`](../mods/ZedTitanMech/src/TitanNetSync.cs)、[`TitanMechAttachment.cs`](../mods/ZedTitanMech/src/TitanMechAttachment.cs#L7893-L8045) 与 [`Titan3DPaintStudio.cs`](../mods/ZedTitanMech/src/Titan3DPaintStudio.cs#L369-L420)。

### 15.178 [`ZedZone.Net` 7 车道拥塞边界、零前置独立二进制专线 (`NetCodec.s_handlers` + Channel 4) 与本机双开认证机制]（`GameAssembly.dll` + `LiteNetLib.dll` 反汇编实证 · `ZedDevToolkit v1.1.0` · 2026-11-29）

- **底层机制与避坑要点**：
  1. **`NetChatSync` 与核心玩法共挤 `0` 号可靠有序车道 (`ChannelDefault`)**：
     - `NetworkManager.StartHost` (`VA=0x180E31A40`) 为 `LiteNetLib.NetManager` 配置了 `ChannelsCount = 7`（`0=Default`, `1=PlayerState`, `2=MonsterState`, `3=VehicleState`, `4=ChannelModTransfer`, `5=ChannelChunkData`, `6=ChannelHordeState`）与 `DisconnectTimeout = 0x3A98`（`15,000 ms`），`LiteNetLib.ReliableChannel` 默认滑动窗口 `DefaultWindowSize = 64`。
     - `NetChatSync.SendChat` 与 `OnHostReceive` 均走 `DeliveryMethod.ReliableOrdered` (`2`)、默认通道 `0`；且不仅单条聊天会在 200 字符 (`0xC8`) 处硬截断，高并发分片发送还会挤占 0 号通道的 `64` 格可靠滑动窗口，在官方房间码中继（`NetModSession.RelayBytesPerSec = 262144`，约 `256 KB/s`）或弱网下直接拖慢开箱、拾取、攻击与建造响应。
  2. **零前置独立二进制专线（直接注册 `NetCodec.s_handlers`，走 `ChannelModTransfer = 4`）**：
     - `NetCodec.Dispatch` (`VA=0x180C55970`) 先读 2 字节 `ushort msgId`：若 `msgId >= 100` 且不在原版非世界消息豁免表（`160`, `180`, `182~186`, `277~279`, `318`），则再读 1 字节 `worldGeneration` 并校验 `NetworkManager.worldMessagesAllowed && gen == (byte)NetworkManager.worldGeneration`；随后查表 `NetCodec.s_handlers[msgId]` 并回调 `(NetPeer, MemoryStream)`，**遇到未注册 `msgId` 且未命中 `s_loggedErrorIds` 时静默忽略（原版不会因此踢出或崩端）**。
     - 各模组只需内置轻量 `ZedDirectNet` 静态类即可独立运行、无需公共前置：将静态字段长期保活的 `Il2CppSystem.Action<NetPeer, Il2CppSystem.IO.MemoryStream>` 写入 `NetCodec.s_handlers[MOD_MSG_ID]`，每帧及发包前幂等检查补注（防原版 `ClearHandlers()` 清空），发包按 `NetCodec.IsWorldMessage(msgId)` 写入 `2B msgId + (1B worldGen)` 后通过 `NetPeer.Send(..., channel: 4, DeliveryMethod.ReliableOrdered)` 直发，从而彻底免除 200 字符截断、省去 Base64 膨胀与聊天框污染并绕开 0 号主车道。
     - **全球唯一专属 `msgId` 预留号段 (`57600 ~ 58000`)**：`57601=AETerminal`, `57602=ZedRV`, `57603=ZedTitanMech`, `57604=ZedNemesis`, `57605=ZedIndustry`, `57606=ZedArsenal`, `57855=ZedDevToolkit`。
  3. **`SendEcho` 仅限客机 & `HostBeginGuestAuth` 本机同号双开实证 & `boot.config` 单例锁与单开真实 UDP 回环虚拟队友**：
     - `NetworkManager.SendEcho` (`VA=0x180E30990`) 首部硬检查 `mode == Client (2) && clientState == Joined (3)`，房主调用直接返回；因此双向探针需另行发送轻量 0 号通道校验帧以同时覆盖房主视角延迟测量。
     - `NetworkManager.HostBeginGuestAuth` (`VA=0x180E298F0`) 在检测到客机 `claimedSteamId == localSteamId` 或 `steamId == 0UL` 时直接跳转走 `Verdict.Unverifiable (3)` 放行入座而不踢人；配合进程级环境变量 `SteamAppId=1211600`（绕过 `SteamManager.Awake` 内 `SteamAPI.RestartAppIfNecessary(1211600)` 重定向）与 `-screen-fullscreen 0` 本可支持认证放行，**但游戏本体 `ZEDZONE_Data\boot.config` 第 5 行内置 Unity 原生单实例开关 `single-instance=`，因此不改游戏本体文件直接双开时第 2 个窗口必弹窗 `Fatal error: Another instance is already running`**。
     - **零入侵单开真联机压测标准解法 (`DevLoopbackBot`)**：遵循不擅自修改游戏原生文件原则，单开 1 个房主窗口并在模组内创建 `new LiteNetLib.EventBasedNetListener()`，注意在 `BepInEx\interop\LiteNetLib.dll` 中它未声明托管 `INetEventListener` 接口，**传给 `new LiteNetLib.NetManager(INetEventListener, PacketLayerBase)` 前必须显式调用 `listener.Cast<INetEventListener>()`**（且所有连接/收包委托均需同时持有托管与 Il2Cpp 实例字段引用防 GC）。配置 `ChannelsCount = 7`、`Connect("127.0.0.1", hostPort, connKey)`，连接成功后发送 `MsgHello` (`steamId = 0UL`) 并**不发 `MsgPlayerJoinWorld`**，即可在不污染存档/不生成假人实体前提下走完真实本机 7 通道 UDP Socket 握手、滑动窗口排队、`NetSim` 模拟弱网与 1~3 名虚拟队友并发回执。
     - **IL2CPP 委托参数坑 (`DisconnectInfo` non-blittable struct)**：`Il2CppInterop.Runtime.DelegateSupport.ConvertDelegate` 严格禁止转换参数基类为 `Il2CppSystem.ValueType` 的非 blittable 结构体参数；实测直接绑定 `EventBasedNetListener.OnPeerDisconnected(NetPeer, DisconnectInfo)` 会抛 `Delegate has parameter of type LiteNetLib.DisconnectInfo (non-blittable struct) which is not supported`。**唯一安全做法**是只订阅 `PeerConnectedEvent` 与 `NetworkReceiveEvent`（其参数均为引用类型、`byte` 与 `enum`），断线检测改为在主循环轮询 `NetPeer.ConnectionState`（`Disconnected` / `ShutdownRequested`）。
     - **房主 Mod 同步超时与房间密码坑 (`ModSyncTimeout` / `BadPassword`)**：当房主启用 Mod（`NetModSession.SessionHasMods == true`）时，`NetModSession.HostCheckSyncTimeouts` 会踢出未回复 `MsgModSyncReady (186)` 的客机（`NetKickReason.ModSyncTimeout = 7`），因此虚拟队友收到 `MsgWelcome (2)` 或 `MsgModManifest (182)` 后须回发带 `NetModSession.instance?.hostModSetHash` 的 `MsgModSyncReady`；若房间设有密码，发送 `MsgHello` 时 `roomPasswordHash` 须带入 `NetCoordClient.instance?.hostRoomPasswordHash` 以免触发 `BadPassword (15)`。
     - **Windows 中文批处理坑**：含 UTF-8 中文且以 LF 换行的 `.bat` 会被中文版 `cmd.exe` (CP936/GBK) 按字节错行执行而报 `'...' 不是内部或外部命令`；应采用纯 ASCII + CRLF 的 `.bat` 外壳转调带 UTF-8 BOM + CRLF 的 `.ps1` 脚本。
  4. **4 人满房真实 UDP 回环实机压测实证（`net_stress_20261130_001833.txt` / `net_stress_20261130_001910.txt`）**：
     - 房主 + 3 名本机真实 UDP 回环虚拟队友（`BepInEx\LogOutput.log` 零报错零踢人）：
     - **单包边界对比**：旧聊天 `190` 字通（RTT `25ms`），`220` 字触发 `NetChatSync` 200 字符硬截断；4 号专线单包 `4096B` 无损通（RTT `25ms`），单包有效载荷超旧聊天 20 倍；
     - **150KB 痛车广播给 3 名队友**：旧聊天需发 `1403 条 × 3 = 4209 条`、耗时 `4.68s`、Ch0 积压 `4`、Ch0 RTT `32ms`、最低 FPS **`29`**；4 号专线仅 `38 包 × 3 = 114 包`（包数降 **`97.3%`**）、耗时 **`0.36s`**（快 **`13` 倍**）、Ch0 积压 **`0`**、Ch0 RTT `24ms`、最低 FPS **`92`**；
     - **阶梯极限摸底与公网黄金配额红线**：4 人满房本机绿灯上限 `25 包/秒`（`~298.2 KB/s`，FPS `53.8~57.0`，Ch0 RTT `31ms`）；推满至 `300 包/秒`（`3,608.9 KB/s ≈ 3.5 MB/s`）仍 `Ch0 积压 = 0`、Ch0 RTT `34ms`、0 损坏零断线（FPS 降至 14~19 系同进程兼跑 3 名虚拟队友所致）。结合官方房间码中继 `NetModSession.RelayBytesPerSec = 262144`（`256 KB/s`），正式确立公网黄金流控红线为 **`120 ~ 160 KB/s`**（单包 `4096B`、`0.04s` 节拍 `<= 25 包/秒`）。
- **标准实现 (`ZedDevToolkit v1.1.0`)**：见 [`ZedDirectNet.cs`](../mods/ZedDevToolkit/src/ZedDirectNet.cs)、[`DevLoopbackBot.cs`](../mods/ZedDevToolkit/src/DevLoopbackBot.cs)、[`DevNetStressTester.cs`](../mods/ZedDevToolkit/src/DevNetStressTester.cs)、[`DevToolkitPanelUI.cs`](../mods/ZedDevToolkit/src/DevToolkitPanelUI.cs) 与 `双击_本机双开窗口联机测试.bat`。

### 15.179 [全家桶全量废除 `NetChatSync` 改走零前置 4 号独立二进制专线 (`57601/57602/57603`) 落地规范、防回环/重入规则与手写白名单脚本 IL2CPP 依赖坑]（`AETerminal v2.1.1` / `ZedRV v2.1.5` / `ZedTitanMech v2.3.2` · 2026-11-30）

- **永久架构铁律与全局专属 `MSG_ID` 号段表 (`57600 ~ 58000`)**：
  - 凡《隔离区》任何现有或后续新建模组的联机协议，**永久禁用 `NetChatSync.SendChat` / `OnHostReceive` / `ShowSpeechBubble` 传输模组数据**（唯一豁免：像 [`ZedCloudWorld\CloudWorldManager.cs`](../mods/ZedCloudWorld/src/CloudWorldManager.cs#L1357) 那样仅在玩家聊天框显示人类可读交棒公告的场景）。
  - 所有模组一律在各自源码内嵌入零前置独立静态 `*DirectNet.cs`（不跨模组引用前置 DLL），统一向 `NetCodec.s_handlers[MOD_MSG_ID]` 注册并走 `ChannelModTransfer = 4` (`DeliveryMethod.ReliableOrdered`)：
    - `57601` = `AETerminal` (`v2.1.1`)
    - `57602` = `ZedRV` (`v2.1.5`)
    - `57603` = `ZedTitanMech` (`v2.3.2`)
    - `57604` = `ZedNemesis`（预留）
    - `57605` = `ZedIndustry` (`v1.1.0`)
    - `57606` = `ZedArsenal`（预留）
    - `57855` = `ZedDevToolkit` (`v1.1.0` 压测调试专线)
- **四大工程避坑要点**：
  1. **大载荷切片与公网中继节拍**：原生二进制大贴图（如痛车、机甲 5 槽涂装）走 `4096B/片 + 0.04s` 节拍（约 `100 KB/s` 为官方 `256 KB/s` 中继留足双向余量）；大文本快照/箱单/蓝图（如 `AETerminal` `BSNAP`/光纤/空投分片）走 `3600~3800 字符/片 + 0.04s` 节拍。
  2. **房主中继精准防回环与应答例外**：房主中继客机状态变更（如 `BOXT/VEHT/SQMODE/BOXFLTC/BOXFLTI/ME_DRV_DEL`、`U/AR/PM/POSE/ACT`、家具/炮塔/涂装广播）时**必须传入 `except: CurrentRxPeer`**，避免回传发起客机触发状态震荡或覆盖；但对需要回复请求者本身的应答帧（如 `SYNC_REQ`, `TAKE_REJ`, `BSNAP`, `ASMOK/FAIL`, `DISOK/FAIL`, `ME_SYNC` 等）**严禁排除 `CurrentRxPeer`**。
  3. **收包缓冲区防重入踩踏 (`byte[]` 独立拷贝)**：反序列化原生二进制帧（如 `FRAME_BIN`）向业务层派发前，**必须拷贝出独立的 `byte[]` 切片**，严禁直接把复用的静态临时缓冲 `_rxManagedScratch` 透传给回调，以防回调内即时回复/重入收包覆写原始字节。
  4. **手写 Interop 白名单构建脚本依赖坑（`build_titan_mech.ps1` 实证）**：不同于自动遍历 `BepInEx\interop\*.dll` 的构建脚本（如 `build_aeterminal.ps1`、`build_zed_rv.ps1`），采用手写 `$interopName` 白名单数组的新建/独立模组构建脚本一旦引入 `LiteNetLib.NetPeer`，**必须同时补入 `"LiteNetLib.dll"` 与 `"Il2CppSystem.dll"`**——因为 `NetPeer` 成员签名关联了 `Il2CppSystem.Net.IPEndPoint`，漏掉任意一个都会在 Roslyn 编译期报 `CS0246` / `CS0012`。
- **标准实现**：见 [`AETerminalDirectNet.cs`](../mods/AETerminal/src/AETerminalDirectNet.cs)、[`ZedRvDirectNet.cs`](../mods/ZedRV/src/ZedRvDirectNet.cs)、[`TitanDirectNet.cs`](../mods/ZedTitanMech/src/TitanDirectNet.cs) 与 [`ZedIndustryDirectNet.cs`](../mods/ZedIndustry/src/ZedIndustryDirectNet.cs)。

### 15.180 [`MapPanel` 无 `_instance` 需走 `PDAPanel._instance`、`ShortcutPanel._instance` 顶边动态避让及 `BuildInfoPanel` 免费建造前置补料法]（`ZedIndustry v1.0.28` / `ZedDevToolkit` · 2026-11-30）

1. **`MapPanel` 无 `_instance` 静态字段（编译期 `CS0117`）**：大地图面板 `MapPanel` 挂载在 PDA 面板内容区（`pda.pdaContentPanel.TryCast<MapPanel>()`），不存在全局静态 `MapPanel._instance`。所有需要判断大地图/PDA 是否打开（如 HUD 自动避让或工具屏蔽）的代码，一律读取安全字段 **`PDAPanel._instance`**（严禁 `.instance` 懒加载触发实例化）。
2. **双排快捷栏/武器槽 HUD 避让需按实测顶边 + 分辨率保底**：原版底部快捷栏（`ShortcutPanel._instance`）包含快捷数字栏及两层武器/道具延伸条，不同 UI 缩放下高度可超固定 `98px`。自定义底部 HUD（如工业配置扳手条、雷达样本舱助手条）应安全读取 `ShortcutPanel._instance` 下处于激活状态且符合底部尺寸阈值的子 `RectTransform` 顶边，并与至少 `19%` 屏高 / `204px` 保底区间取更靠上的 `guiY`。
3. **免费建造 (`FreeBuild`) 对 `BuildInfoPanel` 必须前置补料，模组自建消耗入口亦须联动反射桥**：
   - 原版地面蓝图建造面板 `BuildInfoPanel.StartBuild` 内部先校验玩家背包材料再推进建程；仅挂载 `StartBuild` **Postfix** 会导致无料时第一下按 `[F]` 直接被原版缺料检查拦住。应改挂 `BuildInfoPanel.StartBuild` **Prefix** 与 `BuildInfoPanel.OpenPanel` **Postfix**（带防重入布尔护栏并刷新 UI），在打开蓝图与起建前即先填满 `buildSequenceData.inputItemList`。
   - 此外，`ZedIndustry` 等模组绕过原版 `ConstructionPanel` / `CraftPanel` 自建的扣料入口（手拉管网 `CommitDragLine`、机器芯片 `+插`、CNC 精密工坊、割胶器挂装、采矿雷管安放）须通过零硬依赖反射探针（`ZedIndustryDevBridge.IsDevFreeBuildEnabled()`）读取 `ZedDevToolkit.DevCheatState.FreeBuild || InstantBuild` 同步放行免料。

### 15.181 [`VehicleHeadLight` 原版真实光强 (`0.25f`) 暨 `RefreshHeadLightDisplay` 复活宿主车灯、3D-to-2D 建筑世界 Quad 夜间受光及检视面板 `ButtonsPanel` 极简复刻]（`resources.assets` + `GameAssembly.dll` 反汇编实证 · `ZedTitanMech` Stage 2B-37 · 2026-11-30）

- **实机现象与底层溯源**：
  1. **机甲开胸灯过亮 / 像开两次灯**：
     - 读取 `ZEDZONE_Data\resources.assets` 中原版 `VehicleHeadLight` (`path_id=51481`) 序列化字段实证：原版汽车单灯真实基础亮度为 **`m_Intensity = 0.25f`**（左右双灯叠加正好 `0.50f`），而非此前误设的 `Mathf.Max(..., 0.85f) / 0.95f`；同时原版 `BasicVehicle.ApplyLayerVisibility`、`OnEnterScreen`、`StartEngine` 与 `NetVehicleSync` 会多处直接调用 `BasicVehicle.RefreshHeadLightDisplay()`（`VA=0x180B85020, ICF=1`, 前 6 字节全安全），仅挂 `OpenHeadLight` / `CloseHeadLight` Prefix 会漏过这些路径，导致宿主汽车自带两盏 `Light2D` 被重新激活与模组自建胸灯叠加成四灯强光。
     - **标准解法**：挂 `[HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.RefreshHeadLightDisplay))]` Prefix 拦截并返回 `false`，配合 `SuppressHostVehicleHeadlights()`（兼顾 `.enabled = false` 与 `.gameObject.SetActive(false)`），并将单灯基准光强回归原版 `0.25f`（钳制 `0.20f..0.35f`）、光锥略敛为 `InnerAngle=60° / OuterAngle=116° / Falloff=0.55f`。
  2. **3D-to-2D 离线建筑世界 Quad 夜间不随暗**：
     - `MeshRenderer` 载入离屏 `RenderTexture` 时若使用 `Sprites/Default`，在夜晚与无光室内会 100% 自发光惨白；必须切换到 `Universal Render Pipeline/2D/Sprite-Lit-Default`（并过滤无 `CircleTransparencyHole` 的原生 `"Lit"` 材质作兜底），同时在自建 `Quad Mesh` 补齐 `normals = Vector3.back` 与 `colors = Color.white`（避免 Unity 2023 IL2CPP 裁剪的 `SetNormals`/`SetColors`）并显式写入材质 `_Color` / `_BaseColor` / `_RendererColor`（因 `MeshRenderer` 不会像 `SpriteRenderer` 自动填充 `PerRendererData`），离屏相机上的 3D 模型本身仍保留 `URP/Unlit` 以免重复压暗。
  3. **载具检视面板点击部件弹出大菜单被 `AETerminal` 注入车辆条目**：
     - 反汇编 `VehiclePartConditionUI.ShowVehiclePartOptions`（`VA=0x180B6D930`）证实：原版点击车辆检视界面各部位按钮并非打开大弹窗 `ToolSelectPanel`，而是实例化 `Resources.Load<GameObject>("UI/DefaultButton")` 并调用 `ButtonsPanel.instance.ShowButtons(RectTransform anchor, List<Button> list)`。若模组为图方便传入 `veh.gameObject` 打开 `ToolSelectPanel.OpenPanel`，会直接命中 [`AETerminalPlugin.cs`](../mods/AETerminal/src/AETerminalPlugin.cs#L365) 等模组对车辆目标挂载的 `[智能仓储]` 等多选菜单，既违和又串扰。
     - **标准解法**：仿照原版直调 `Resources.Load<GameObject>("UI/DefaultButton")`（附纯 UGUI 兜底）+ `ButtonsPanel.instance.ShowButtons(_tipAnchorRt, btnList)`，并把回调委托缓存在静态列表防 IL2CPP GC 回收；在弹窗开启及关闭后 1~2 帧锁防点穿。
- **标准实现 (`ZedTitanMech` Stage 2B-37)**：见 [`TitanFactoryManager.cs`](../mods/ZedTitanMech/src/TitanFactoryManager.cs)、[`TitanMechAttachment.cs`](../mods/ZedTitanMech/src/TitanMechAttachment.cs)、[`ZedTitanMechPlugin.cs`](../mods/ZedTitanMech/src/ZedTitanMechPlugin.cs) 与 [`TitanInspectionPanelUI.cs`](../mods/ZedTitanMech/src/TitanInspectionPanelUI.cs)。

### 15.182 [联机 `BasicVehicle.OnPlayerEnterRange` 占用 `slaughterInteractKey` (`[Z]`) 抢占模组自建交互键（如车门开关）]（`GameAssembly.dll` 反汇编 + `ZedRV v2.1.6` 实证 · 2026-11-30）

- **现象与底层真相**：
  - 单机模式下载具无「乘坐（乘客座）」交互项，模组在车辆 `InteractObjectData.interactDataList` 注入 `GameConfigs.slaughterInteractKey`（默认 `[Z]`）打开 3D 车门可正常触发。
  - 进入多人联机后，原版 `BasicVehicle.OnPlayerEnterRange`（`0x180B83900`）会在载具交互列表前部插入以 `GameConfigs.slaughterInteractKey` 绑定的 `PlayerRequestPassengerSeat`（乘坐乘客座）；当模组同列表后部再追加同键项时，玩家靠近车门按 `[Z]` 会优先命中前排原版「乘坐」，导致主机直接被传进驾驶/乘客座而无法开关 3D 车门。
- **标准解法 (`ZedRV v2.1.6`)**：
  - 扫描 `InteractObjectData.interactDataList` 时，若发现匹配 `GameConfigs.slaughterInteractKey` 的非模组原版乘客座条目，将其 `interactButtonName` 重绑为独立按键常量（如 `RV_PASSENGER_SEAT_BUTTON_NAME = "ZedRV_PassengerSeat"`），并通过 `GameInputManager`（`GetButtonDown`/`GetButton`/`GetButtonUp`/`GetButtonKeycodeName` 等 6 处入口）映射至 **`[V]`**，彻底让出 `[Z]` 键专供开关 3D 车门。
- **标准实现**：见 [`RvManager.cs`](../mods/ZedRV/src/RvManager.cs#L550-L585) 与 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs)。

### 15.183 [联机 3D 车门与拓展舱双向抽搐三重根因：0.40s 巡检覆写旧快照、0.10s 位移心跳夹带开关态与锁同步覆盖/缺少中继防回环]（`ZedRV v2.1.6` · 2026-11-30）

- **三重故障根因**：
  1. **定时巡检拿旧身份快照覆写已附着载具**：客机每 `0.40s` 的 `ScanAndAttachLiveRvs -> TryAttachClientReplicaByNetId` 未区分「刚收到新鲜 `MAP|` 包」与「例行巡检」，在已附着载体上反复用首次入场缓存的 `NetRvIdentity.DoorOpen / SlideOut` 覆写本地最新状态。
  2. **`0.10s` 高频纯位移心跳夹带门与拓展舱状态**：房车车厢内玩家行走每 `0.10s` 触发一次全量状态广播，在 `STATE|` 往返窗口或队友同时站立移动期间持续发送携带旧开关标志的整包，造成主机与客机互相来回覆写门和拓展舱动画。
  3. **门禁锁同步包夹带 `DoorOpen` 且中继缺少源 peer 过滤**：`RvSecuritySystem` 门锁同步 `SYNC` 会连带覆盖 `rec.DoorOpen`，且部分消息从房主向其余客机中继时未排除 `ZedRvDirectNet.CurrentRxPeer`，引发操作者自己收到回流旧帧反复弹回。
- **标准解法（全部走 4 号专线 `ZedRvDirectNet`）**：
  - 将 0.10s 高频坐标同步与开关态彻底拆分：纯移动只发 `POS|`（`BroadcastCabinPositionHeartbeat`，绝不触碰门/拓展舱/供电/改装字段，房主中继传 `ZedRvDirectNet.CurrentRxPeer`）；显式开关仅发 `STATE|`（`BroadcastCabinState`），引入房主权威递增序列号 `_stateSeqByRvUid` (`seq`) 与客机 `0.55s` 显式变更本地乐观防抖窗口；
  - `TryAttachClientReplicaByNetId(int netId, bool fromFreshMapPacket)` 仅在 `fromFreshMapPacket && !HasAppliedHigherOrEqualAuthoritativeState(uid)` 时才应用 `MAP` 默认开关态；
  - `RvSecuritySystem.SYNC` 移除对 `rec.DoorOpen` 的覆写并配合 `ZedRvDirectNet.CurrentRxPeer` 防回环。
- **标准实现**：见 [`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs#L2824-L3060)、[`RvManager.cs`](../mods/ZedRV/src/RvManager.cs#L1891-L1929) 与 [`RvSecuritySystem.cs`](../mods/ZedRV/src/RvSecuritySystem.cs#L661-L702)。

### 15.184 [移动载具 3D 床铺动态重生点绕开 `NetRespawnAnchors.ValidateAnchor` 静态网格校验，五点安全 Hook 实现随车移动复活]（`GameAssembly.dll` 反汇编 + 双阶门禁实证 · `ZedRV v2.1.6` · 2026-11-30）

- **机制障碍**：
  - 原版复活锚点系统 `NetRespawnAnchors.ValidateAnchor` 会根据绑定时刻的固定 `(mapId, gridX, gridY)` 在世界静态地形物件格网中检索真实原版床铺 `TerrainObject`；房车属于可自由驾驶移动并跨区块迁移的载具，其车厢内 3D 床铺并非世界格网固定 `TerrainObject`，直接注册原版锚点会在移动后或死亡校验时被判失效并回落至初始直升机坠机点。
- **五点安全 Harmony 接管与动态解析（全无重载、零 ICF / 首 6 字节全安全）**：
  1. `CataclysmDeathFlow.ResolveRespawnPoint`（单人死亡复活解析 Prefix）：命中有效房车床绑定时写入实时房车世界坐标、`zLevel` 与 `sourceWorldPoint`，跳过默认坠机点回落。
  2. `NetRespawnAnchors.HostResolveAnchorForRespawn`（联机房主复活解析 Prefix，配合 `BypassHostResolveHook` 防与自身冲突重入）：为已绑定的房主或客机返回房车实时世界坐标与 `resolveValid`。
  3. `NetRespawnAnchors.HostHandleAnchorRequest`（Postfix）：当玩家在地面原版床新设重生点且原版校验证明有效时，自动清除其房车床绑定（实现与原版床互斥）。
  4. `NetRespawnAnchors.TryGetLocalAnchor` & `TryGetLocalAnchorOnCurrentIsland`（双 Postfix）：在未返回原版锚点时注入当前有效房车床铺的实时世界坐标与 `anchorTypeBed`，使大地图 (`MapPanel`) 动态显示随车移动的重生点图标。
- **失效校验规则**：每次解析均先查验载具持久化记录是否仍存活（`liveRv.Vehicle.vehicleBodyWorkHP > 0` / `rec.LastHullPct > 0`）、是否仍在当前岛屿、且车内对应 `BedUid` 家具是否仍存在；拆除床铺时由 `Rv3DFurnitureManager` 主动调用 `RvRespawnAnchorSystem.OnFurnitureRemoved` 清理并通知远端（走 4 号专线 `__ZEDRV_RESPAWN__:` 与单播 `SendTextToPeer`）。
- **标准实现**：见 [`RvRespawnAnchorSystem.cs`](../mods/ZedRV/src/RvRespawnAnchorSystem.cs)、[`RvStatePersistence.cs`](../mods/ZedRV/src/RvStatePersistence.cs) 与 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs#L2553-L2644)。

### 15.185 [动画层 `0.25s × 8Hz` 频闪死锁、储能渲染提前 `return` 及新增机器接入 `Tick` 循环排查清单]（`ZedIndustry v1.0.29` · 2026-11-30）

1. **低频逻辑 Tick 与动画相频整除造成“频闪锁死”**：若工业逻辑主循环周期为 `dt = 0.25s`（`4Hz`），而精灵图动画翻转按 `((int)(t * 8f)) % 2` 切换（`8Hz`），则步进间隔刚好等于 `0.25 × 8 = 2.0` 个相位周期，导致每一轮算出来的奇偶性永恒相同、双相动画（风扇/叶片/旋转轴/表盘）看似卡死不动！凡双相/呼吸动画，务必在 `Update()` 内按 `Time.unscaledTime` 跑轻量 `TickActiveRigsFrame()` 60 FPS 逐帧推进（逻辑 Tick 仅负责更新 rig 缓存的状态标志与速率）。
2. **复制模板分支后遗留早期 `return` 拦截**：`SyncBatteryVisual` 若从 `SyncMachineVisual` 复制 `if (def.Kind == IndustryMachineKind.EnergyStorage) return;` 前置守护却未删除，会令紧随其后的 `_bar1..4` 与 `glow` 渲染逻辑变成永远无法到达的死代码。
3. **新增机器 `Kind` 必须走通完整接线校验**：在 `IndustryCatalog` 新增 `IndustryMachineKind`（如 `MasterConsole`）时，必须同步排查 `IndustryAutomationEngine.TickAutomationMachines`、`anim_manifest.json` 资产全覆盖与 `ResetToIdlePose` 关机掩码规则，防止摆出来“永不启动”或只挂微光却无任何动态像素变化。

### 15.186 [压弹台 (`CraftPlatform.reloader`) 三级排序拆散原版双轨配方、`CraftItemUI` 难度字色与 `AutoAmmoPress` 输入白名单联动陷阱]（`GameAssembly.dll` 反汇编实证 · `ZedArsenal v2.0.1` + `ZedIndustry v1.0.30` · 2026-11-30）

- **底层机制与实证依据**：
  1. **压弹台 `CraftPanel.CompareRecipeSortOrder` (`VA=0x1809B1810`) 主按 `sortPriority` 降序 + `craftDifficultyLevel` 升序拆散同口径双轨配方**：
     - 反汇编实证 `CraftPanel.CompareRecipeSortOrder(RecipeData x, RecipeData y)` 的三级排序键：**① `y.sortPriority.CompareTo(x.sortPriority)`（降序）→ ② `x.craftDifficultyLevel.CompareTo(y.craftDifficultyLevel)`（升序）→ ③ `x.itemId.CompareTo(y.itemId)`（升序）**；且 `ItemManager.GetRecipeDatasByPlatform` (`0x181567DD0`) 与 `CraftPanel.RefreshCraftItems` (`0x1809B8DA0`) 均**不会**按 `itemId` 去重，选中态 `RefreshCraftItemSelection` (`0x1809B8C20`) 按 `RecipeData` 实例引用独立比较。
     - 原版枪弹 `100~107` 原本的弹壳复装配方 `craftDifficultyLevel = 1, sortPriority = 0`，而模组通过 `BuildRecipeData` / `AddRecipe` 新增的工业量产配方默认为 `craftDifficultyLevel = 0, sortPriority = 0`。结果造成原版 100~107 的工业配方全被顶到最前排白字区、弹壳复装配方全被甩到表尾绿字区，玩家误以为原版弹壳配方被替换删掉了。
     - **标准解法 (`ZedArsenal v2.0.1`)**：联动开启时把全部双轨常规枪弹（原版 `100~107` + 军械 6 种常规弹）统一对齐为 `sortPriority = 20, craftDifficultyLevel = 0`（并记录原始字段以便联动回滚复原，不改技能门槛），特种无壳工业弹置为 `sortPriority = 10, craftDifficultyLevel = 1`；通过 `CompareRecipeSortOrder` Postfix 锁定同 `itemId` 下「弹壳复装在前、工业量产紧随其后」；并通过 `CraftItemUI.Init` (`VA=0x1809AB700`) Postfix 在不改动 `RecipeData.GetOutputItemName()`（保留原版搜索匹配）的前提下，为双轨卡片附加 `[复装xN]` / `[量产xN]` 后缀及冷青/暖金字色区分（原版 `CraftItemUI.Init` 原生字色常量实证：`0.75/0.50/0.25/0.30` 分别对应白、绿、蓝、金四档 `craftDifficultyLevel`）。
  2. **`IndustryMachineRuntime.IsAcceptedInputItemForMachine` 同时管控人工放入与传送带/气动管道入料**：
     - 游戏原版 `Inventory` 拖拽校验（`ZedIndustryPlugin.cs` L1475/L1490）与 `IndustryConduitSystem` 自动传送带/物流管端点送物（L2312/L2562/L2584）均统一调用 `IndustryMachineRuntime.IsAcceptedInputItemForMachine(machineAttrId, itemId, attr)`。因此为 `AutoAmmoPress (889666)` 扩展「弹壳+原版火药 (`ID=7`)」复装轨道时，必须同步在 `IsAcceptedInputItemForMachine` 放行 `itemId == 7` 与通过扫描 `CraftPlatform.reloader` + `rangedWeaponList.shellId` 零硬依赖动态识别的全部空弹壳 ID（注意 `itemId < 1` 防误放木材 `0`），同时切忌在 `IsNonFirearmAmmo` 坏词表中使用宽泛 `"Shell"` 以免误杀 `20x82mm APHE Cannon Shell`。
- **标准实现**：见 [`ArsenalIndustryBridge.cs`](../mods/ZedArsenal/src/ArsenalIndustryBridge.cs)、[`ArsenalAmmoAndMagazines.cs`](../mods/ZedArsenal/src/ArsenalAmmoAndMagazines.cs)、[`ZedArsenalPlugin.cs`](../mods/ZedArsenal/src/ZedArsenalPlugin.cs#L569-L622)、[`IndustryAutomationEngine.cs`](../mods/ZedIndustry/src/IndustryAutomationEngine.cs#L788-L1200)、[`IndustryMachineRuntime.cs`](../mods/ZedIndustry/src/IndustryMachineRuntime.cs#L101-L109) 与 [`IndustryMachineUI.cs`](../mods/ZedIndustry/src/IndustryMachineUI.cs#L1430-L1644)。

### 15.187 [UI 单例 `.instance` 懒加载勘误、`shellId == 0` 抛原版木头、猎枪模式 `gunPossession == 2` 弹匣降权 `0.125f` 与 `Light2D` 克隆对齐配件像素点位四联陷阱]（`ZedArsenal v2.0.1` 实证 · 2026-11-30）

- **底层机制与勘误说明**：
  1. **勘误 `15.174`：全游戏 UI 面板禁止轮询 `*.instance`，一律改读私有BackingField `._instance`**：
     - 本作 `PlayerPanel`、`WeaponModifyPanel`、`BuildPanel`、`ConstructionPanel`、`CraftPanel` 的静态 `.instance` 均为**自动 `FindObjectOfType` / 懒加载实例化属性**。实机证实只要玩家打开过自定义蓄力武器并触发轮询，哪怕界面未开启，访问 `WeaponModifyPanel.instance` 也会直接在屏幕左上角原地实例化出一个白底带绿色无贴图块的半截空面板并劫持键鼠焦点。
     - **标准铁律**：模组内一切面板判空与打开状态检测，**必须统一使用 `._instance`**（如 `WeaponModifyPanel._instance != null && WeaponModifyPanel._instance.gameObject.activeInHierarchy`）。同时蓄力安全模式建议直接挂载至原生 `RangedWeaponInfoPanel.Refresh` 与 `OnAutoFireButtonClick`，零冲突替代外挂按键（避免与建造面板 `[B]` 撞键）。
  2. **自定义枪械 `shellId == 0` 默认值抛出 `ID=0 (木材)` 与构造未传 `-1` 隐性污染**：
     - `BuildWeaponJson` 等辅助构造若允许 `shellId == 0` 传入或未在无壳能源/火箭/火焰发射器上显式赋值 **`shellId = -1`**，每次开火/拉栓都会在地上刷出原版 **`ID=0`（木材）** 图标（无壳武器亦不得依赖默认 `0`）。所有生成与运行时属性同步入口务必加装守卫 `if (shellId == 0) shellId = -1;`。
  3. **`MapConfigData.gunPossession == 2`（猎枪为主）与稀少物资双重压低搜刮掉率**：
     - 反汇编原生 `ItemManager.CalculateItemWeight` 确认：当玩家开局选用「猎枪为主」倾向（`MapConfigData.gunPossession == 2`）时，引擎会对所有**弹匣供弹且非栓动/非泵动**的现代远程武器权重直接乘以 **`0.125f`**（暴降 8 倍）；同时 `GameConfigData.get_lootRarityFloat` 在稀少物资档返回 `0.50f / 0.25f / 0.05f`（`< 0.99f`）。若模组再套用军区三阶武器降档，就会出现搜完整座军事基地零 MOD 枪或几十个空投无一枪的现象。
     - **标准解法**：除调降 MOD 枪基础 `itemRarity` 外，在单岛屿（灾变/尸潮）与 `GameConfigs.GetLootRarityFloat() < 0.99f` 模式下豁免军区三阶降档；通过 `ItemManager.CalculateItemWeight` Postfix 在军事军械库/空投上下文中将非原版/MOD 武器被 `gunPossession == 2` 扣掉的 `0.125f`（`result *= 8.0f`）补回；并在 `TerrainObject_SupplyBox` 空投箱追加独立 MOD 三阶成品枪补充保底掷骰。
  4. **下挂枪灯屏幕隐患清理、`Light2D` 克隆默认关闭与 `TransformVector` 光锥对齐**：
     - 开关下挂灯状态切勿调用全局 `ItemManager.ClearItemDataSpriteCache()`（在渲染切换帧暴力清空全局精灵缓存可能引发现存图集映射短暂异常）；
     - 克隆原版 `human.handFlashLight` 创建下挂灯时，应先 `go.SetActive(false)` 并销毁多余子物体/无关组件、归零本地变换并保留纯 `Light2D`；
     - 发射点必须通过 `ItemManager.GenerateGunSprite` 捕获 `offsetList` 负偏移补偿后的真实 `_generatedMainBodyOrigins`，配合配件 PNG 物理像素归一化点位 `(normU, normV)` 与 `sr.flipX/flipY` 计算 `weaponLocalPos`，同时使用 **`sr.transform.TransformVector(sr.flipX ? Vector3.left : Vector3.right)`** 与 `Light2D.transform.up` + `lossyScale` 符号 `SignedAngle` 修正对齐圆锥中心，彻底根除枪灯贴图/灯锥偏移和倒立反转。
- **标准实现**：见 [`ArsenalDynamicWeaponsV2Controller.cs`](../mods/ZedArsenal/src/ArsenalDynamicWeaponsV2Controller.cs)、[`ArsenalAttachmentsAndUnderbarrel.cs`](../mods/ZedArsenal/src/ArsenalAttachmentsAndUnderbarrel.cs)、[`ArsenalZoneLootSystem.cs`](../mods/ZedArsenal/src/ArsenalZoneLootSystem.cs)、[`ArsenalCustomWeapons.cs`](../mods/ZedArsenal/src/ArsenalCustomWeapons.cs) 与 [`ZedArsenalPlugin.cs`](../mods/ZedArsenal/src/ZedArsenalPlugin.cs)。

### 15.188 [双模组零硬依赖跨 DLL 反射桥接规范、虚拟/3D 储物节点冰箱保护扩展与单机 `NotifyAdd` 早退漏刷盘陷阱]（`ZedRV v2.1.7` + `AETerminal v2.1.2` 实证 · 2026-11-30）

- **底层机制与实证依据**：
  1. **跨模组零硬依赖反射桥接必须使用全 BCL / 原版公共平行列表参数**：
     - 当 `ZedRV` 与 `AETerminal` 需要互相传递结构化容器信息且任一方可能单独卸载时，禁止声明跨程序集 `MetadataReference` 或在公开反射接口中暴露仅本模组可见的自定义 struct/class（否则未装另一方报错或触发类型绑定隔离失效）。
     - **标准模式**：先以 `IL2CPPChainloader.Instance?.Plugins?.ContainsKey(modGuid)` 探测对方是否激活，再按固定静态桥接类名反射绑定仅由 `BasicVehicle`、`InventoryData`、`string`、`int`、`bool`、`List<T>` 构成的平铺签名（例如 `CollectRv3DStorageContainers(BasicVehicle, List<string> keys, List<string> titles, List<InventoryData> invs, List<bool> isFridge, List<bool> isPowered)`），并通过 Mono.Cecil 门禁核查双方均不包含对方程序集引用。
  2. **虚拟 / 3D 容器节点（`TerrainObj == null`）接入仓储网络时的五处必改边界**：
     - 原有终端逻辑默认「储物节点 `ContainerNode` 必有实体 `TerrainObj`」而「载具必走 `_connectedVehicles`」。若直接把 `TerrainObj == null` 的房车 3D 储物/离线后备箱放入 `_connectedContainers` 却未改造以下 5 处，会导致严重 Bug：
       - **冰箱保鲜与防误放失灵**：`CanContainerAcceptItem`、`DepositItemToNetworkCore`、`RebalanceFilteredContainersCore`、`ConsolidateAllConnectedContainersCore`、`CompareSlotsForConsolidate` 及筛选弹窗翻页全部调用 `IsFridgeContainer(c.TerrainObj)` 与 `IsPoweredFridge(c.TerrainObj)`，遇到 `TerrainObj == null` 一律判 `false`！必须全量收拢至 `IsFridgeContainerNode(ContainerNode)` / `IsPoweredFridgeNode(ContainerNode)` / `IsFridgeSlot(ItemSourceSlot)`；
       - **`ResolveInventoryFilterContext` 过滤掉虚拟节点**：第 3 步原本写死 `&& c.TerrainObj != null`，会导致直接打开车内 3D 冰箱时匹配不到筛选键 `RV3D_...`，必须放行 `(c.TerrainObj != null || c.IsRvContainer || c.IsRvTrunk)`；
       - **离线后备箱禁止双挂 `_connectedVehicles`**：离线模式若把房车后备箱既装入 `_connectedContainers` 又装入 `_connectedVehicles`，`BuildSourceList` 会扫描两边造成物品数量翻倍虚增与取物穿帮，因此离线模式必须保持 `_connectedVehicles` 为空、全车储物统一进 `_connectedContainers`；
       - **单机 `NotifyAdd` 提前 `return` 漏调刷盘通知**：`AETerminalManager.NotifyAdd` 在检测到 `!NetworkManager.isOnline` 时会提前 `return` 而跳过 `NotifyContainerOrVehicleModified`，从而漏掉单机下向房车 3D 储物存入物品后的即时保存快照与重量刷新。必须在早退前及 `SyncNestedToOriginal` / `UnpackConnectedContainersAndVehiclesCore` / `RebalanceFilteredContainersCore` / `ConsolidateAllConnectedContainersCore` 同步触发 `NotifyRvDirectInventoryModifiedIfMatched` / `NotifyRvContainerNodeModified`，并在 `CloseWindowInternal` 调用全量刷盘 `"RV3D_FLUSH_ALL"`；
       - **`UpdateRangeVisuals()` 的 `0.35s` 死循环重刷与 `InventoryPanel.LateUpdate` 1 帧白字闪烁陷阱**（2026-11-30 30fps 实机视频破案实证）：`UpdateRangeVisuals()`（窗口开启时每 `0.35s` 执行一次）原写法中只要遇到 `_nearbyCandidateContainers` 内任意节点 `c.TerrainObj == null` 就触发 `needDataRefresh = true -> RefreshAllData() + _windowDirty = true`。当房车连入基地网将车内 3D 储物并入大网后，终端每隔 `0.35s` 被强制整窗重铺一次 `RebuildWindow() -> lp.Refresh()`，而原版 `InventoryPanel.LateUpdate()` 延迟重建 `BasicItemUI` 格子会比本插件下一轮 `UpdateWindowState()` 的 `ApplyNumberOverrides()` 早完成 1~2 帧，导致屏幕出现每 `0.35s` 一次、持续 `30~100ms` 露白字单格上限（如合并 `751` 闪成 `100`）的视觉闪烁（光纤远端箱子 `DistanceToTerminal >= 99f` 同样会踩中半径重刷）。标准双保险解法：① 在 `UpdateRangeVisuals()` 中按节点类型放行 `IsRvContainer`/`IsRvTrunk`（仅校验 `IsRvVehicleAlive(c.RvVehicle)`）、`IsMeStorageCell` 与 `DistanceToTerminal >= 99f` 远端节点并在 `UpdateWindowState()` 探测到当前锚点存活时防抖不重置；② 在已有 `AETerminalItemLock` 的 `BasicItemUI.Init` 与 `BasicItemUI.RefreshItemUI` Postfix 紧跟调用 `ApplySingleItemUiNumberOverrideIfTerminal(__instance)`（`panel` 判空兼容延迟绑定场景，凭 `_windowMap` 直接放行），在原版重建每个格子当帧渲染前零延迟补写合并总数，实现 0 帧闪烁。
  3. **原版 `resources.assets` 实查警惕误填材料 ID（`31` 实为小号火药包）**：
     - 编写任意新增配方前必须实测解析游戏原版资产，严禁靠经验猜 ID——例如 `31` 在当前版中是「小号火药包」而非电子元件，高纯硅/电子科技模块应使用实查存在的原版 ID（如 `1074` 笔记本电脑、`61` 机械元件、`29` 精密零件、`13` 铜丝）。
- **标准实现**：见 [`RvAeTerminalBridge.cs`](../mods/ZedRV/src/RvAeTerminalBridge.cs)、[`RvCatalogAndAssets.cs`](../mods/ZedRV/src/RvCatalogAndAssets.cs#L45-L386)、[`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs#L312-L418)、[`RvHudAndUpgradeUI.cs`](../mods/ZedRV/src/RvHudAndUpgradeUI.cs#L1317-L1730)、[`Rv3DFurnitureManager.cs`](../mods/ZedRV/src/Rv3DFurnitureManager.cs#L1195-L1254)、[`AETerminalRvBridge.cs`](../mods/AETerminal/src/AETerminalRvBridge.cs) 与 [`AETerminalPlugin.cs`](../mods/AETerminal/src/AETerminalPlugin.cs)。

### 15.189 [步枪槽(`Rifle`)蓄力绕过 `OnFireButton*`、`fireTimeFlag` `Time.time` 跨时钟与 `FlameTexture` 多格纹理误用陷阱]（`GameAssembly.dll` 反汇编与资产实证 · `ZedArsenal v2.0.1` · 2026-11-30）

- **底层机制与实证依据**：
  1. **`HumanCharacterController.OnMouseDown/Hold/Up_Leven` 仅向 `Bow (3)` 与 `EnergyChargeWeapon (6)` 派发 `BasicRangedWeapon.OnFireButtonDown/Hold/Release`**：
     - 对使用 `RangedWeaponType.Rifle (2)` 且挂接蓄力机制的武器（如 `M-99` 磁轨狙与 `PLX-9` 等离子炮），按住鼠标左键不会触发 `OnFireButtonDown/Hold/Release`，而是直入 `HumanCharacterController.Fire_Gun`。因此必须同步 Patch `OnMouseDown_Leven`、`OnMouseHold_Leven`、`OnMouseUp_Leven`（严格限定 `mouseButton == 0`）并结合 `BasicRangedWeapon.Fire` 前缀拦截完成蓄力与释放闭环。
  2. **`BasicRangedWeapon.fireTimeFlag` 使用游戏内时间 `Time.time` 而非 `Time.unscaledTime`**：
     - 若模组以 `Time.unscaledTime` 与 `weapon.fireTimeFlag` 比较间隔冷却，游戏开局时长或暂停累计差值会造成两套时间轴漂移锁死蓄力触发；凡与 `fireTimeFlag` 对比一律使用 `Time.time`。
  3. **原版 `FlameTexture` 为横向多帧长条纹理，不可直接赋给单帧粒子系统；拦截原版子弹须保留同帧结构**：
     - 原版 `resources.assets` 中的 `FlameTexture` 是横排多帧长条图，直接塞入单粒子纹理会出现多格横移穿帮；喷火/喷酸连续喷流粒子应使用程序化 64×64 多瓣柔和絮状纹理。此外，`BasicRangedWeapon.Fire_Cartridge` 在 `BasicBullet.Init()` 后会于同帧继续调用 `NetProjectileSync.AddBulletPellet(BasicBullet)`，因此改用自定义火箭/喷流拦截原版占位弹时，应在 `OnBulletInit` 清空关闭渲染、将 `bulletDamage`/`bulletRange` 归零后调用 `bullet.DestroyBullet()`（延迟帧末销毁），严禁同帧强行置空内部物理字段。
- **标准实现**：见 [`ZedArsenalPlugin.cs`](../mods/ZedArsenal/src/ZedArsenalPlugin.cs)、[`ArsenalDynamicWeaponsV2Controller.cs`](../mods/ZedArsenal/src/ArsenalDynamicWeaponsV2Controller.cs) 与 [`ArsenalCrossoverVfx.cs`](../mods/ZedArsenal/src/ArsenalCrossoverVfx.cs)。

### 15.190 [原生 `BossHealthBar` 完整复用协议 & 顶中 IMGUI `hasToast` 重叠避坑] `BossHealthBar.EnsureInstance()` + `Update` Prefix + `phaseTicks` / `UpdateDamageRound` / `subFill` 配色回收（`GameAssembly.dll` + `Assembly-CSharp.dll` 反汇编实证 · `ZedNemesis v0.7.8` · 2026-11-30）

- **底层机制与避坑要点**：
  1. **原生 `BossHealthBar` 原型创建与主 HUD 自动联动**：
     - 经 `GameAssembly.dll` 反汇编实证：`BossHealthBar.EnsureInstance()` 会主动通过 `FindGameObjectWithTag` 挂载在原版主 HUD Canvas 顶部居中（`320×30`，`anchoredPosition = (0, -18)`，自带 `HUDTheme.CreateText` 与 `CanvasGroup`），从而**天然继承原版 HUD 尺寸缩放并在打开背包/地图/主菜单时被 `HudVisibilityDriver` 自动隐藏**；如果只在模组内自绘 IMGUI 顶栏，既容易遮挡视野又脱离原生视觉体系。
  2. **无需伪造原版 `BasicCharacterController` 即可按原版动效驱动自定义多实体 Boss（如炮艇/战群/护盾/轨道炮）**：
     - 挂载 `[HarmonyPatch(typeof(BossHealthBar), nameof(BossHealthBar.Update))]` Prefix，在检测到模组 Boss（或 `BossHealthBar.s_bosses` 中 `ShowSqrRange=1600f` 范围内无原版官方 Boss）时：置 `bar.shown = null`，按 `bar.fillRt.sizeDelta = new Vector2(ratio * bar.fillWidth, 8f)` 与 `ratio <= 0.3f ? HUDTheme.danger : (ratio <= 0.6f ? HUDTheme.warn : HUDTheme.ok)` 上色，并调用 `bar.UpdateDamageRound(switched, curHp, maxHp, ratio, Time.unscaledDeltaTime)` 完整复刻原版延迟掉血黄条与受击白闪；`phaseTicks[i].rectTransform.anchoredPosition = new Vector2(ticks[i] * bar.fillWidth + 2f, 1f)`。
     - 当修改 `bar.subFill[i].color` 渲染自定义蓝色护盾或警告条时，必须在初次接管时备份原版 `subFill[i].color`，并在切回普通子条或退出接管 (`ReleaseVanillaBossBar`) 时把颜色与 `enabled` 状态还原、同时清 `bar.targetAlpha = 0f`，避免污染后续原版官方 Boss 的子条配色。
  3. **消除 `y=18` 顶中 IMGUI 重复条遮挡原生 Boss 血条**：
     - `BossHealthBar` 本身固定锚定在屏幕正上方的 `anchoredPosition.y = -18`，若自建 `OnGUI()` 还在顶部 `y=18` 绘制重复 `hasToast` 黑框横幅（已通过 `SystemNotificationPanel.ShowNotificationSafe` 弹原版提示），会直接盖住原版 Boss 血条；改用仅保留原生 `SystemNotificationPanel` 通知即可一并解放顶中视野。
- **标准实现 (`ZedNemesis v0.7.8`)**：见 [`ZedNemesisPlugin.cs`](../mods/ZedNemesis/src/ZedNemesisPlugin.cs#L1985-L2001)、[`NemesisBossDirector.cs`](../mods/ZedNemesis/src/NemesisBossDirector.cs#L1039-L1394) 与 [`NemesisManager.cs`](../mods/ZedNemesis/src/NemesisManager.cs#L698-L730)。


### 15.191 [蓄力 `fireTimeFlag` 上次开火时间戳语义、无限弹药穿透探测 `HasAmmoOrFreeFire` 与 `TrailRenderer.startWidth` IL2CPP 裁剪陷阱]（`GameAssembly.dll` + `UnityEngine.CoreModule` 反汇编实证 · `ZedArsenal v2.0.1` · 2026-11-30）

- **底层机制与实证依据**：
  1. **`BasicRangedWeapon.fireTimeFlag` 是“上次开火时间”，而非“下次可开火时间”**：
     - 经 `GameAssembly.dll` 反汇编 `BasicRangedWeapon::CanFire() @ 0x1815A8750` 实锤：引擎内部校验 `fireTimeFlag + weaponAttr.fireInterval * fireIntervalFloat > Time.time`（严格禁止连发太快）。若在蓄力释放瞬间写成 `rw.fireTimeFlag = Time.time - 0.05f;`，紧接着调用 `Fire_Gun()` → `CanFire()` 会算出 `(Time.time - 0.05f) + 0.72f > Time.time` 恒为未冷却从而 **100% 吞弹打不出子弹**。放行自定义/蓄力开火前必须把 `rw.fireTimeFlag` 退后至 **`Time.time - 10f`**（且仅在 `Time.time < weapon.fireTimeFlag + 0.18f` 时判防抖拦截）。
  2. **蓄力前置拦截钩子不得裸判 `BasicRangedWeapon.GetLoadedAmmo(wd) <= 0`**：
     - F4 调试台【无限弹药】通过作用域内拉高 `GameController.weaponTestMode = true` 放行 `CanFire()`，不会修改弹匣 `GetLoadedAmmo()` 计数。若 `OnPlayerMouseDown` / `OnBeforeWeaponFire` 等前置拦截简单用 `GetLoadedAmmo <= 0` 退回原版，开启无限弹药拿空弹枪（如 M-99）会完全绕过蓄力直接点射。标准解法是在只读探测 `HasAmmoOrFreeFire(rw)` 中临时压低 `fireTimeFlag` 并调用 `rw.CanFire()` 后恢复现场，零硬依赖穿透兼容一切无限弹药逻辑。
  3. **`TrailRenderer.startWidth / endWidth` 在 Unity 2023.1.18f1 IL2CPP 下已被裁剪**：
     - `Mono.Cecil` 门禁实测 `UnityEngine.TrailRenderer.set_startWidth` 与 `set_endWidth` 均缺少 `NativeMethodInfoPtr_*`（运行必抛异常）；挂载动态程序化拖尾必须改用未裁剪安全属性 **`tr.widthMultiplier`** 配合 **`tr.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0.08f)`**。
- **标准实现**：见 [`ArsenalDynamicWeaponsV2Controller.cs`](../mods/ZedArsenal/src/ArsenalDynamicWeaponsV2Controller.cs)（`HasAmmoOrFreeFire` / `ConsumeChargedShot` / `ReleaseChargedShot`）、[`ArsenalAmmoAndMagazines.cs`](../mods/ZedArsenal/src/ArsenalAmmoAndMagazines.cs) 与 [`ArsenalCrossoverVfx.cs`](../mods/ZedArsenal/src/ArsenalCrossoverVfx.cs)（`SpawnPlx9PlasmaOrb` / `TriggerPlx9PlasmaOrbExplosion`）。

### 15.192 [离线区块/跨岛 `.chunk` 冰箱延迟冷链结算机制（`PROP_LAST_REFRIGERATION_TIME`/`PROP_POWERED_AT_LAST_TICK`）与空投防过期/防双倍冷链规范]（`GameAssembly.dll` 1.0.23 反汇编实证 · `AETerminal v2.1.2` · 2026-12-01）

- **底层机制与实证依据**：
  1. **原版冰箱采用「离线记账、回区补算」延迟保鲜机制**：
     - 经 `GameAssembly.dll` 反汇编 `TerrainObject_Production_Fridge::UpdateRefrigeration @ 0x1806B19D0`、`WriteRefrigerationState @ 0x1806B1F10`、`FlushRefrigerationState @ 0x1806AEC20` 与 `FoodRefrigeration::ApplyColdCreditToItem @ 0x18150C230` 实证：
       - 通电冰箱在 `OnTimeUpdate`、回收进池 `OnPushToPool` 与销毁 `OnDestroy` 时，通过 `TerrainObjectData.SetProperty` 写入两条持久化属性：**槽位 `0` (`PROP_LAST_REFRIGERATION_TIME`)** 记录当前 `GameController.instance.gameData.inGameTime`（`CultureInfo.InvariantCulture` 浮点文本），**槽位 `1` (`PROP_POWERED_AT_LAST_TICK`)** 记录通断电标记（通电 `"1"`，断电 `"0"`）。
       - 区块卸载或玩家去二岛时，冰箱内食物 `ItemData.properties[0]` 停留在离开前的旧时间；当玩家本人回到该区块重新加载冰箱时，引擎比较 `now - lastTime`，仅在 `tod.GetProperty(1) == "1"` 且 `elapsed > 0` 时按 **`credit = (1f - Mathf.Clamp01(foodAgingRateWhenPowered)) * elapsed`** 补算，并对食物执行 `item.properties[0] = Mathf.Min(item.properties[0] + credit, now)`。
  2. **跨岛/远距离离线直接读取 `.chunk` 与回存时的四大准则**：
     - **严禁写死 `IsPoweredFridge = isFridge`**：未加载 `.chunk` 中的冰箱通电状态必须读取 `tod.GetProperty(TerrainObject_Production_Fridge.PROP_POWERED_AT_LAST_TICK) == "1"`，并按同存档时间轴守卫（`sameSaveTimeline`）与 `prefab.foodAgingRateWhenPowered` 计算 `PendingColdCredit`，跨不同存档禁止跨钟错算。
     - **只补计算出来的「预览样板」与「被取走副本」，严禁白改原冰箱留存物品而不推进槽位 `0`**：展示预览用 `ApplyOfflineFridgeColdCreditToCopy(sampleCopy, tgt)` 并按 `GetEffectivePerishableFreshScore` 优先展示新鲜样板；取货时（`WithdrawItemsFromBoundTerminal`）对易腐食物按有效新鲜度降序优先从通电鲜区抽取，且**仅对取出的 `copy`（含其嵌套子容器 `copy.inventoryData`）补算 `PendingColdCredit`**，保留原冰箱剩余物品与槽位 `0` 给玩家回归时由原版统一结算，彻底杜绝双倍冷链。
     - **向离线通电冰箱存回物品前，必须先原地结清并推进槽位 `0`**：经 `DepositItemListToSpecificBase` 向未加载冰箱存入食物或嵌套容器前，先调用 `SettleOfflineFridgeInPlaceBeforeDeposit`（`FoodRefrigeration.ApplyColdCredit` + 回写 `PROP_LAST_REFRIGERATION_TIME = ColdCreditNow` + 标记脏盘），防止新存入的物品在玩家回基地时多吃一遍过去天数的冷链。
     - **零多余挂钩实现**：全部复用游戏公开接口 `FoodRefrigeration.IsPerishableFood` / `ApplyColdCreditToItem` / `ApplyColdCredit` 与 `TerrainObject_Production_Fridge` 公开属性完成，零新增 `[HarmonyPatch]`、联机客机跨岛呼叫房主基地（`OnHostHandleRemoteAirdropTake`）亦天然继承。
- **标准实现**：见 [`AETerminalAirdrop.cs`](../mods/AETerminal/src/AETerminalAirdrop.cs#L5359-L5571)（离线冷链识别与辅助函数）、[`AETerminalAirdrop.cs`](../mods/AETerminal/src/AETerminalAirdrop.cs#L6140-L6245)（选货快照鲜度择优预览）及 [`AETerminalAirdrop.cs`](../mods/AETerminal/src/AETerminalAirdrop.cs#L6613-L6852)（优先取鲜、副本补算与回存先结清）。

### 15.193 [重武器模组接入 4 号专线联机同步：`NetProjectileSync.s_spawningRemote` 防双发、`VisualOnly` 防双倍伤血及 `OnAfterUpdateHandFlashLightAim` 反灭远端枪灯陷阱]（`GameAssembly.dll` 反汇编与工程实证 · `ZedArsenal v2.0.1` · 2026-12-01）

- **底层机制与避坑要点**：
  1. **原版 `NetProjectileSync.SpawnRemoteFire` 与模组 4 号专线并发生成重型弹丸会导致远端双发**：
     - 联机对端每次开枪，原版 `NetProjectileSync.SpawnRemoteFire` 会置位 `NetProjectileSync.s_spawningRemote = true` 并调用 `SpawnVisualBullet` 生成远端视觉子弹（随后触发模组挂钩的 `BasicBullet.Init`）。对已改用独立高精实体飞行物/连续粒子流的武器（如 RPG-7、PLX-9 蓝/紫等离子炮团、铝热喷火器、强酸喷射器），若不在 `OnBulletInit` 最前检测 `NetProjectileSync.s_spawningRemote || !bullet.fireCharacter.isPlayer` 并直接调用 `SuppressVanillaBullet(bullet)` 拦截，玩家屏幕会同时冒出原版子弹残影与 4 号专线传来的高精弹体；同时像 `FactoryMechEffects.Explosion` 等原版特效自带物理爆炸伤害，远端 `VisualOnly == true` 分支必须彻底跳过 `FactoryMechEffects.Explosion` 及一切 `OnDirectedHit`/`AddBuff_Overlay`/`TerrainObject.OnHit`/`PlayerNoise` 并改为本地 `AudioController.PlayAt` 补音。
  2. **原版每帧手电更新回调会因远端 `weaponData` 缺少自定义属性而把同步枪灯灭掉**：
     - 原版每帧会驱动角色执行 `HumanCharacterController.UpdateHandFlashLightAim`（连带触发模组 Postfix `SyncUnderbarrelWeaponLight`）。由于原版联机包不会同步模组写入 `weaponData` 的自定义键值（如 `PROP_UB_ID`、`PROP_UB_LIGHT`），若不对远端角色的普通 `SyncUnderbarrelWeaponLight` 加 `if (human != null && !human.isPlayer && ArsenalNetSync.HasRemoteStateFor(human)) return;` 拦截，刚被 4 号专线点亮的远端 X400/Perst-4 枪灯会在下一刻被本地缺省判定立刻关闭；此外，对于 `ActiveSprayJet` 等连续喷流，远端键应使用负 ID（如 `new IntPtr(-100000 - originPid)`）并允许 `jet.VisualOnly` 在不依赖非空 `jet.Weapon` 指针时仅靠同步坐标/朝向平滑完成收尾喷射。
  3. **远端自定义头盔贴图 `BindMainTex` 同步与本地唯一覆层引用隔离**：
     - 远端玩家佩戴模组头盔（如 Altyn / GPNVG-18）转头切换正背面精灵时，与主角同样依赖 `BindMainTex(sr)` 刷新 `MaterialPropertyBlock`，需结合 `NetPlayerSync.instance.m_remotes` 为远端维护独立的指针缓存字典；动态武器覆层则必须挂载专用的远端命名子渲染器（如 `ZedArsenal_RemoteVfx1/2`）而非触碰本地静态 `_activeOverlayPrimary/_activeOverlaySecondary`，避免多人同屏互相抢占禁用各自覆层。
- **标准实现**：见 [`ArsenalDirectNet.cs`](../mods/ZedArsenal/src/ArsenalDirectNet.cs)、[`ArsenalNetSync.cs`](../mods/ZedArsenal/src/ArsenalNetSync.cs)、[`ArsenalCrossoverVfx.cs`](../mods/ZedArsenal/src/ArsenalCrossoverVfx.cs)、[`ArsenalDynamicWeaponsV2Controller.cs`](../mods/ZedArsenal/src/ArsenalDynamicWeaponsV2Controller.cs)、[`ArsenalTacticalV2Controller.cs`](../mods/ZedArsenal/src/ArsenalTacticalV2Controller.cs)、[`ArsenalAttachmentsAndUnderbarrel.cs`](../mods/ZedArsenal/src/ArsenalAttachmentsAndUnderbarrel.cs)、[`ArsenalArmorSystem.cs`](../mods/ZedArsenal/src/ArsenalArmorSystem.cs) 与 [`ZedArsenalPlugin.cs`](../mods/ZedArsenal/src/ZedArsenalPlugin.cs)。

### 15.194 [房车 UI `GUI.matrix` 等比缩放碰撞偏移、车外 `TerrainObject_Corpse`/ICF 禁钩门禁、原版弹壳/步枪 ID 实证与 4 号专线 GZip 容器防回环同步]（`GameAssembly.dll` 反汇编与工程实证 · `ZedRV v2.1.7` · 2026-12-01）

- **底层机制与避坑要点**：
  1. **`IMGUI` 使用 `GUI.matrix` 做等比缩放后，`Input.mousePosition` 与窗口遮罩 `_liveRects` 必须严格拆分「逻辑坐标」与「物理屏幕坐标」**：
     - Unity IMGUI 的 `GUI.Window` / `GUI.Button` / `GUI.matrix = Matrix4x4.TRS(...)` 会在渲染与事件分发阶段自动把绘制矩形乘以缩放系数 `s`，但外部鼠标透传拦截集合（`_liveRects`、`_sidebarPhysicalRect`、`_tooltipPhysicalRect`）以及读取 `Input.mousePosition`（原点左下角）做悬停高亮时读到的仍是物理像素坐标。若把逻辑坐标直接塞进 `_liveRects`，会出现视觉按钮放大/缩小而防穿透热点错位或鼠标移到按钮上不亮；正确做法是全部内部绘制使用 `UiScreenW = Screen.width / s`、`UiScreenH = Screen.height / s` 与统一 `ScaleRectToPhysical(rect, s)` 将缩放后的物理矩形回写物理遮罩集，同时 `RvDashboardHud` 的 uGUI `CanvasScaler` 与小地图框同步按 `s` 自适应。
  2. **车内/车顶/炮塔隔离车外物体与举物防卡死：禁用 `TerrainObject.get_CanBeLifted (icf=419)`，改挂 `Lift` 前置 4 件套 + 并排房车全局锁**：
     - Binary Harmony 预检实测 `TerrainObject.get_CanBeLifted` 命中 `icf=419`（极重度 ICF 合并函数，强行 Hook 会误伤游戏内数百个只读布尔 Getter）；`CraftPanel.OnMaterialInventoryRefresh` 命中 `icf=2` 同理禁止挂钩。替代方案经实证全为 `[SAFE]`（`icf=1, ret6=False, jcc6=False`）：`TerrainObject_Corpse.OnPlayerEnterRange`、`TerrainObject_Corpse.LiftCorpse`、`TerrainObject.LiftTerrainObject`、`HumanCharacterController.OnLiftObject` 以及 `CraftPanel.ClosePanel` / `LootInventoryPanel.ClosePanel`。
     - 在车内/车顶/炮塔期间，除在 `OnAddInteractObjectDataPrefix`、`OnTerrainObjectEnterRangeBunkPostfix` 与上述 `Lift`/`OnPlayerEnterRange` 前置按 `IsCabinAnchorObject`/`IsFurnAnchorObject` 白名单放行车内家具外，还必须在全门禁（开着 3D 车门自动吸入、手动 `[F]` 进舱、上车顶爬梯）拦截 `player.liftingTerrainObject != null`，并在两车同向并排停靠时叠加全局 `_globalReenterBlockUntil` 出舱冷却与 `IsClosestOpenRvDoorForAutoEnter` 最近车门裁决，避免玩家被两车门来回吸收。
  3. **原版步枪弹药/弹壳真实 ID 实证与 `ItemAttr.stackNumber` / `LootInventoryPanel.CurrentOpenInventoryData` 静态签名**：
     - **严禁靠猜测写死步枪 ID**：经百科全书与资产实证，原版 `7.62x39弹药 = 104`（空弹壳 `1004`）、`5.56x45弹药 = 102`（空弹壳 `1002`）、`.50 BMG = 106`（空弹壳 `1006`）；而 `100` 实为 `12号霰弹`（弹壳 `1000`），`112` 为 `.50气枪弹`（严禁归为重机枪 `.50 BMG`）。向游戏运行时写入/叠加退还弹壳或退回余弹时，`ItemAttr` 的堆叠上限属性是 **`stackNumber`**（并非 `maxStack`）；且 `LootInventoryPanel.CurrentOpenInventoryData` 在 IL2CPP 中为**静态属性**，判断当前是否正打开目标箱子刷新时必须写 `LootInventoryPanel.CurrentOpenInventoryData`（写 `lp.CurrentOpenInventoryData` 会直接编译报错）。
     - 计算角色技能对车载武器的加成时，同样切忌盲乘白板值为 `1.0` 的 `perk_gunDamageGain`（会白白翻倍），而应读取步枪精通(`6112`)、`skillProperty_RifleDamageFloat`、`skillProperty_RangedWeaponCritFloat`、`skillProperty_RangedWeaponFireIntervalFloat` 等真实特质与技能增量。
  4. **联机车内 3D 容器/工作台 4 号专线 GZip 增量同步与非空拆物权威校验**：
     - 利用零前置 `ZedRvDirectNet`（`MSG_ID=57602`、`BIN_OP_FURN_INV=2` + `GZip` + JSON）实现入房快照、开箱向房主请求最新库存（`RequestSingleInventoryPull`）、`0.35s` 内容哈希轮询增量广播与面板关闭（`OnAnyLootOrCraftPanelClosed`）瞬时推包，并用本地防回环标记防止把刚收到的包又广播回去；联机客机拆除家具前必须向房主发送 `DELREQ` 等待 `DELOK`/`DELNO` 权威放行（房主检出 `HasAnyItemsInEntry` 非空即刻拒绝 `DELNO` 并回推权威库存，拆除落实前再经 `EjectAllEntryItemsSafely` 弹出至后备箱/地面防误丢）。
  5. **切弹种禁止静默自动装填（路过档位倒腾背包至货舱），且 `TryAddItem(out partial)` 跨容器退弹严禁复用同一 `ItemData`**：
     - 多档位切弹（`CycleTurretAmmoMode`：`5.56 → 7.62 → .50 BMG`）末尾**严禁**隐式调用 `ReloadTurretBox` 自动吸弹——玩家在中间档位一晃而过时，会自动从随身背包吸走该口径弹药、切到下一档时又沿 `refundTargets[0]` 吐进车辆货舱，造成背包弹药莫名“转移/涌入”货舱，且把目标口径吸进隐藏弹箱误以为“子弹全没了”；切弹只应退回本就存在弹箱里的旧弹（按装弹来源记忆优先原路归还），且随后允许直接开火直供或由玩家主动按 `[R]` 装填。
     - 跨多个容器退回可堆叠弹药执行 `targetInv.TryAddItem(retItem, out partial, true, true)` 时，**每次尝试必须针对该 `targetInv` 新建独立 `ItemData`**（严禁将部分合堆剩余的同一实例反复递给后续容器造成状态污染），并以守恒公式 `int leftAfter = (ok && !partial) ? 0 : Mathf.Clamp(Mathf.RoundToInt(retItem.itemNumberFloat), 0, tryBatch); int moved = tryBatch - leftAfter;` 核算真实并入数；另直接在 `InventoryData` 原位修改 `it.itemNumberFloat` 后，除刷新面板外须同步调用 `inv.RefreshTotalItemWeight()` 与 `inv.NotifyDataChanged(true, it, false)`。
  6. **坐进车顶机枪塔时 `IsLocalOnRoofDeck == false`，家具双层显隐 `ApplyDualPassVisibility` 必须与 `RenderDualLayerSandwich` 同口径使用 `roofView`**：
     - 坐进车顶机枪塔前，`RvRoofTurretSystem.TryEnterTurret` 会调用 `ForceLeaveCabinInternal` 把 `IsLocalInsideCabin` 与 `IsLocalOnRoofDeck` 均清为 `false`，仅置 `IsLocalInTurretOf(_att) == true`。主渲染管线 `Rv3DCabinController.RenderDualLayerSandwich` 使用了 `roofView = IsLocalOnRoofDeck || RvRoofTurretSystem.IsLocalInTurretOf(_att)` 保持车顶闭合，但 `Rv3DFurnitureManager.ApplyDualPassVisibility` 过去仅判定 `ctrl.IsLocalOnRoofDeck`，导致坐机枪塔时车内家具（`Zone != 3`，如沙发/冰箱）没有被隐藏，而是参与了与炮手的深度对比并在靠相机一侧被打进 **PASS 2 前景层（`sortingOrder = +25`）**，直接覆盖在 **PASS 1 合着的车顶（`sortingOrder = -20`）** 之上形成穿模，而真正的车顶家具（`Zone == 3`）反被藏掉；同理 `SyncEntryLightVisual` 的车内壁灯 `insideOpen` 也须剔除屋顶与炮塔态（仅 `IsLocalInsideCabin || (IsActiveFor && !IsRoofModeActive)`），防止闭顶视角透光。
- **标准实现**：见 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs)、[`RvHudAndUpgradeUI.cs`](../mods/ZedRV/src/RvHudAndUpgradeUI.cs)、[`Rv3DDecorateMode.cs`](../mods/ZedRV/src/Rv3DDecorateMode.cs)、[`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs)、[`Rv3DFurnitureManager.cs`](../mods/ZedRV/src/Rv3DFurnitureManager.cs)、[`ZedRvDirectNet.cs`](../mods/ZedRV/src/ZedRvDirectNet.cs) 与 [`RvRoofTurretSystem.cs`](../mods/ZedRV/src/RvRoofTurretSystem.cs)。

### 15.195 [客机 `TerrainObject` 坐标匹配反向对齐 `terrainObejctGUID`、双仓租约 `clientRev` 防回弹与满包 `DropItemByPlayer` 联机三铁律]（`ZedIndustry v1.1.0` · 2026-12-01）

1. **客机按坐标兜底匹配已有世界物件时，严禁按本地 Key 删改房主字典，必须反向对齐 `obj.objectData.terrainObejctGUID`**：
   - 房主下发快照（如 `MACH_SNAP` / `TREE_SNAP`）里的字典 Key 来自房主端生成的 `terrainObejctGUID`。当客机本地尚未对齐同一 `TerrainObject` 实例的 GUID 时，按 `(AttrId, ZLayer, Dist < 0.45f)` 匹配到对应权威记录后，若客机照搬单机“删除旧 Key、改用本地 `obj` 新 Key 重插入”的老旧档迁移逻辑，会导致客机此后全部发包带错本地 Key 无法被房主识别、且后续房主差分再度按旧 Key 写入，引发同位异 Key 状态永久分裂。
   - **标准做法**：仅在 `!IndustryNetSync.IsClientOnly`（单机/房主迁档）时执行本地重映射；客机一旦按坐标匹配到权威记录，立即执行 `obj.objectData.terrainObejctGUID = legacyRec.MachineKey;`（或 `cand.TreeKey` / `treeKey`）反向对齐本地场景物件 GUID。
2. **房主机器双仓同步需“单人租约互斥 + 双向抑制窗口 + 原生网络序列化重载容器”**：
   - 在房主端维护 `_hostInvLeases`（按 `MachineKey` 互斥且在 `InventoryPanel` 打开前先发 `INV_OPEN` 拿许可），防止房主/客机或多名客机同时改动同一双仓导致刷物吞物；房主接收客机 `BIN_INV_PUSH` 时记录 `LastAckClientRev = clientRev` 并置 `SuppressSyncUntil = now + 0.35f` 防推送反弹，客机在 `HandleClientInvSync` 检测到 `hostLastAck < _clientPushRev && now - _clientLastPushAt < 0.85f` 时暂缓覆盖本地拖放操作；
   - 两端反序列化覆盖必须走 `NetContainerSync.SerializeInventory` / `DeserializeInventory` + `NetItemSync.ReplaceInventoryContents(targetInv, incoming)`，并紧接 `SetOccupyDataDirty()`、`EnsureOccupyData()`、`RefreshTotalItemWeight()`、`NotifyDataChanged(true, null, false)` 与 UI 面板刷新（`RefreshLiveInventoryPanelIfShowing`），否则网格占位与负重计算会错乱。
3. **客机保属性返还与满包溢出掉落严禁裸调 `gc.DropItem`**：
   - 客机收货、无损拆机或 CNC/割胶返还物品需保留 `properties` 与 `durability`（如便携电池余电 `zind_ec_wh`、链锯热与耐久），房主端应通过 `NetContainerSync` 打包为独立载荷（`BIN_GRANT_BUNDLE`）下发至客机；客机收到反序列化的 `ItemData` 后，在 [`IndustryHarvestOverhaul.GivePreparedItemDataToPlayerOrDrop`](../mods/ZedIndustry/src/IndustryHarvestOverhaul.cs#L1301-L1322) 中对客机严格调用 `gc.AddItemToPlayer(item, false)`，失败满包分支改调 `gc.DropItemByPlayer(item, fallbackPos, 0f, 0f, pStand, pZ)` 走原版 `NetItemSync` 拦截同步给房主与全队（切勿让客机直接裸调单机 `gc.DropItem` 产生“幽灵本地掉落物”）。
- **标准实现**：见 [`IndustryPersistence.cs`](../mods/ZedIndustry/src/IndustryPersistence.cs#L264-L384)、[`IndustryNetSync.cs`](../mods/ZedIndustry/src/IndustryNetSync.cs#L1763-L1792)（及 [`2404-2436`](../mods/ZedIndustry/src/IndustryNetSync.cs#L2404-L2436)）与 [`IndustryHarvestOverhaul.cs`](../mods/ZedIndustry/src/IndustryHarvestOverhaul.cs#L1301-L1322)。

### 15.196 [二岛 `ChunkType.Field` 暗藏地面铁路/地下隧道与外圈辐射风暴带联防、`VoxelGlassPanels` 后重雕 2F 通门及旧址搬迁清理职责分离]（`Assembly-CSharp.dll` 实证 · `ZedNemesis v0.7.9` · 2026-12-01）

- **底层机制与实证依据**：
  1. **二岛铁路网（地面双线 + 10 车站 + 地下隧道）与官方保留地标绝大多数隐藏在 `ChunkType.Field` 中**：
     - 仅校验 `scd.chunkType == ChunkType.Field` 无法拦住二岛铁轨——实机玩家存档 `(9,-7)` 即是 `ChunkType.Field`，却在 `SecondIslandSites.DraftMap` 中有 3 个区块压在机场支线 `+` 上，导致铁轨、道砟和电杆横穿自定义 `2×2` 司令部；
     - 经 `Mono.Cecil` + `LibCpp2IL` 实证原版 `Assembly-CSharp.dll` 暴露全部静态精准接口（均为 `static`，可独立 `try/catch` 调用）：
       - `SecondIslandSites`：`DraftGlyph(Vector2Int)`, `IsDraftRailChunk(Vector2Int)`, `IsCorridorChunk(Vector2Int)`, `OwnsSurface(Vector2Int)`, `IsLakeChunk(Vector2Int)`, `IsOuterRing(Vector2Int)`（以及 `'X'/'N'` 核核心、`'S'` 外圈辐射风暴区）；
       - `SecondIslandGenerator`：`IsReserved(Vector2Int)`, `RoadSegmentCrossesCells(MapData, Vector2Int, int, int)`；
       - `SecondIslandRailView`：`HasTrack(Vector2Int)`, `IsStationChunk(Vector2Int)`；
       - `SecondIslandUndergroundRail`：`IsTunnelChunk(Vector2Int)`, `IsLegacyTunnelChunk(Vector2Int)`；
       - `SecondIslandRailNet`：`ChunkNearTrack(Vector2Int, float margin)`；
       - `SecondIslandRadiation`：`IsBuilt`, `Trace`, `ChunkMean(Vector2Int)`。
     - 选址必须按三档平滑退让（Tier 1 `32m` 无辐射 → Tier 2 `14m` 无辐射 → Tier 3 `8m` 极端保底），任何档位都**死守 0 铁路 / 0 车站 / 0 隧道 / 0 地标 / 0 湖泊 / 0 核核心**。
  2. **2F 通门挖空若排在 `VoxelGlassPanels` 之前会被全景玻璃重新填死**：
     - 在 `NemesisVoxelFortressBuilder.StampSingleBuildingIntoChunkGrid` 中，`CarveUpperDoorPassages` 原本在 Step 3 执行，而 Step 5 会生成 2F 全景玻璃幕墙 `VoxelGlassPanels`。必须在 Step 5 玻璃铺设结束后**再次调用 `CarveUpperDoorPassages()`**，同时用蓝图 JSON 的 `"upperDoorPassages"` 统一驱动横向 (`tileY, topEdge`) 与竖向 (`tileX, rightEdge`) 2F 通门挖空及高亮地垫。
  3. **原地翻新清理 (`DestroyLegacyWallObjectsInChunk`) 与跨坐标搬迁清场 (`DestroyAllCitadelObjectsInRelocatedChunk`) 必须职责分离**：
     - `OnChunkInitialized` 是在 `TryBuildCitadelChunk` -> `BuildCitadelSubChunk` **之后** 调用 `DestroyLegacyWallObjectsInChunk` 的！若把 `g.StartsWith("nemesis_")` 写进 `DestroyLegacyWallObjectsInChunk`，原地升版本翻新时会把刚刚写入的 `nemesis_furn_*`/`nemesis_vault_*`/`nemesis_pwr_*` 连根拔掉；只有确认属于**已移除旧址**的延迟清场（`RestoreRelocatedOldCitadelChunk` + `DestroyAllCitadelObjectsInRelocatedChunk`）才可移除非 `isPlayerBuilt` 的 `nemesis_*` 与 `surfaceTileDataList` 并重绘返还铁轨，且全程受 `HasAnyPlayerBuiltObject(cd)` 第一道门禁保护玩家自建家具。
- **标准实现 (`ZedNemesis v0.7.9`)**：见 `build_iron_voxel_fortress_models.py`、[`NemesisVoxelFortressBuilder.cs`](../mods/ZedNemesis/src/NemesisVoxelFortressBuilder.cs)、[`NemesisCitadelLayout.cs`](../mods/ZedNemesis/src/NemesisCitadelLayout.cs) 与 [`NemesisIronCitadel.cs`](../mods/ZedNemesis/src/NemesisIronCitadel.cs)。

### 15.197 [原版 `VehicleInspectionPanel` 53.5px 死框与 `UIFontPolicy` 0.5 秒兜底切矢量字体导致超行文本闪失/强裁切陷阱]（`resources.assets` + `GameAssembly.dll` 反汇编实证 · `ZedRV v2.1.7` · 2026-12-01）

- **底层机制与实证依据**：
  1. **原版车况描述框预制体空间极紧凑**：
     - 解析 `ZEDZONE_Data\resources.assets` 中 `VehicleInspectionPanel` 预制体层级实证：`VehicleBasicDescription`（`RectTransform`）尺寸仅为 `278×64.5 px`（`pos=(0, 179.6)`），子节点 `DescriptionText` 尺寸为 `(-20, -11)`（净显示区域仅 **`258×53.5 px`**），且默认 `fontSize=8`、`bestFit=false`、`verticalOverflow=Truncate(0)`、字体为像素字体（`PixelFont`）。原版普通车 5~6 行文本已接近极限，模组替换较长载具名并额外追加水电/状态行后，会被窄框折行并撑至 7~9 行。
  2. **`UIFontPolicy.LateUpdate` 定时 `0.5s` 扫描引发延迟闪切与强裁切**：
     - 反汇编 `GameAssembly.dll` 中 `UIFontPolicy::get_VectorMode`（`VA=0x180B53BE0`）、`Apply`（`VA=0x180B50FD0`）、`ShouldOverflow`（`VA=0x180B535F0`）与 `LateUpdate`（`FALLBACK_SCAN_INTERVAL = 0.5f`）实证：游戏默认 `VectorMode = true`（`GameSettingsData.uiFontVectorBool`），当打开全新实例化的 `VehicleInspectionPanel` 时，首 `0.5~1.0s` 内仍是像素字体暂显全部内容；随后 `LateUpdate` 扫到该 `Text`，切换为 `VectorFont`、按 `0.690608f` 重设行距并把旧 `verticalOverflow`（`0=Truncate`）记入 `UIFontSwapMark.originalVerticalOverflow`。同时 `ShouldOverflow` 会检查文本框实时渲染高度是否落入「仅超出一行微小余量（约 `0.6 * fontSize + 1 = 5.8px`）」——一旦多行撑高远超阈值，便判定超出过多而**强行置回 `Truncate`**，造成打开约 1 秒后文本突然闪跳重排或截断消失。
- **标准解法（`ZedRV v2.1.7` 补丁方案）**：
  1. **按单实例自适应撑高描述框并还原非目标载具**：按 `panel.GetInstanceID()` 首次捕获原版 `VehicleBasicDescription` / `VehicleConditionUIBG` / `VehicleConditionUI` / `DescriptionText` 坐标尺寸及 `verticalOverflow`；查看房车时平滑将 `VehicleBasicDescription` 扩高 `26px`（同步下收 `VehicleConditionUIBG` 与微下移 `VehicleConditionUI` 避免遮挡部件图）并把额外水电信息压缩为窄框内不折行的紧凑单行（如 `电量: .../Wh | 净水: .../L`）；查看普通车或机甲复用实例时全量恢复原版布局与 `UIFontSwapMark`。
  2. **主动即时对齐 `UIFontPolicy` + `Update` 轻量守护**：写入房车文本后立刻先设 `desc.verticalOverflow = VerticalWrapMode.Overflow`（防止 `UIFontPolicy.Apply` 捕获成 `Truncate`），若 `UIFontPolicy.VectorMode == true` 当帧主动调用 `UIFontPolicy.Apply(desc)`（后续 `0.5s` 定时扫描见已是 `VectorFont` 即跳过，彻底消除延迟跳变），再锁定 `UIFontSwapMark.forceOverflow = true`、`originalVerticalOverflow = Overflow`、`enabled = true` 并刷新脏标记；辅以 `[HarmonyPatch(typeof(VehicleInspectionPanel), nameof(VehicleInspectionPanel.Update))]` 极轻量守护（实测 `152/152 BINARY_HARMONY_GATE_PASSED`），一旦被外部逻辑重置立即防抖（`0.15s`）修复。
- **标准实现**：见 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs#L668-L930)。

### 15.198 [传送带推人 `UpdateMoving`/`extraVelocity` 反馈锁死坑、`ApplySightColor` 保留 Alpha 设备透视法及地面掉落物双轨上带规程]（`GameAssembly.dll` 反汇编 + `Mono.Cecil` 实证 · `ZedIndustry v1.1.1` · 2026-12-01）

- **底层机制与实证依据**：
  1. **`BasicCharacterController.UpdateMoving` 对 `extraVelocity` 的叠加放大导致传送带逆行锁死**：
     - 经 `GameAssembly.dll` 反汇编 `BasicCharacterController::UpdateMoving` (`VA=0x180D93750`) 与 `get_realMoveSpeed` (`VA=0x180D9B630`) 实证：引擎每帧先用 `Vector2.SmoothDamp(rb.velocity, movementInput * realMoveSpeed * ..., 0.05f)` 计算角色自主步行期望速度，随后直接加上字段 `extraVelocity` 并执行 `Lerp(0)` + `rb.velocity` 赋值。若传送带在 `Update()` 里既不断改写 `c.extraVelocity` 又同时向 `rb.velocity` 累加，下一帧 `SmoothDamp` 会以受推后的 `rb.velocity` 作为起点叠加更多 `extraVelocity`，导致逆行净速度几乎归零。
     - **标准做法**：将 [`IndustryConduitSystem.TickBeltCharacterPush`](../mods/ZedIndustry/src/IndustryConduitSystem.cs#L3440) 迁至 [`ZedIndustryPlugin.LateUpdate`](../mods/ZedIndustry/src/ZedIndustryPlugin.cs#L396)（位于全部角色 `UpdateMoving` 之后执行），彻底禁止写入 `c.extraVelocity`，直接按 `c.realMoveSpeed` 与 `c.movementInput` 合成无累积目标速度作用于 `rb.velocity`（逆行保留 >= 45%~70% 移速）。
  2. **`TerrainObject.ApplySightColor` 仅写 RGB 保留 Alpha 通道，支持无冲突设备透视与 `GUIStyle` IL2CPP 裁剪警戒**：
     - 反汇编 `TerrainObject::ApplySightColor` (`VA=0x1805DB1A0`) 证实该方法读 `sr.get_color` 后仅覆盖 `r/g/b` 分量并原样保留 `[rax+0Ch]` (`color.a`)，而 `UpdateAlpha` (`VA=0x1803FFEA0`) 已为空函数 (`ret 0`)。因此直接在 [`UpdateWrenchEquipmentTransparency`](../mods/ZedIndustry/src/IndustryConduitSystem.cs#L3532) 修改 `sr.color.a` 并联动 [`IndustryMachineAnimator.SetVisualAlphaMul`](../mods/ZedIndustry/src/IndustryMachineAnimator.cs#L64) 即可令高大设备及多图层动画丝滑透视而不破坏视野明暗，且必须排除未完工蓝图。
     - 另经 `Mono.Cecil` 门禁实证：`UnityEngine.GUIStyle.set_fontStyle` 在 Unity 2023.1.18f1 IL2CPP 下已被裁剪（调用必触发异常），绘制在途叠堆 `×数量` 角标仅用 `fontSize` + 1px 黑色描边 `GUIStyle` 即可。
  3. **地面 `BasicItem` 上传送带必须分流「安全无损吸入」与「复杂物物理搬运」，且禁用已删除类型/实例调法**：
     - 通过 `Mono.Cecil` 核实：`ItemType` 枚举不含 `Armor`（完整需排除的带状态大类为 `RangedWeapon`, `MeleeWeapon`, `Clothing`, `FaceMask`, `Cloak`, `Backpack`, `Container`, `Magazine`, `Deployable`），`ItemData` 需额外检 `inventoryData == null`、无涂装/贴花/密码锁；且 `ZedZone.Net.NetItemSync.HostTryGetNetId` 与 `HostForcePushItemUpdate` 均为**静态方法**，不可经 `NetItemSync.instance` 调用（编译 `CS0176`）。
     - 吸空地面物品时，房主端先 `NetItemSync.HostReleaseGroundItem(data)` 再 `GameController.RemoveItemFromGround(bi)`；复杂装备则物理更新坐标与 `data.position`/`positionAry` 并节流调 `bi.EnsureRegisteredInChunk()`。
- **标准实现**：见 [`IndustryConduitSystem.cs`](../mods/ZedIndustry/src/IndustryConduitSystem.cs#L2567)（[`CoalesceTransitItems`](../mods/ZedIndustry/src/IndustryConduitSystem.cs#L2567) / [`TickBeltGroundItems`](../mods/ZedIndustry/src/IndustryConduitSystem.cs#L2646) / [`TickBeltCharacterPush`](../mods/ZedIndustry/src/IndustryConduitSystem.cs#L3440) / [`UpdateWrenchEquipmentTransparency`](../mods/ZedIndustry/src/IndustryConduitSystem.cs#L3532) / [`DrawTransitStackBadges`](../mods/ZedIndustry/src/IndustryConduitSystem.cs#L4329)）、[`IndustryMachineAnimator.cs`](../mods/ZedIndustry/src/IndustryMachineAnimator.cs#L64) 与 [`ZedIndustryPlugin.cs`](../mods/ZedIndustry/src/ZedIndustryPlugin.cs#L396)。

### 15.199 [猎坦雷达 `IsHiddenFromPlayer`/`zLevel` 漏怪陷阱、新版尸潮槽位扫漏、`GUIStyle.set_richText` IL2CPP 裁剪及自建音源必须联动 `AudioController` 混音组]（`GameAssembly.dll` 反汇编 + `Mono.Cecil` 实证 · `ZedTitanMech Stage 2B-38` · 2026-12-01）

- **底层机制与实证依据**：
  1. **`BasicCharacterController.get_IsHiddenFromPlayer` 在屏幕外与视野锥外恒返 `true` 且 `characterData.zLevel` 与载具乘员常见脱节**：
     - 经 `GameAssembly.dll` 反汇编 `BasicCharacterController::get_IsHiddenFromPlayer` (`VA=0x180D9A1F0`) 实证：除 `previewMode != 0` 返回 `false` 外，只要目标处于屏幕框外 (`isOnScreen == 0`) 即直接返回 `true`；在屏内但不在直视视野 (`inSight == 0`) 时则读取 `hideOutsideSightFlag`（怪物在墙体/掩体后或载具背面同样返 `true`）。因此雷达或全图索敌**严禁**检查 `ch.IsHiddenFromPlayer`。
     - 同时，新版批处理/休眠尸潮在 `HordeZombieManager.s_instance` 中按活跃槽位管理（当 `GetController(slot)` 为 `null` 或 `hzActive == false` 时，不能依赖 `gc.characterList`）；雷达须兼扫 `gc.characterList` + `gc.aiList` + `HordeZombieManager.s_instance`（按 `activeSlotCount` 遍历 `GetActiveSlot(k)`，跳过 `HzState.Pooled(0)` / `Dying(5)`，用 `GetSlotZLevel(slot)` 与 `GetController(slot)` 去重，严禁直接读取 `.instance` 懒单例），楼层对比统一以 `Mathf.Abs(ch.standVz - myVz) <= 1` 为准，且超上限 (`96`) 时按 Boss/距离排序截断。
  2. **自建 2D `AudioSource` 须绑定原版混音器并乘算 SFX 倍率，且 `GUIStyle.set_richText` 已被 IL2CPP 裁剪**：
     - 模组自主创建 `AudioSource` 若未配置 `outputAudioMixerGroup = AudioController.instance?.audioSource?.outputAudioMixerGroup` 且未乘以 `GameController.soundVolume` 与 `AudioController.CategoryVolume(AudioCategory.Sfx)`，玩家拉低游戏内「音效音量」滑条时模组音频仍会满音轰鸣；所有常驻循环通道 (`volume * scale <= 0.001f`) 须立刻 `.Stop()` 以免空耗。
     - 实机 `Mono.Cecil` 安全门禁再次抓获：`UnityEngine.GUIStyle.set_richText(Boolean)` 在 Unity 2023.1.18f1 IL2CPP 下已被裁剪，禁止手动赋值（继承 `GUI.skin.label` 默认即可安全渲染富文本）。
- **标准实现**：见 [`TitanReconRadarHud.cs`](../mods/ZedTitanMech/src/TitanReconRadarHud.cs)、[`TitanAudioSettingsUI.cs`](../mods/ZedTitanMech/src/TitanAudioSettingsUI.cs)、[`TitanMechAttachment.cs`](../mods/ZedTitanMech/src/TitanMechAttachment.cs) 与 [`ZedTitanMechPlugin.cs`](../mods/ZedTitanMech/src/ZedTitanMechPlugin.cs)。

### 15.200 [管带入口判空漏校验单格上限导致单格塞爆、主线程全量写缩进 JSON 周期顿卡及默认区块矿脉无端落盘]（真实老存档剖析实证 · `ZedIndustry v1.1.2` · 2026-12-01）

- **底层机制与实证依据**：
  1. **`HasTransitAtEntrance` 只检入口 `Progress < 0.45f`，漏检单格总容积会导致末端堵死后无限塞货**：
     - 对真实玩家老存档 `72eac6b9-1782-433d-889a-cc2a9ba8cbb7.json`（`461,730 bytes`）实测查明：全图 `111` 格管带共有 `1,080` 件在途物品，其中 **`1,065` 件全堆在单独 1 格物流管 (`GridX=-809, GridY=-1750, Z=0`)**。原因是末端堵车停在 `Progress = 0.88f >= 0.45f` 时，旧逻辑仅查 `!HasTransitAtEntrance` 而未限死 `CountTransitOnCell < MAX_TRANSIT_PER_CELL`，致使后方货品持续钻入同一个堵死格，叠加每帧 $O(N^2)$ 全表查重和堵死货每帧重跑 96 步 BFS（`new HashSet/Queue`），拖垮帧率。
     - **标准做法**：所有跨格前进、接口交接与抽取统一走 `CanEnterTransitCell`（同时卡死 `Count < MAX_TRANSIT_PER_CELL` 且 `!HasAtEntrance`）；以帧内 `_transitCellStats` 维持 $O(1)$ 查询；将 `CoalesceTransitItems` 改写为严格 $O(N)$ 两遍哈希压缩；为无法送出的末端堵车货加上非序列化 `[JsonIgnore] NextRouteCheckAt` 错峰休眠间隔（`0.20~0.35s`）并复用静态 BFS 容器与同帧方向缓存 `_pipeBfsFrameCache`。
  2. **主线程高频 `WriteIndented = true` 全量落盘与未勘探默认矿脉入库造成定时顿卡与存档暴肥**：
     - 主线程每 `5s` 执行一次 `WriteIndented = true` 全量 JSON 序列化并同步覆盖磁盘，加上 `TryPopulateChunk` 将每经过一个区块生成的未勘探满储量默认 `ChunkDepositRecord`（实测 `228` 条里占 `227` 条）全写进持久化，引起每隔几秒的 `50~87ms` 主线程卡顿与数百 KB 无效体量。
     - **标准做法**：默认闭合 `WriteIndented = false`，日常定时保存（放宽至 `35s`）、关面板及拆机改调 `SaveIfDirtyAsync()` —— 在主线程完成纯内存 `CloneStoreSnapshot` 深拷贝与 `Application.persistentDataPath` 路径拼接后，交由 `ThreadPool` 持纯 `_diskWriteLock` 写入（严禁后台线程调用任何 Unity API，且 `ResetSession` 递增 `_saveEpoch` 防异步滞后覆盖），原版保存/自动保存/退游戏 Hook 仍保留同步 `SaveCurrentWorld()` 保底；同时通过 `IsDepositWorthPersisting` 仅持久化已勘探或已消耗储量的矿床，并在读档 `EnsureLoaded` 时自动清除冗余默认矿脉及触发首帧合堆清理。
- **标准实现**：见 [`IndustryPersistence.cs`](../mods/ZedIndustry/src/IndustryPersistence.cs#L253-L521)、[`IndustryWorldGen.cs`](../mods/ZedIndustry/src/IndustryWorldGen.cs#L356-L396)、[`IndustryConduitSystem.cs`](../mods/ZedIndustry/src/IndustryConduitSystem.cs#L2623-L3110) 与 [`ZedIndustryPlugin.cs`](../mods/ZedIndustry/src/ZedIndustryPlugin.cs#L357-L362)。

### 15.201 [移动载具内部交互锚点必须于 `LateUpdate` 同步、宽墙交互纯空气脚印 + 旋转动态热区及驾驶离座/回座安全回滚规范]（`ZedRV Stage 5.12` 实证 · 2026-12-01）

- **核心实战铁律**：
  1. **移动载具内交互锚点若仅在 `Update` 同步会产生 1 帧漂移，必须跟随后级 `LateUpdate` 角色吸附同步**：
     - 车内玩家在 `LateUpdate` 中按地板投影坐标实时锁紧随车位移（`SnapPlayerToCurrentBp`）；若门、前墙通道、控制台或车顶机枪塔等静态交互锚点只在 `Update()` 更新位置，车辆巡航加速或转向时玩家与交互锚点坐标之间始终差 1 帧车速位移，极易造成高速巡航下脚下交互卡闪烁或丢失。
     - **标准做法**：将活动交互锚点的 `transform.position` 与基于车体朝向投影动态估算的 `cursorClaimHalfExtent`（`SyncPassageDynamicClaimHalf`）拆成轻量的 `SyncLiveAnchorTransformsOnly`，在 `TickLateUpdate` 紧随角色坐标锁定之后即刻执行一次对齐；且对应 `footprintAnchor` 须置于车厢内侧纯空气区（如 `wallY + 0.14f, FloorZ`），防止被车体前墙外侧射线截断。
  2. **宽幅连接墙交互滑轨须“远居中防抢焦点、近宽滑跟人走”并校验 `fatigue` 正向语义**：
     - 前隔断墙旁若紧邻侧车门与壁挂终端，平时必须将前墙锚点滑轨收窄在墙面中段，仅当玩家走近前墙（`LocalBpPos.y <= wallY + 0.34f`）时放宽横向贴合范围，避免在门边/终端边误触返回驾驶室。
     - 复查载具内部家具回血回精时切记对齐 `15.57` 铁律：**`CharacterStatusData.fatigue` 为正向精神满值 (`maxFatigue`)**，沙发坐姿、床铺小憩、地毯与多肉互动全部应向 `st.maxFatigue` 正向递增（切忌当作疲劳累积值去减到 `0`）。
  3. **驾驶座离座进舱与前墙回座必须自带失败回滚与占座守卫**：
     - 从驾驶座切入 3D 车舱前应复用 `PlayerWaypoint`/记忆目的地联合解析巡航路线（避免因原版 `ap.destination` 尚未同步赋值就错退成扩张舱），未启航时主动归零油门/转向并拉手刹驻车，且落脚点先走 `IsWalkableAndUnblocked` 防卡家具；
     - 从前墙回座时须先检查多人占座（`driverCharacterController != null && != player`），优先调 `_vehicle.PlayerGetInVehicle(null)` 初始化内部驾驶状态再兜底 `player.GetInVehicle(_vehicle)`；若单机未能成功进座，立即回滚还原玩家进 3D 车厢及续接巡航，绝不将人丢在车外马路上。
- **标准实现**：见 [`RvDashboardHud.cs`](../mods/ZedRV/src/RvDashboardHud.cs)、[`RvManager.cs`](../mods/ZedRV/src/RvManager.cs#L255-L280)、[`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs#L767-L1109)、[`Rv3DFurnitureManager.cs`](../mods/ZedRV/src/Rv3DFurnitureManager.cs#L1865-L1898) 与 [`RvFurnitureSystem.cs`](../mods/ZedRV/src/RvFurnitureSystem.cs#L1397-L1410)。

### 15.202 [二岛 `SecondIslandRadiation.BuildMaskCoroutine` 异步未就绪选址漏检与 `BandSigned`/`CoreTerm` 解析法 × 跨模组 `ZedIndustry` `TickBackfillScan` 往自建基地刷野生树矿的 `"zind_pop_v1"` 零耦合隔离]（`GameAssembly.dll` 汇编 + 真实玩家 `.chunk` 实证 · `ZedNemesis v0.7.10` · 2026-12-02）

- **底层机制与实证依据**：
  1. **`SecondIslandRadiation.IsBuilt` 在 `MapController.LoadMapData` 时机恒为 `false`，直接依赖 `ChunkMean` 必然漏检辐射区**：
     - 经 `GameAssembly.dll` 反汇编 `SecondIslandRadiation`（`BandSigned @ 0x18189D6F0`、`ComputeMask @ 0x18189E530`、`CoreTerm @ 0x18189F920`、`BuildMaskCoroutine`）并核查实机日志及玩家存档 `a5ebaaea-88bb-4bad-a9b8-a8f83adf73a2_i2.json` 实证：`BuildMaskCoroutine` 在贴图协程阶段异步跑完后才置 `SecondIslandRadiation.IsBuilt = true`；在 `OnMapDataLoaded` / `GenerateWorldPlan` 选址时 `IsBuilt == false`，且 `SecondIslandSites.IsOuterRing` 仅拦最外 1 格、`DraftGlyph == 'S'` 不含内地辐射带。真实北辐射带从 `py > 372m`（即 `cy >= 3` 起）一直向北铺展，叠加 `WarpAmp = 190m` 噪声舌和 `EdgeSoft / 2 = 40m` 过渡边，实机存档 `(-12, 5)` 的 `BandSigned` 高达 `+60m .. +252m` 而未被拦住；
     - **标准做法**：直接调用游戏导出的纯静态零状态成员（已随 `Mono.Cecil` 核实均 `Static=True, Pub=True`）：`SecondIslandRadiation.CoreTerm(px, py)`（拦截核核心 `> 0.001`，含 520m 核心圈）、`BandSigned(px, py)`、`StormFbm(px, py, MaskSeed(mapId))`、`WarpAmp` 与 `EdgeSoft`，对候选区块采样 9 点（四角+四边中点+中心）评估最大解析值，严守 `maxBandSigned <= -halfEdgeSoft` 与 `maxStormSigned <= -(halfEdgeSoft + radBufferMeters)`，无需等待任何协程即可在世界规划第 0 帧零漏检避开辐射带与核核心。
  2. **`ChunkType.Field` 且未写原版 `buildingTileDataList` 的模组据点会被 `ZedIndustry.IndustryWorldGen` 事后强塞野生树矿**：
     - 解析玩家真存档 `a5ebaaea` 4 个 `.chunk` protobuf 与 `LogOutput.log` 实证：原版树木（`attrId=0/1`）在院内 `[18..174]×[18..174]` 为 `0`，但 `ZedIndustry` 的 [`IndustryWorldGen.TickBackfillScan`](../mods/ZedIndustry/src/IndustryWorldGen.cs#L19-L45) 每 `1.25s` 扫一次完成初始化且 `chunkType == Field` 的区块，误判大院广场与建筑内部为荒野，事后刷入 `16` 个 `zind_nat_*` 高大橡胶树 (`889620`)、铁木树 (`889621`) 与岩矿 (`889601/889602/889605`)；
     - **零耦合标准解法**：`IndustryWorldGen.TryPopulateChunk` L165 首道入口检查 `chunk.GetProperty("zind_pop_v1") == "1"`；自建独立基地无需跨 DLL 引用或改动 `ZedIndustry`，只需在建块与初始化/入场巡检写入 `cd.SetProperty("zind_pop_v1", "1")`（在搬迁还原还回荒野 `RestoreRelocatedOldCitadelChunk` 时同步清空 `""`），配合双坐标（`localCoordinate` + `FloorToInt(localPosition)` 对 `zind_nat_*` 加 `±1` 格容差）、`DetachAndDestroy` 清残余及老档保留保护（跳过 `IsProtectedNemesisFixtureGuid` / 尸体 `230` 与 `isPlayerBuilt`，并在 `PlaceCustomBuildingInteriorsForSubChunk` 提前占位防重叠）彻底闭合。
- **标准实现 (`ZedNemesis v0.7.10`)**：见 [`NemesisIronCitadel.cs`](../mods/ZedNemesis/src/NemesisIronCitadel.cs)（`EvaluateSecondIslandChunkRadiation`、`IsSecondIslandChunkForbidden`、`DestroyResidualWildPropsInCitadelChunk`、`SweepResidualWildTreesAndOresInSite`）与 [`NemesisCitadelLayout.cs`](../mods/ZedNemesis/src/NemesisCitadelLayout.cs#L252-L272)。

### 15.203 [原版未放出/关键词误匹配材料坑、跨模组联机空投载具幽灵车禁区及含竖线分号持久串 Base64 防撕裂协议]（`codex_data.json` 实证 + 双模组联合验证 · `ZedTitanMech Stage 2B-39` · 2026-12-02）

- **核心陷阱与实证依据**：
  1. **原版 `ItemType.Material` 内含未开放测试品与主线唯一道具，配方解析不可盲写硬 ID 或宽泛关键词回退**：
     - 核查 `codex_data.json` 确认：
       - `ID 1082`（工业电机）为纯粹半成品（`genRoom=False, genField=False, recipes=[], 拆解/怪物/地形=0`）；
       - `ID 1078`（谐波减速器）为 `genRoom=False, unlockByDefault=False` 且在任何 `techNodes`、技能解锁列表、家具拆解与怪物掉落中均无产出来源；
       - `ID 86`（高功率供电模块）仅作 Boss/特殊装置限定，`ID 1093`（共振核心）为孤品饰品；
       - 按 `"汽油"` 关键词扫描 `ItemType.Material` 会首命中 `ID 41`（便携式汽油发电机，主线修船唯一关键物）。
     - **标准做法**：仅采用具备明确 `genRoom=True`、`unlockByDefault=True`（如 `1081` 压缩机零件、`1060` 燃烧组件、`1061` 电击组件、`67` 高压气罐、`7` 火药、`60` 压力传感器、`85` 电瓶）或广泛生物产出的材料；且在 `FindByKeywords` 模糊匹配中必须挂黑名单剔除未放出测试品与剧情孤品（`{41,42,86,1070,1078,1082,1093}` 及 `2000..2014`）。
  2. **联机客机切忌直接本地 `Spawn` 载具/机甲或直传未编码的 `inventoryId` 字符串**：
     - 客机本地调 `DeployAirliftedMechAt` 或沙盒 `SpawnTitanMechWithLoadout` 只会造出没有全网 `NetId` 的单机幽灵车；且机甲 `inventoryId` 内含 `|`（`|V=...|T=...`）与 `;`（弹药仓列表），直接拼接以 `:`, `~`, `|`, `;` 作为分隔符的分片网包必然造成解码错位截断。
     - **标准做法**：客机空投载具一律先发 `AD_MQRY` 查询房主全机库 -> `AD_MCALL` 请房主上锁并扣出区块托管（`_hostMechEscrows` 含 25 秒掉线超时自动安全落地防吞）-> 触地发 `AD_MDROP` 由房主调 `DeployAirliftedMechAuthoritative` 单端生成/迁址并结算唯一 AoE 伤害，其余玩家通过 `AD_MVIS` + `"titanfall_fx"` (`visualOnly: true`) + `"TP"` 同步双天鹤 3D 涂装观演及落地；所有内嵌分界符的 `inventoryId` 统一经 UTF-8 Base64 传输。
- **标准实现**：见 [`TitanModularCatalog.cs`](../mods/ZedTitanMech/src/TitanModularCatalog.cs)、[`TitanNetSync.cs`](../mods/ZedTitanMech/src/TitanNetSync.cs)、[`TitanMechManager.cs`](../mods/ZedTitanMech/src/TitanMechManager.cs)、[`TitanMechAttachment.cs`](../mods/ZedTitanMech/src/TitanMechAttachment.cs)、[`TitanMechAirdropBridge.cs`](../mods/ZedTitanMech/src/TitanMechAirdropBridge.cs)、[`TitanFactoryUI.cs`](../mods/ZedTitanMech/src/TitanFactoryUI.cs) 与 [`AETerminalAirdrop.cs`](../mods/AETerminal/src/AETerminalAirdrop.cs)。

### 15.204 [`MapController.<InitChunk>` 先实例化自然树才走 `BasicChunk.Init` 的时序陷阱，与场景 `TerrainObject`/`BasicBuilding` 全挂于 `cd._terrainObjectParent`/`cd._buildingParent` 而非 `BasicChunk` 子节点的父节点错位]（`GameAssembly.dll` 反汇编 + `Player.log` + 真存档实证 · `ZedNemesis v0.7.11` · 2026-12-02）

- **底层机制与实证依据**：
  1. **`MapController.<InitChunk>d__597.MoveNext` 先调用 `InitTerrainObjects` 后才调 `BasicChunk.Init`，全新未存盘区块若等到 `BasicChunk.Init` 才改写 `ChunkData` 已太晚**：
     - 经 `GameAssembly.dll` 反汇编 `MapController+<InitChunk>d__597.MoveNext` 实证，区块场景化的真实顺序为：`ChunkData.BeginLayerInitRound()` -> `ChunkData.InitTerrainObjects()` / `InitMonsters()` / `InitGroundDecals()` / `InitBuildings()` / `InitVehiclesIncremental()` -> `ChunkData.MarkInstantiatedLayers()` -> 最后调用 `BasicChunk.Init()`；
     - 由于不能对返回引用类型 `ChunkData` 的 `MapController.GenerateChunk(Vector2Int)` 挂载 Harmony 补丁（IL2CPP 下抛 `COMException 0x80004005`），对首次生成尚未落盘的新区块（`LoadChunkData` 返回 `null`），仅靠 `BasicChunk.Init` Prefix 才清理 `cd.terrainObjectList` 与写入自定义建筑，只能阻止之后重新读盘时的重刷，当次刚生成的 200+ 棵原版树 `1(Clone)` 早已在 `InitTerrainObjects` 中实例化为场景活体，且我方静态储物柜/发电机首帧也来不及由原生流程实例化；
     - **标准做法**：对零参数无返回值且通过二进制门禁的 `ChunkData.BeginLayerInitRound()` 挂载 Harmony Prefix，在 `InitTerrainObjects` 执行前完成 `ChunkData` 改造；同时 `BasicChunk.Init` 仍保留作为二次自检与视觉/网格绑定收尾。
  2. **所有场景 `TerrainObject` 与 `BasicBuilding` 均不挂在 `BasicChunk` 子树下，调用 `chunk.GetComponentsInChildren<TerrainObject>` 永远返回 `0` 个**：
     - 经反汇编 `TerrainObjectSpawner.SpawnImmediate` 与 `Player.log` 实证，场景中实例化的全部 `TerrainObject` 实际挂在 **`ChunkData._terrainObjectParent`**（层次路径 `GlobalTerrainObjectsParent/TerrainObjectParent_{cx}_{cy}`）并登记于 **`ChunkData.terrainObjectListTemp`**；原版 `BasicBuilding` 挂在 **`ChunkData._buildingParent`**。`BasicChunk` 自身子树下没有这些对象，故 `chunk.GetComponentsInChildren<TerrainObject/BasicBuilding/TerrainObject_BossArena>(true)` 恒为空数组，导致搬迁还原、老档升级与残树清场全部失灵；
     - **标准做法**：统一通过真实父节点收集（优先直读私有/托管字段 **`cd._terrainObjectParent`** 与 **`cd._buildingParent`**，切忌访问 getter 属性 `cd.terrainObjectParent` 以免为空区块触发懒创建游离 `GameObject`），合并 `cd.terrainObjectListTemp` 及 `chunk` 兜底并用 `Pointer` 去重；销毁前同步调用 `cd.RemoveTerrainObjectFromTemp(to)` 与 `to.DetachAndDestroy()`；原版自然植被/岩石过滤优先查询 `MapController.instance?.IsNaturalFieldTerrainObject(attrId)`，并严格保留 `isPlayerBuilt == true` 跳过保护。
- **标准实现 (`ZedNemesis v0.7.11`)**：见 [`ZedNemesisPlugin.cs`](../mods/ZedNemesis/src/ZedNemesisPlugin.cs#L1525-L1530)（`OnChunkBeginLayerInitRoundPrefix`）与 [`NemesisIronCitadel.cs`](../mods/ZedNemesis/src/NemesisIronCitadel.cs#L1278-L2484)（`CollectTerrainObjectsInChunk`、`DestroyAllCitadelObjectsInRelocatedChunk`、`DestroyVanillaSpawnTriggersInChunk`、`DestroyLegacyVanillaBuildingsInChunk`、`DestroyLegacyWallObjectsInChunk`、`IsVanillaWildTreeOrRockAttrId`、`CleanResidualIndustryPropsInChunkData`、`DestroyResidualWildPropsInCitadelChunk`）。

### 15.205 [仅看 `genRoom=true` 误选 `ID 60 压力传感器` 卡死纯原版的陷阱：`hiddenItem=true` 会在 `ItemManager.Init` 硬拦截全部房间搜刮]（`GameAssembly.dll` 反汇编 + `codex_data.json` 实证 · `ZedTitanMech v2.3.4` · 2026-12-02）

- **坑点成因与底层实证**（修正 `### 15.203` 将 `ID 60` 列为可用原版材料的误判）：
  1. 表面上看，原版 `ID 60 压力传感器` 在 `codex_data.json` 中带有 `genRoom = true` 与一个高级工作台合成配方（`铜丝 13 × 1 + 铁块 8 × 1`），看似可搜刮；
  2. 但实际同时具备 **`hidden = true`、`unlockByDefault = false`**，且在 `techNodes`（全部 19 项）、`skills`（全部 100 项）、`terrainObjects.outputs`、`items.disassemble` 与 `monsters.loot/slaughter/rateLoot` 中均为 **`0` 出处**；
  3. 经 `GameAssembly.dll` 反汇编证实：`ItemAttr.hiddenItem`（偏移 `+0x88`）在 **`ItemManager.Init @ 0x181569668`**（`cmp byte ptr [rsi+88h], 0; jne 0x1815696FE`）、**`ItemManager.RefreshLootWeightCacheIfNeeded @ 0x18156BF27`** 与 **`ItemManager.GetEligibleLootAttrsByType @ 0x18155E1EC`** 中均先于 `generateItemInRoom (+0xD0)` 执行一刀切拦截——只要 `hiddenItem == true`，即便 `genRoom == true` 也**绝对不会加入 `lootItemList` / `lootItemList_Room`**；而 `TechNodeManager.IsItemUnlocked @ 0x1804D03B0` 又先查 `unlockByDefault (+0xD8)` 与已解锁集合，导致纯原版玩家既搜不到也做不了，直接卡死总装龙门架与部件制造。
- **硬性选料标准**：今后挑选任何原版材料用于玩家核心主线/蓝图，**绝不能只看 `genRoom=true`**，必须满足以下三者之一（经全表核查确认）：
  1. `hiddenItem == false && genRoom == true`（如 `85 电瓶`、`29 精密零件`、`13 铜丝`、`65 灯泡`）；
  2. `unlockByDefault == true` 且全部配方子材料可获得（如 `66 合金板材`、`67 高压气罐`、`1060 燃烧组件`、`1061 电击组件`、`1081 压缩机零件`）；
  3. 有真实且生效的科技节点/激活技能树解锁、或实体地形/拆解/怪物产出（如 `59 金属板材` 有 Skill 600 与地形输出、`61 机械元件` 有 Skill 620/Tech 250 及 11 地形/8 拆解/4 怪物、`64 合金零件` 有 `unlockByDefault=True` 及拆解/怪物、`1050~1053` 有实装怪物屠宰掉落）。
- **标准修正 (`ZedTitanMech v2.3.4`)**：见 [`TitanModularCatalog.cs`](../mods/ZedTitanMech/src/TitanModularCatalog.cs#L225-L456) 与黑名单 `IsForbiddenFallbackMaterialId`（L1000 加入 `id == 60`）。

### 15.206 [Unity 2023 IL2CPP 裁剪 `Canvas.set_pixelPerfect` / `Font.GetDefault()`、原生独立 uGUI 与 IMGUI 拦截盾共享 `GraphicRaycaster`/`EventSystem` 冲突，以及商店兜底表 `hidden=true` 与高声望倒卖刷钱陷阱]（Stage-2 Cecil + `codex_data.json` 实证 · `ZedNemesis v0.8.0` · 2026-12-02）

- **底层机制与实证依据**：
  1. **Unity 2023 IL2CPP 裁剪 `Canvas.set_pixelPerfect` 与 `Font.GetDefault()`（脱离进程时 `Color..cctor` 亦不可脱机跑）**：
     - 经 `build_nemesis.ps1` Stage-2 `Mono.Cecil` 安全门禁实证，`UnityEngine.Canvas::set_pixelPerfect(Boolean)` 与 `UnityEngine.Font::GetDefault()` 在游戏 `GameAssembly.dll` 中均无保留本机符号（`STRIPPED_UNITY_CALLS=2`）；同时构建自定义 uGUI 控件应避免先 `AddComponent<RectTransform>()` 再 `AddComponent<Image>()`；
     - **标准做法**：直接省略 `Canvas.pixelPerfect`（默认即 `false`），字体优先取 `ToolSelectPanel.GetFont()` 并以 `Font.CreateDynamicFontFromOSFont` 动态中文备选字体兜底；离线校验剧本读取含 `UnityEngine.Color` 静态构造成员的程序集时应直接用 `Mono.Cecil` 解析 IL，切勿触发含 IL2CPP 原生依赖的 `.cctor()`。
  2. **原生独立 uGUI `Canvas` 与既有 IMGUI 输入拦截盾并存时，绝不可被自己的 `GraphicRaycaster`/`EventSystem` 误杀**：
     - 模组已有 IMGUI 面板通常会钩住 `GraphicRaycaster.Raycast` Prefix（拦截原版底层界面穿透）与 `EventSystem.RaycastAll` Prefix / `IsPointerOverGameObject` Postfix；若同时新建高优先级原生 uGUI 面板（如 `NemesisTradeHallUI`，`sortingOrder=620`），若只判断 `!IsMouseOverVisibleModPanel()` 或反过来把它算进 `IsMouseOverVisibleModPanel()`，会导致 `EventSystem.RaycastAll` 清空点击结果，使新大厅自身按钮全部失灵；
     - **标准做法**：`OnGraphicRaycasterPrefix` 当 uGUI 大厅开启时**仅放行** `__instance.Pointer == NemesisTradeHallUI.RaycasterPtr` 并屏蔽其他原版 `GraphicRaycaster`；`IsMouseOverVisibleModPanel()` 在 `NemesisTradeHallUI.IsOpen` 时明确返回 `false` 放行大厅事件分发；底层世界操作与人物移动屏蔽则统一由 `ShouldBlockWorldInput()`、`CharacterInput.anyBlockingPanelOpen` 与 `MouseController.IsMouseOverUI()` 接管。
  3. **跨模组商店原版兜底 ID 不可选用 `hidden=true` 道具，且满级折扣必须严守数学反刷钱红线**：
     - 逐项核查 `codex_data.json` 实证：原版 `ID 35`(弹簧)、`59`(金属板材)、`60`(压力传感器)、`612`(声光炸弹)、`1625`(白隼武士头盔)、`10800`(安保队员制服) 等均标 `hidden=true`，若作为公开军火/物资商品兜底会出现无图标/无法刷出或搜不到的问题；此外若高声望折后购入单价低过热收加成后的回收价，玩家即可低买高卖无限刷钱；
     - **标准做法**：全目录 64 项商品上线前经 `codex_data.json` 逐条校验 `hidden != true` 并屏蔽剧情/测试黑名单 `{41, 42, 60, 86, 1070, 1078, 1082, 1093}`；每件商品记录 `UnitBuyPriceFloor`（满级 LL4 八折 `0.80f` 后单价），在收购定价时强制用 `FloorToInt(UnitBuyPriceFloor * 0.78f)` 封顶，保证 `0.78 < 0.80` 绝对不亏损倒挂。
- **标准实现 (`ZedNemesis v0.8.0`)**：见 [`NemesisFactionTradeSystem.cs`](../mods/ZedNemesis/src/NemesisFactionTradeSystem.cs)、[`NemesisTradeHallUI.cs`](../mods/ZedNemesis/src/NemesisTradeHallUI.cs)、[`NemesisManager.cs`](../mods/ZedNemesis/src/NemesisManager.cs#L69-L140) 与 [`ZedNemesisPlugin.cs`](../mods/ZedNemesis/src/ZedNemesisPlugin.cs#L1222-L1292)。

### 15.207 [`CraftPlatform.Printer_Plastic (12)` 强制置位 `WorkSequenceData.autoUpdate (+0x45)` 导致非电网工作台队列卡死 0% 的隐藏陷阱]（`GameAssembly.dll` 反汇编实证 · `ZedRV` · 2026-12-02）

- **底层机制与实测反汇编证据**：
  1. 原版工作台枚举 `CraftPlatform` 中，`Printer_Plastic = 12`（`0x0C`，包含 `26` 条原版+军械 3D 塑料打印配方）而 `Printer_Metal = 13`（`0x0D`，全库 `0` 条有效配方）；
  2. 经 `GameAssembly.dll` 反汇编实证：**`CraftPanel.AddWorkSequence @ 0x1809AC670`** 在偏移 **`+161A` / `+1623`** 检查 `craftPlatform`（`[rsi+88h]`）是否为 `0x0D` 或 `0x0C`；只要是打印机平台，便会在 **`+162C`** 强制写入 `mov byte ptr [r14+45h], 1`（即 `WorkSequenceData.autoUpdate = true`）；
  3. 紧接着 **`BasicWorkSequenceUI.Init @ 0x180BD9870`** 在偏移 **`+153`** 读取 `autoUpdate (+0x45)` 并隐藏工作队列卡片上的【开始】按钮，将进度推进全权交给电网循环 **`ProductionManager.UpdatePrinter @ 0x1805A5F70`**。若非电网工作台/多功能家具直接接入 `CraftPlatform.Printer_Plastic`，玩家下单后会耗完材料但无法点击开始，进度永远卡死在 `0%`。
- **标准解法（精准宿主打标，零误伤原版电网打印机）**：
  - 在 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs#L2676-L2681) 挂钩 **`WorkSequenceManager.AddWorkSequence @ 0x180BED000`**（实测 `icfCount = 1`，前 6 字节干净可用）Prefix，调用 [`RvFurnitureSystem.OnWorkSequenceAddedPrefix`](../mods/ZedRV/src/RvFurnitureSystem.cs#L2244-L2257)：仅当只读面板字段 `CraftPanel._instance` 处于激活态且 `CurrentTargetObject` 为自身工作台宿主（如 `FURN_FOLDING_WORKBENCH_ID` / `FURN_ADV_WORKBENCH_ID`）时，将 `wsd.autoUpdate = false`，使工作队列保留【开始】按钮并可正常手动制作完成；原版 `130` 号聚乙烯 3D 打印机完全不受影响。

### 15.208 [`AutopilotSensors` 静态全局寻路参数污染、`MonoBehaviour` 自动属性缺 `[HideFromIl2Cpp]`，以及跨模组 `ZedIndustry` 下前铲延迟清障与防负血量刷矿]（Cecil/Harmony 门禁 + 跨模组源码实证 · `ZedRV` · 2026-12-03）

- **底层机制与实证依据**：
  1. **`AutopilotSensors` 全局静态属性必须在 Finalizer 中精确还原**：
     - `AutopilotSensors.{WidthMargin, LengthMargin, MinimumClear, FlimsyMaxHP, FlimsyMaxSize}` 均为类级静态属性（`Static=True, HasGet=True, HasSet=True`），而非单车实例字段；若仅修改不还原，会导致全图原版普通汽车的自动寻路逻辑同时被篡改；
     - **标准做法**：仅在 `VehicleAutopilot.FixedUpdate` Prefix（[`OnAutopilotFixedUpdatePrefix`](../mods/ZedRV/src/ZedRVPlugin.cs#L1978)）中保存上述静态属性与房车实例 `vehicleSize`，并通过 `RvVehicleAttachment.BeginAutopilotCompactBounds`（[`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs#L3089)）临时改写，随后于 `[HarmonyFinalizer]` 无条件成对还原，确保普通车辆零污染。
  2. **`MonoBehaviour` 派生的 IL2CPP 组件禁用 C# 自动属性**：
     - 在继承自 `UnityEngine.MonoBehaviour` 的 `RvVehicleAttachment` 等类中使用 `{ get; private set; }` 时，编译器会自动生成未标注 `[HideFromIl2Cpp]` 的 `get_*`/`set_*` 方法，直接触发 Stage-2 `MISSING_HIDE_FROM_IL2CPP` 安全门禁违规；需改为普通字段或显式标注 `[HideFromIl2Cpp]` 的属性访问器。
  3. **前铲清障兼容 `ZedIndustry`、杜绝 `TerrainObject_Ore` 负血量刷矿与零 GC 重迭缓冲**：
     - [`ZedIndustry`](../mods/ZedIndustry/src/IndustryHarvestOverhaul.cs#L323-L350) 会在 `VehicleCollisionHandler.OnHitTerrainObject` 期间压制非纯石类 `TerrainObject_Ore.OnHit` 至 `0` 伤害，并在常规受击入口对未知工具伤害做小比例缩放；同时原版 `TerrainObject_Ore` 若传入超过当前 HP 的伤害会触发负血量多刷矿石（见 `### 15.84`）；
     - **标准做法**：[`ClassifyPlowTarget`](../mods/ZedRV/src/ZedRVPlugin.cs#L360) 对岩石/矿脉严格将伤害钳制到 `objectData.hp` 以内（`rawHp <= 0.01f` 直接跳过）；被动撞击拦截车伤后经 `EnqueueDeferredPlowClear` 入队，统一在脱离 `_vehicleHitDepth` 栈帧的 [`TickFrontPlowSweep`](../mods/ZedRV/src/RvVehicleAttachment.cs#L3426) 队列内安全触发 `to.OnHit(...)`，并由 `[HarmonyPriority(Priority.Last)]` Prefix [`OnRvPlowOreHitPrefix`](../mods/ZedRV/src/ZedRVPlugin.cs#L457) 与 `OnRvPlowTerrainHitPrefix` 恢复精确推土伤害；物理扫荡复用静态 `_plowColliderIlBuf`（`Il2CppReferenceArray<Collider2D>(32)`）彻底消除高频分配 GC。

### 15.209 [`mc.roadV2Ctx` 缓存读档时为 `null` 与 `PoiCompoundWorld.rect` 漏加 `mc.roadIndexOffset` 导致建筑大院/商人营地防穿墙全失灵，及路中电线杆(`94`)/拦路围栏(`410`)清理阈值]（`GameAssembly.dll` 反汇编 + 真存档 `MapConfig.mapconfig` / `.chunk` 实证 · `ZedRoadFix v1.0.4` · 2026-12-03）

- **底层机制与实证依据**：
  1. **`mc.roadV2Ctx` 在从 `RoadCache\road.bin` 加载路线时保持 `null`，且 `PoiCompoundWorld.rect` 为世界格坐标而非 `RoadGrid` 索引**：
     - 经 `GameAssembly.dll` 反汇编 `MapController.CompoundWorldRect @ 0x18128A330` 与 `MapController.RoadIndexToWorld @ 0x1813102E0` 实证，`PoiCompoundWorld.rect` 存储的是带区块偏移 `[-48..+47]` 的世界格坐标（包含负数），必须加上 **`mc.roadIndexOffset`**（64×40 岛上为 `(3120, 1968)`，即 `(halfCx * chunkW + chunkW / 2, halfCy * chunkH + chunkH / 2)`）才能映射到 `[0..xLen-1]` 的 `mainRoadTileIDAry` 网格；同时必须主动调用 `mc.roadV2Ctx ?? mc.GetRoadV2Context()`，否则从缓存读图期间大院保护框列表为空；
     - 在真存档 `445a3af1` / `b93f99a3` / `4161ffe4` 上叠加「全部非 `Field`/`Edge`/`Ocean`/`Lake` POI 主体禁区 `NavFlagPoiBlock`（商人营地/安全区外扩 6 格，普通大院留最外 8 格供外环绕行）+ `GetRoadV2Context()` 精确坐标转换 + 保留已有路格解码时跳过擦除 `NavFlagPoiBlock` + `IsPoiGateOrInteriorTerminal` 放行大门终端不强行穿墙拉线」后，离线回归测得三张存档的 `TradingCamp(All/Core)=0/0`、`Labs(Core)=0`、`AllPOIs(Core)=0` 且全部维持 `1` 块碎片 `100.0%` 主网连通（耗时 `97~395ms`）。
  2. **原版多路段交叉与新路衔接会把 `道路电线杆 (objectAttrId=94)` 与 `道路围栏 (objectAttrId=410)` 留进路面内部**：
     - 解析真存档 `445a3af1` 全部 `199` 个 `.chunk` 文件实证：共有 `15` 根电线杆(`94`) 处于路面内 `depth >= 2`（最深达 `depth=7` 路中轴），正常路边护栏(`410`) 均在 `depth <= 1`（`7,009` 节），但有 `346` 节护栏落入路口深层路面 `depth >= 2`；
     - **标准清理**：在 `MapController.GenerateChunk_Road` Postfix（实测 `BINARY_HARMONY_GATE_PASSED`）与 `BasicChunk.Init` Prefix 对非玩家、非可建造的道路电线杆优先用 `IsNonRoadShoulderSpot` 外推至安全路肩（四周皆路无空位则清除），并仅清理 `±1.5f` 四向皆在路面内（`depth >= 2`）的横拦围栏，100% 保留路边正常设施与可建造电杆。
- **标准实现 (`ZedRoadFix v1.0.4`)**：见 [`RoadGridAccessor.cs`](../mods/ZedRoadFix/src/RoadGridAccessor.cs#L201-L490)、[`RoadStitchAndWilderness.cs`](../mods/ZedRoadFix/src/RoadStitchAndWilderness.cs)、[`RoadAutopilotPatches.cs`](../mods/ZedRoadFix/src/RoadAutopilotPatches.cs) 与 [`RoadDrivingComfortPatches.cs`](../mods/ZedRoadFix/src/RoadDrivingComfortPatches.cs#L956-L1155)。

### 15.210 [`DrivingPanel.ClosePanel()` 直接调用 `Object.Destroy` 引发 C# `?.` 空引用异常风暴，以及 `GOAPNPCManager.teammateNPCs` 元素实为 `GOAPNPCData` 与云同步镜像槽实证]（`GameAssembly.dll` 反汇编 + `Mono.Cecil` 实证 · `ZedRV` · 2026-12-05）

- **底层机制与实证依据**：
  1. **`DrivingPanel::ClosePanel` (`VA=0x18097DB00`) 销毁而非隐藏面板，C# `?.` 绕过 Unity 重载判空导致每帧异常卡顿**：
     - 经 `GameAssembly.dll` 反汇编证实，`DrivingPanel::ClosePanel` 仅 8 条核心指令：直接 `Component::get_gameObject` 后尾跳 `UnityEngine.Object::Destroy`；面板被销毁后原生指针失效，但托管引用在 `DrivingPanel._instance` 被 GC/回调清理前仍非 `null`，C# `DrivingPanel._instance?.ClosePanel()` 不会走 `UnityEngine.Object.op_Inequality`，从而在 `Update()` 每帧狂抛 `NullReferenceException`/`MissingReferenceException`；
     - 若周边 UI（如 `RvMusicUI`）同时违规调用 `DrivingPanel.instance` 懒单例属性，会在被毁掉后立即重建新 `DrivingPanel`，形成“每帧新建 → 每帧销毁 → 每帧抛异常”恶性卡顿死循环；
     - **标准做法**：严禁读 `.instance` 懒单例属性；对 `DrivingPanel._instance` 必须显式使用 `dp == null || dp.gameObject == null || !dp.gameObject.activeInHierarchy` 判活并配合 `GetInstanceID()` 去重；对定制载具可在 `DrivingPanel::OpenPanel` (`VA=0x18097E630`，前 10B 安全) Prefix 返回 `false` 从源头拦截原版面板。
  2. **`GOAPNPCManager.teammateNPCs` 元素类型为 `HashSet<GOAPNPCData>`（非 `GOAPAgent`），且 `Rv3DCabinController.IsPointWalkableInCabin` 受 `IsLocalOnRoofDeck` 分支影响**：
     - 经 `Mono.Cecil` 核实，获取活体跟随雇佣兵 `GOAPAgent` 需经由 `npcData.agentCache`（缺省时按 `npcData.npcGUID` 查 `npcMgr.activeNPCs`）；为随车雇佣兵分配主舱地面站位时须直接判定 `meta.MainBounds`，绝不可调用随本地玩家上车顶就切去检查 `RoofDeckBounds` 的 `IsPointWalkableInCabin`。
  3. **`GameData.specialEventNameList` 可安全承载跨机 Steam 云存档镜像，配合 `GameDataManager.SaveGameData` (`VA=0x18146CD10`) Prefix 自动同步**：
     - 反汇编 `TerrainObject_TaskNPC::HasPendingSpecialEvent` / `ConsumeSpecialEvent` 证实原版无全局遍历或误删自定义条目逻辑，列表随 `.game` 走 Protobuf 与 Steam Cloud 同步；将自定义外置 JSON 做 GZip + Base64 带前缀（如 `"ZEDRV_CLOUD_V1:"`）写入后，按 `LastSavedUtcTicks` + 改装丰度合并可彻底解决双电脑更换游玩丢改装件的问题。
- **标准实现 (`ZedRV`)**：见 [`RvManager.cs`](../mods/ZedRV/src/RvManager.cs#L26)、[`RvMusicUI.cs`](../mods/ZedRV/src/RvMusicUI.cs#L795)、[`RvStatePersistence.cs`](../mods/ZedRV/src/RvStatePersistence.cs#L440)、[`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs#L1760)、[`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs) 与 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs#L3136)。

### 15.211 [`InventoryPanel.Refresh()` 不刷新物品图标 UI 与切换容器清空 `LootInventoryPanel` 栈残留，及大网格 `InventoryCellGridGraphic` 自愈保护]（`GameAssembly.dll` 反汇编 + `Mono.Cecil` 实证 · `AETerminal` · 2026-12-05）

- **底层机制与实证依据**：
  1. **`InventoryPanel::Refresh` (`VA=0x18152F710`) 仅重建网格布局/单 Mesh 背景 (`InventoryCellGridGraphic::TryApply`) 与滚动区 (`InventoryGridScrollView::Fit`)，全程不调用 `RefreshItemUI()`**：
     - 若自定义镜像容器通过 `itemList.Clear()` + `TryAddItem(..., false, false)` 静默重构内容，仅调用 `lp.Refresh()` 只会重排背景格，物品槽位图标维持旧分类/旧排序，必须关窗口重开才会刷新；
     - **标准做法**：调用 `lp.Refresh()` 后显式重置 `lp.refreshFrameFlag = -1;` 并立即调用 `lp.RefreshItemUIExecute();`（异常回退 `lp.RefreshItemUI();`），绕开同帧防重入锁。
  2. **`LootInventoryPanel.OpenPanelCore` 切换至外部容器（如地上背包）时必须同步出栈与即时撤回覆盖 UI，且禁读非主动建窗时的 `.instance`**：
     - 若模组在 `OnLootOpenPanelCorePostfix` 发现 `_windowOpen` 时直接跳过不处理，打开地上背包会残留模组顶栏/侧边栏及旧标题隐藏状态（`titleText.enabled = false`），关闭背包甚至可能弹出滞留的 `_windowInv` 幽灵栈节点；
     - 在非主动开窗路径读取 `LootInventoryPanel.instance` 或 `InventoryCellGridGraphic` 状态异常被禁用/透明时，会与其他超大背包模组（如 2000 格单 Mesh 渲染，`InventoryCellGridGraphic.MAX_CELLS = 4000`）互相干扰导致格子透明消失。
     - **标准做法**：切换至非终端附属容器时立即关闭虚窗并沿 `inventoryDataLinkedList / inventoryNameLinkedList / renameContextLinkedList` 三链同步摘除 `_windowInv`、还原 `titleText.enabled` 与偏移；`OnGUI` 绘制终端栏绑定校验 `lp.inventoryData.Pointer == _windowInv.Pointer`；`OnAfterLootPanelRefresh` 增设 `EnsureLootCellGridVisibleSafe` 检测空子物体网格下的 `InventoryCellGridGraphic` 启用与透明度自愈。
- **标准实现 (`AETerminal`)**：见 [`AETerminalPlugin.cs`](../mods/AETerminal/src/AETerminalPlugin.cs#L7664-L7790)、[`AETerminalPlugin.cs`](../mods/AETerminal/src/AETerminalPlugin.cs#L8981-L9072) 与 [`AETerminalPlugin.cs`](../mods/AETerminal/src/AETerminalPlugin.cs#L22355-L22364)。

### 15.212 [兼容动态实况区建营 Mod (`ZedQuests: Living World`) 须同时避让非路网类野外人造聚落且严格排除原版路边电杆/围栏，并同步校准 `TAR-21 (420)` `barrelOffset`]（多源实证 · `ZedRoadFix` / `ZedArsenal` · 2026-12-05）

- **底层机制与实证依据**：
  1. 第三方任务/事件 Mod 在实时已加载区块（live chunk）用原生物件动态拼接营地（帐篷、篝火、摊位、围墙、生产设施或自定义 `objectAttrId >= 10000`）时，野外清障与 `BasicChunk.Init` 后补路必须通过 `ChunkHasExternalModCampOrStructures` + `OnAddTerrainObjectPrefix` 放行跳过；同时需显式排除原版 `RoadTelegraphPole (94)` 与 `RoadFence (410)`，避免路边常规围栏群被误判成营地围墙导致清理失效。
  2. `ZedArsenal v2.0.1` 将自制枪口 `worldOffset.x` 统一对标原版均值 `0.3906f (25px)` 后，原版 `TAR-21 (id=420)` 的 `420_Part0` 右端在 `48px`，原值 `barrelOffset = (0.3400, 0.1100)` 累加后落于 `46.76px` 偏内；在 `ArsenalOverhaulCore` 为 `spec.Id == 420` 设定 `barrelOffset = (0.3650f, 0.1100f)` (`48.36px`) 即可消除模组枪口内陷。
- **标准实现**：见 [`RoadLegacyAndNemesisBridge.cs`](../mods/ZedRoadFix/src/RoadLegacyAndNemesisBridge.cs#L498)、[`RoadDrivingComfortPatches.cs`](../mods/ZedRoadFix/src/RoadDrivingComfortPatches.cs#L455) 与 [`ArsenalOverhaulCore.cs`](../mods/ZedArsenal/src/ArsenalOverhaulCore.cs#L565)。

### 15.213 [原版 45 键中 `"Throw" = KeyCode.G (103)` 同帧离座穿透丢雷，以及 `CharacterInput.IsButtonClaimedByInteract` 依赖 `GameInputManager.GetButtonNamesByKeycode` 忽略自定义交互按钮名]（`GameAssembly.dll` 反汇编实证 · `ZedRV` · 2026-12-05）

- **底层机制与实证依据**：
  1. **驾驶座同帧离座触发步行 `"Throw"` 投雷路径**：
     - `GameInputManager::.cctor` (`0x18148C670`) 静态密钥表第 16 项 `"Throw"` 默认值为 **`KeyCode.G` (`103`)**。`CharacterInput::UpdateCharacterInput` (`0x1810ED7B0`) 在步行态经 `CharacterInput::GetButtonDown("Throw")` (`0x1810E6D00`) -> `IsButtonClaimedByInteract("Throw", true)` -> `GameInputManager::GetButtonDown("Throw")` (`0x181488940`) 调用 `HumanCharacterController::Throw(Vector3)` (`0x18104D210`)。
     - 若模组自己的 `MonoBehaviour.Update()` 在驾驶座中响应 `Input.GetKeyDown(KeyCode.G)` 并执行 `player.GetOutVehicle()`（将 `player.isDriving` 置为 `false`），同帧紧随其后运行的 `CharacterInput.Update()` 见已非驾驶状态便进入 `UpdateCharacterInput()`，且同一帧内原生 `Input.GetKeyDown(KeyCode.G)` 仍为 `true`，玩家当即在刚落脚的车厢内向脚下投出手雷。
  2. **自定义世界交互按钮名无法被 `IsButtonClaimedByInteract` 自动认领**：
     - `CharacterInput::IsButtonClaimedByInteract` (`0x1810E7770`) 通过 `GameInputManager::GetButtonNamesByKeycode(kc)` (`0x181489350`) 把 `KeyCode` 反查成原版动作名列表再逐一比对 `InteractUI` 上活跃条目的 `interactButtonName`。仅挂钩 `GetButtonDown/GetButton/GetButtonKeycodeName/GetKeyMap` 而不补挂 `GetButtonNamesByKeycode` 时，所有模组自定义按钮名（如 `ZedRV_DeployPack` `[G]`、`ZedRV_DoorToggle` `[Z]`、`ZedRV_PassengerSeat` `[V]`、`ZedRV_RoofTurret` `[T]`、`ZedRV_BunkLower` `[T]`、`ZedRV_FurnUpgrade` `[T]`、`ZedRV_FurnDismantle` `[Y]`、`ZedRV_BedRespawn` `[Y]`）均漏进原版 `"Throw"` / `"Release Skill"` / `"Slaughter"` / `"Ground Spray"`。
  3. **标准四层防漏模式**：
     - ① 在驾驶切出与车内专属动作执行前写帧级 + 短时余震防抖状态（`LastDeployKeyConsumedFrame = Time.frameCount; DeployKeySuppressUntil = ...`），车外不盲抢原版键；
     - ② 同时挂钩 `GameInputManager.GetButtonDown` / `GetButton` / `GetButtonUp`，在激活/余震窗口内屏蔽冲突的原生动作（查询映射仅用 `GameInputManager.GetKeyMap` 防递归）；
     - ③ Postfix `GameInputManager.GetButtonNamesByKeycode(KeyCode)`，把自定义交互按钮名追加进返回 `Il2CppSystem.Collections.Generic.List<string>`（已全部核验 `sh=1, ret6=False, jcc6=False`）；
     - ④ 在 `HumanCharacterController.Throw(Vector3)` Prefix 对主角处于抑制态时二次兜底返回 `false`。
- **标准实现 (`ZedRV`)**：见 [`RvManager.cs`](../mods/ZedRV/src/RvManager.cs#L565-L618)、[`Rv3DCabinController.cs`](../mods/ZedRV/src/Rv3DCabinController.cs#L783-L786) 与 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs#L2318-L2458)。

### 15.214 [`AutopilotSensors` 静态只读常数与 `candidateSteers` 共驻静态块写坏指针致切岛崩溃，暨 `ItemFeature_Battery` / `ItemFeature_BatteryBox` 静态方法签名]（`ZedRV` · 2026-12-16）

- **底层机制与实证依据**：
  1. **严禁运行时改写 `AutopilotSensors` 静态字段 (`WidthMargin` / `LengthMargin` / `MinimumClear` / `FlimsyMaxHP` / `FlimsyMaxSize`)**：
     - 玩家自动驾驶后读档或切二岛卸载旧场景时，`GameAssembly.dll+0x33B8D5` 发生空指针/非法解引用崩溃。原因是 IL2CPP 下 `AutopilotSensors` 的静态字段与 `Il2CppStructArray<float> candidateSteers` 同驻静态数据区，写入并“恢复” `WidthMargin..FlimsyMaxSize` 会破坏静态块状态；移除一切 `AutopilotSensors.*` 读写、仅做实例字段 `_vehicle.vehicleSize` 作用域缩放即可根治（保留安全方法 Hook `IsHard` / `IsRammable`）。
  2. **原版电池与电池仓 API 为静态工具方法 (`Static = True`) 且 `batteryNumber` 为 `string`**：
     - `Mono.Cecil` 核实：`ItemFeature_Battery.GetChargeFraction(ItemData)`、`ItemFeature_Battery.ChargeBattery(ItemData, float)`、`ItemFeature_BatteryBox.GetBatteryPowerFraction(ItemData)`、`RemoveBattery(ItemData)`、`TryAddBattery(ItemData, ItemData)` 全部是**静态方法**；且 `ItemFeature_BatteryBox.batteryNumber` 属性类型是 `string`（而非 `int`），批量取电池循环必须先 `int.TryParse` 并做好装回失败退包保护；给玩家装备充电还须覆盖 `eq.handheldDeviceItemDataAry` / `eq.weaponItemDataAry` / `ExoskeletonBatterySwap.KEY_BATTERY_DURABILITY` 与嵌套子容器。
- **标准实现 (`ZedRV`)**：见 [`RvVehicleAttachment.cs`](../mods/ZedRV/src/RvVehicleAttachment.cs#L3180-L3285)、[`RvFurnitureSystem.cs`](../mods/ZedRV/src/RvFurnitureSystem.cs#L2116-L2285) 与 [`ZedRVPlugin.cs`](../mods/ZedRV/src/ZedRVPlugin.cs#L316-L345)。

### 15.215 [`Transform.right` 忽略负缩放致向左瞄准全反转、`MagazineFit.PrimaryOnly` 锁死手枪插回与 `96 PPU` 贴图缩放导轨补偿]（`ZedArsenal` · 2026-12-16）

- **底层机制与实证依据**：
  1. **枪口/衍生方向严禁直接读 `rw.gunPoint.right`**：Unity `Transform.right` 只算旋转、忽略父节点朝左转向产生的负缩放 `lossyScale.x < 0`，导致向左瞄准时激光测距、下挂 Masterkey 霰弹、M203、刺刀全部反向打向右方/身后（并使 `ResolveSmartAimDirection` 因夹角 `> 55°` 回退）。必须改用 `TransformVector(Vector3.right)` 并叠加 `if (tf.lossyScale.x > 0f && rw.weaponSpriteRenderer.flipX) rawFwd = -rawFwd;`。
  2. **下挂实弹投射物安全吃原版技能公式**：`perk_gunDamageGain` 初始化为 `1.0f`，接入下挂霰弹伤害须按 `(cd.perk_gunDamageGain > 0.05f ? Clamp(...) : 1.0f) * (cd.HasCustomPerk(6110) ? 1.25f : 1f) * skillProperty_ShotgunDamageFloat`，暴击只需设置 `BasicBullet.critHitFlag = isCrit`（由原生 `BasicBullet.get_realDamage` 自动乘算暴击倍率，禁重复手乘）。
  3. **手枪专属弹匣 `magazineFit` 必须设 `0` (`PrimaryAndSecondary`)**：`Deagle` 与 `Five-seveN` 为 `SmallWeapon`，若专属弹匣 JSON 错传 `magFit = 1` (`PrimaryOnly`)，退下弹匣后原版 `ItemAttr_Magazine.IsMagazineFit` 将拒绝插回；应将 JSON 与运行时均设为 `PrimaryAndSecondary`，并在 `FilterMagazineCompatibility` 的 `if (!result)` 前置正向兜底匹配。
  4. **配件 `ppu` 调大缩小后需同步补偿贴边偏移**：原版 `ItemManager.GenerateGunSprite` 严格按 `basePpu / partPpu` 计算 `scaledH`。顶对齐下挂件（如 `X400`、`Perst-4` 占 `12px` 纹理顶端）从 `64 PPU` 改为 `96 PPU`（`scaledH = 8px`）后，若 `worldOffset.y` 不上移对应像素高度差（约 `+0.0547f`），附件会向下悬空脱离导轨。
- **标准实现 (`ZedArsenal`)**：见 [`ArsenalTacticalV2Controller.cs`](../mods/ZedArsenal/src/ArsenalTacticalV2Controller.cs#L1493-L1575)、[`ArsenalTacticalV2Controller.cs`](../mods/ZedArsenal/src/ArsenalTacticalV2Controller.cs#L2612-L2636)、[`ArsenalAmmoAndMagazines.cs`](../mods/ZedArsenal/src/ArsenalAmmoAndMagazines.cs#L22-L310) 与 [`ArsenalAttachmentsAndUnderbarrel.cs`](../mods/ZedArsenal/src/ArsenalAttachmentsAndUnderbarrel.cs#L95-L300)。

### 15.216 [`ItemAttr_Clothing` 纯头部头盔 `% 10 == 0` 迁槽、`RefreshOrdinaryHatScale` 防变形、`repairData` 修复及 `FindMaterialItemId` 防误抓头饰材料]（`Mono.Cecil` 实证 · `ZedArsenal` / `AETerminal` · 2026-12-16）

- **底层机制与实证依据**：
  1. **防弹头盔应注册为 `ItemType.Clothing` (`BaseId % 10 == 0`) 占领帽子槽而非占用 `HeadDecoration`**：克隆 `10030` 时只写入 `headAttr`（保持 `torseAttr/legAttr/footAttr` 为零、`itemId = BaseId` 绝不写 `BaseId+1`），并按 13 长度 `VanillaClothingSlices`（索引 `5="Hat"`, `6="Hat_Back"`）供给 `GetHumanClothingSheetSprites`，在 `RefreshWornHatSprites` Postfix 更新 `hatSR` + `BindMainTex(hatSR)`，并在 `RefreshOrdinaryHatScale()` Postfix 将 `scaledHatTransform` 保持 `unscaledHatLocalScale` 防止 `!hatCoverHair` 头盔被原版当棒球帽缩小变形。
  2. **无损迁移与双注册防坏档**：保留原 `HeadDecoration` `LegacyId`（设 `hiddenItem = true, generateItemInRoom = false`），读档进入世界 `0.5s` 后递归扫描装备栏/背包/已加载容器的 `ItemData`（注意 `ItemData` 仅含 `inventoryData`、而 `TerrainObjectData` 含 `inventoryData/2/3`），原地替换为新 `HatId` 保留耐久；同时为全部头盔与面具显式构建 `RecipeData` 写入 `attr.repairData`（`recipeItems.Count > 0` 使 `attr.Repairable == true`），根治 `1617` 克隆头盔无 `repairData` 导致不可修问题。
  3. **材料关键词检索必须按纯材料两轮优先原版过滤**：带 `HeadDecoration` / `SpecialEquipment` / `LightingTool` 特征的 `ItemType.Material` 物品（如旧头盔）与含单字 `"钢"` 关键词会污染建筑配方检索。`FindMaterialItemId` 应先用 `HasActualItemFeature` 过滤装备特征并优先扫描原版 `< 10000` 物品。
- **标准实现**：见 [`ArsenalArmorSystem.cs`](../mods/ZedArsenal/src/ArsenalArmorSystem.cs#L1125-L1400)、[`ArsenalArmorSystem.cs`](../mods/ZedArsenal/src/ArsenalArmorSystem.cs#L3175-L3330)、[`AETerminalPlugin.cs`](../mods/AETerminal/src/AETerminalPlugin.cs#L5056-L5125) 与 [`AETerminalAirdrop.cs`](../mods/AETerminal/src/AETerminalAirdrop.cs#L4740-L4895)。

### 15.217 [官方 V1.1.0 新增紧凑驾驶仪表盘与 `ItemAttr.GetDescription` 重载变更实证]（`Mono.Cecil` + `LibCpp2IL` · `ZedRV` / `ZedIndustry` · 2026-12-16）

- **底层机制与实证依据**：
  1. **`DrivingPanel.autopilotGroupObject` 已在官方 V1.1.0 移除并拆分**：官方新增 `DrivingPanel.compactMode` / `compactBarObject` 紧凑型仪表盘后，原 `autopilotGroupObject` 字段已被移除，拆分为 `autopilotRowObject`、`autopilotStatusObject`、`autopilotLampHolder`、`compactAutopilotButtonObject` 以及全尺寸仪表盘折叠按钮 `collapseButtonObject`（均为 `GameObject` 属性）。遍历或计算 `DrivingPanel` 避让边界时严禁访问 `autopilotGroupObject`，紧凑模式应优先取 `compactBarObject`，非紧凑模式改为累加上述拆分对象与 `collapseButtonObject`。
  2. **`ItemAttr.GetDescription` 仅含无参及 `string` 两版重载（无 `ItemData` 重载）**：新版 `Assembly-CSharp.dll` 中 `ItemAttr.GetDescription` 只有 `GetDescription()`（`0x18186F3A0`）与 `GetDescription(string m_overName)`（`0x18186F500`）两个重载，不存在 `GetDescription(ItemData)`。打 Harmony 补丁必须写 `new Type[0]` 与 `new Type[] { typeof(string) }`，否则启动会触发跳过警告。
  3. **全量 9 模组 V1.1.0 兼容回归实证**：已针对官方 V1.1.0 `Assembly-CSharp.dll`（`5,391` 类型，含嵌套类）与 `GameAssembly.dll` 完成全量递归 IL 引用核查与 Stage-3 二进制 Harmony 门禁体检（995 个补丁目标全部 `icf=0, ret6=0, jcc6=0, noVA=0, unresolvedAttr=0`，9 模组 `MissingTypes=0, MissingMethods=0, MissingFields=0`）。
- **标准实现**：见 [`RvMusicUI.cs`](../mods/ZedRV/src/RvMusicUI.cs#L844-L850) 与 [`ZedIndustryPlugin.cs`](../mods/ZedIndustry/src/ZedIndustryPlugin.cs#L845-L861)。
