# 《隔离区-丧尸末日生存》(ZED ZONE) 代码模组开发避坑与架构宝典

> **用途**：沉淀夕月小朋友与夕宝在开发《避难所智能仓储终端》(AETerminal v1.0 ~ v1.9.10，已上线 Steam 创意工坊 `3837536724`) 过程中摸清的全部游戏机制、血泪踩坑记录与最佳实践。后续开发任何《隔离区》新模组时，先读本宝典即可少走 99% 的弯路！

> [!IMPORTANT]
> **全源码深度扫雷百科全书（必先查阅）**：我们已对《隔离区》完整程序集（`Assembly-CSharp.dll` 2,693 个类型、`GameAssembly.dll` 原生汇编、`ZedZoneSerializer.dll` 213 个预编译存档方法及 `resources.assets`）与四大现役模组完成全盘扫雷，沉淀出 12 章完整底层陷阱手册（含 89 个禁用 `Nullable` 补丁方法、全套官方 API 拼写误差对照表、物品重量 `0.5kg / 50kg` 异常报警阈值、石炉/电熔炉 `meltItems` 真实机理、采矿负血刷矿漏洞、电网 `IsGeneratorType` 硬编码、136 个懒单例及存档合法借位槽位等）👉 **[`ZEDZONE_FULL_CODE_PITFALLS.md`](ZEDZONE_FULL_CODE_PITFALLS.md)**！

---

## 一、 游戏底层环境与编译管线

1. **引擎与框架版本**
   - **Unity 版本**：`2023.1.18f1`（IL2CPP x64 架构）
   - **注入框架**：`BepInEx 6.0.0-be.793 (IL2CPP)` + `HarmonyX` + `Il2CppInterop`
   - **托管桩程序集路径**：`<ZED_ZONE_DIR>\BepInEx\interop\`（共 107 个 DLL，核心逻辑全在 `Assembly-CSharp.dll`，联机同步在 `ZedZone.Net` 命名空间）
   - **模组加载器**：`BepInEx\plugins\ZedModsLoader.dll` 会自动扫描 `Mods\<模组名>\<模组名>.dll` 及创意工坊目录。

2. **免安装 SDK 的 Roslyn 秒级编译方案**
   - 本机无需安装庞大的 Visual Studio，直接使用 PowerShell 7 (`pwsh.exe (PowerShell 7)`) 加载 `BepInEx\core\Microsoft.CodeAnalysis.CSharp.dll` 即可在 2 秒内完成语法树解析与 DLL 编译直出。
   - **注意**：必须使用 PowerShell 7 (`pwsh.exe`) 运行编译脚本，系统自带的 Windows PowerShell 5.1 (.NET Framework 4.8) 无法加载 .NET 6 版的 `Microsoft.CodeAnalysis.dll`。

---

## 二、 必看！十二大血泪级防踩坑铁律（踩中必出恶性 Bug 或闪退）

### 🚨 铁律 1：【木材 ID = 0 陷阱】严禁把 `itemId <= 0` 当成空物品！
- **真相**：在《隔离区》物品表 (`ItemManager`) 中，最基础的核心建材 **「木材 (Wood Log)」的物品编号恰好是 `0` (`itemId == 0`)**！
- **后果**：如果习惯性写 `if (item.itemId <= 0) continue;` 或 `if (id <= 0) return;`，会导致所有其他材料（金属板、钉子、铜丝、手机）全部正常，**唯独「木材」永远识别不到、扣不掉**！
- **正确写法**：判断无效物品 ID 必须严格写 **`if (itemId < 0)`**！

### 🚨 铁律 2：【UI 单例懒加载锁死鼠标按键陷阱】严禁盲目访问 `XXXPanel.instance`！
- **真相**：游戏里几乎所有 UI 面板（如 `ConstructionPanel.instance`、`CraftingPanel.instance`、`VehicleModificationPanel.instance`）的静态属性 `instance` getter 内部都写了懒加载逻辑：**一旦 `_instance == null`，调用 `XXXPanel.instance` 会当场从 Resources 实例化一个全屏 Canvas 窗口，且 `gameObject.activeSelf` 默认是 `true`（未调用 `Hide()`）**！
- **后果**：如果在 `Update()` 里每帧检查 `if (ConstructionPanel.instance != null)`，而玩家进游戏后还没按过 `B` 键打开建造面板，就会在后台凭空建出一个透明的全屏开启面板。此时 `GameController.IsBlockedByUI()` 判定玩家正打开着全屏 UI，**导致进游戏鼠标永远变成小手图标，走路、开门、按键全部失灵**！
- **正确写法**：
  1. 只读取底层静态字段 `XXXPanel._instance`（不触发 getter 的自动实例化）；
  2. 同时检查 `panel._instance != null && panel._instance.isShowing && panel._instance.canvasGroup != null && panel._instance.canvasGroup.alpha > 0.01f`；
  3. 最好只在原版面板自己的生命周期方法（如 `ShowBuildingInfo`、`CheckHaveEnoughMaterials`）的 Harmony Postfix 里修改 UI，不要在全局 `Update()` 里轮询未打开的面板。

### 🚨 铁律 3：【IL2CPP 下 `GUI.DrawTexture` 必闪退陷阱 (`0xC0000005`)】
- **真相**：在 Unity 2023 IL2CPP + `Il2CppInterop` 环境下，调用 `GUI.DrawTexture` 或 `GUI.DrawTextureWithTexCoords` 时，底层会在栈上构造值类型结构体 `Internal_DrawTextureArguments` 并调用 `set_texture(Texture)`（位于 `UnityEngine.CoreModule.dll+0x6713`）。由于栈上未装箱结构体没有 `Il2CppObject` 对象头，`il2cpp_gc_wbarrier_set_field` 执行写屏障检查时会直接触发 `coreclr.dll` 空指针读取访问冲突（异常码 `0xC0000005`），导致游戏瞬间闪退！
- **正确写法**：
  1. **严禁在 `OnGUI` 中调用 `GUI.DrawTexture` 和 `GUI.DrawTextureWithTexCoords`**！
  2. 所有背景色块、标题栏、状态卡片、分割线、甚至动态切换帧的图标（如旋转无人机图标），一律通过 **`GUI.Box(rect, "", customStyle)`** 绘制（在 `InitStyles()` 中将 `Texture2D` 赋给 `customStyle.normal.background`）。`GUI.Box` 直接走 `GUIStyle.Draw` 通道，完全绕开 `Internal_DrawTextureArguments`，100% 零闪退！
  3. **严禁在 `InitStyles()` 中直接 `new RectOffset(4, 4, 4, 4)` 赋给 `style.border / padding / margin`**：临时创建的 `RectOffset` 托管包装器一旦被 GC 回收，底层原生指针可能失效。应直接复用 `new GUIStyle(GUI.skin.box)` / `new GUIStyle(GUI.skin.button)` 的默认 9 宫格边距，并将程序化生成的边框贴图设为 `64×28` 尺寸，即可获得严丝合缝的 1px 边框与 3px 左侧亮色边条。
  4. 所有动态生成的 `Texture2D`、`Sprite`、`GameObject` 必须设置 `hideFlags = HideFlags.HideAndDontSave`。

### 🚨 铁律 4：【快捷栏被远程库存污染陷阱】
- **真相**：如果通过 Harmony Postfix 挂钩了 `Character.GetTotalItemNumberByID(int itemId, bool includeBag)`，让角色在基地范围内返回「随身背包 + 基地箱子」的总物品数，那么当玩家把快捷栏里的食物/武器存进箱子后，底部快捷栏 `WeaponQuickBarSlot.UpdateItemCount()` 刷新数量时也会调用 `GetTotalItemNumberByID`，误以为玩家身上还有这件物品，导致**东西存进箱子后底部快捷栏图标和数字不清空**！
- **正确写法**：
  1. 用 `[HarmonyPatch(typeof(WeaponQuickBarSlot), nameof(WeaponQuickBarSlot.UpdateItemCount))]` 的 Prefix/Finalizer 维护一个 `[ThreadStatic] internal static int SuppressCharacterLookupDepth` 计数器；
  2. 当 `SuppressCharacterLookupDepth > 0` 时，`GetTotalItemNumberByID` 与 `HasItem` 补丁直接跳过基地箱子汇总，严格只返回角色自己身上的物品数；
  3. 每次向箱子存入物品后，主动遍历 `QuickBarPanel.instance.weaponSlotList`，若玩家随身 `GetTotalItemNumberByID(slot.itemId, true) <= 0.001f`，立即调用 `slot.SetSlotItem(null)` 清空快捷栏。

### 🚨 铁律 5：【衣物/保温箱套娃容器与右上角小红点刷新】
- **真相**：在《隔离区》中，衣服、裤子、战术背心、背包、医疗包、白色保温箱全部属于可装东西的容器，里面的物品存放在 `itemData.bagInventoryData.itemList` 中；而格子右上角那个表示“里面装有东西”的红色小方块，并不是实时检查 `itemList.Count`，而是读取布尔字段 **`itemData.hasItemInBag`**！
- **正确写法**：
  1. 自动掏空套娃容器时，除了扫描箱子与车辆顶层格子，还要在「一键存入身上物资」时扫描玩家穿在身上的装备槽（`characterData.equipmentSlotDataList`，跳过主背包槽 `slotIndex == 0` 的本体入库，但掏空上衣/背心/裤子口袋里的 `bagInventoryData`）；
  2. 当 `bagInventoryData.itemList` 被彻底掏空（`Count == 0`）后，**必须显式设置 `itemData.hasItemInBag = false`**，并对当前显示的 UI 格子调用 `grid.ShowItem(itemData)`，右上角小红点才会立即消失！

### 🚨 铁律 6：【2D 世界物体图层遮挡与 UI 穿透】
- **真相**：
  1. 在 `OnGUI()` 里画的任何东西都处于屏幕最顶层，哪怕转换了世界坐标，打开【物品栏 / 制造 / 建造】时也会直接画在 UI 窗口（如副武器槽）上面；
  2. 如果世界物体的 `SpriteRenderer` 不设置正确的 `sortingLayerID`，又会被地面、屋顶或迷雾遮住。
- **正确写法**：
  1. 世界实体（如无人机、全息圈、连接线）绝不在 `OnGUI()` 中绘制投影；
  2. 世界实体的 `GameObject.layer` 和 `SpriteRenderer.sortingLayerID` 实时对齐 `GameController.instance.playerCharacter.GetComponentInChildren<SpriteRenderer>()`，并将 `sortingOrder` 设为 `Mathf.Max(playerOrder, buildingOrder) + 6`，既能飞在角色与家具上方，打开任何原版 UI 窗口时又会 100% 乖乖躲在 UI 底下！

### 🚨 铁律 7：【IL2CPP 性能与多人联机防卡崩铁律（严禁 `Count == 0` 触发 `FindObjectsOfType` 与无缓存高频遍历）】
- **真相**：
  1. 在 IL2CPP 下调用 `UnityEngine.Object.FindObjectsOfType<TerrainObject>()` 会遍历全图数千个原生对象并分配对应的托管包装器，单次耗时极高且产生大量 GC 压力；
  2. 如果在缓存检查里写 `EnsureRegistry(force: _registry.Count == 0)` 或 `if (_cache.Count == 0) Rescan()`，那么**当玩家还没建造该建筑、或远离基地区块导致合法数量本来就是 `0` 时，冷却锁会被直接绕过，退化为每次查询都搜全图**！
  3. 按下 `B` 键打开 `ConstructionPanel` 时，40 张卡片 × 多材料会在同一帧内调用 360+ 次 `GetTotalItemNumberByID` 与 `CanAfford`，若每次都递归遍历玩家背包+全部箱子+车厢，或触发 `FindObjectsOfType`，会直接卡死数秒；
  4. 多人联机时，若房主在收到客户端每条物品变动包（如 `FindContainerNodeByKey`）时未命中局部列表就调用 `FindObjectsOfType<TerrainObject>()`，当客户端一键存入 80 件物品连发 80 个包时，房主会在同一秒内连续执行 80 次全图扫描并重复序列化整个箱子广播（`NetSharedInventory.HostNotifyChanged`），直接导致房主卡死崩溃！
- **正确写法**：
  1. **用独立的 `_cacheValid` 布尔值 + 时间戳（如 12 秒）控制全图扫描**，绝不用 `list.Count == 0` 判断是否需要强制重扫；
  2. **按 `B` 建造与高频物品查询采用单遍 $O(1)$ 快照字典缓存**（同一帧或 `0.35s` 内只做 1 次全量遍历生成 `Dictionary<int, float>`，后续几百次查询直接 $O(1)$ 查表返回）；
  3. **联机房主按 Key 查找容器必须使用全局 `Dictionary<string, ContainerNode>` 缓存**，未命中时最多每 5 秒允许全图补扫一次；
  4. **批量操作（一键存入/拆包/卸车/跨箱合并）必须开启批量同步锁（`BeginHostBatchSync` / `EndHostBatchSync`）**，操作结束时对每个改动过的箱子只调用 1 次 `NetSharedInventory.HostNotifyChanged(cKey)`。

### 🚨 铁律 8：【Boehm GC 标记栈溢出 (`Fatal error in GC: Unexpected mark stack overflow`) 防护】
- **真相**：按 `R` 换弹/射击高频查弹药时若触发跨箱递归，或身上/箱内存在双层套包（甚至异常双向容器引用）并在刷新虚拟窗口时反复 `CopyItemData` 新建 `Il2CppSystem.Collections.Generic.HashSet<InventoryData>()`，会撑爆 IL2CPP Boehm GC 标记栈导致崩溃。
- **正确写法**：换弹/查弹药/查武器在 `GetTotalItemNumberByID` 入口直接 $O(1)$ 放行；所有容器遍历加有界深度（`<= 2`）与 `HashSet<IntPtr>` 防环熔断；虚拟网格刷新复用已有影子 `ItemData` 实例与静态单一 `HashSet`。

### 🚨 铁律 9：【原版操作菜单 (`ButtonsPanel._instance`) 与容器筛选/联机副本规范】
- **浮窗避让**：自定义物品浮窗必须实时读取 `ButtonsPanel._instance`（`_frameRect`）与 `FoodStackPanel._instance` 的屏幕矩形做并排避让，防止遮挡「装填弹匣 / 清空弹匣 / 拆解」。
- **容器筛选与联机副本**：原版将 15+ 种医疗品归在 `ItemType.Food`，做冰箱仅存食物时必须先将医疗品独立拆出；联机客户端单开箱子时 `LootInventoryPanel.inventoryData` 为 `NetContainerSync.ClientActiveReplica`，需通过 `ClientActiveLocalObject` 映射真实世界容器；拦截拖拽/`Shift+左键` 违禁物仅在 `BasicItemUI.DropOn` 与 `TryQuickTransferToOpenContainer` 作用域内通过 `PassesFeatureLimit` 生效，绝不影响读档修复与同箱移位。

### 🚨 铁律 10：【`ItemAttr.hiddenItem` 生肉/猎物/鲜鱼/烧烤熟食陷阱】
- **真相**：在《隔离区》物品表中，`ItemAttr.hiddenItem == true` 仅代表“不加入地图随机容器搜刮池”，**几乎所有打猎产出的生肉/腐肉（`204/205`）、猎物尸骸（死鼠/乌鸦/死兔/蟹腿/死鸡 `260~266`）、全部钓鱼鲜鱼（`279~285`）以及烧烤肉排/鱼料理（`240/241/248/286~296`）全都标记了 `hiddenItem == true`**！此外，动物脂肪（`ID = 36`）在原版属于 `ItemType.Material`。
- **正确写法**：构建物品目录或食物筛选器时，**严禁写 `if (attr.hiddenItem) continue;`**！仅过滤既 `hiddenItem` 又无重量无价格无图标的纯内部空手/怪物攻击虚拟武器，并将 `BBQItem` 与动物脂肪（`ID=36`）一并纳入食物与冷藏生鲜白名单。

### 🚨 铁律 11：【IMGUI 自定义界面点击穿透原版 uGUI（`EquipmentUI_New` 等）根治规范】
- **真相**：BepInEx 插件通过 `OnGUI` 绘制的 IMGUI 面板/顶栏小按钮即使调用 `Event.current.Use()`，也**不会阻止 Unity `EventSystem` / `GraphicRaycaster` 在同一帧对底层 uGUI 画布（如人物装备栏 `EquipmentUI_New`、物品格 `BasicItemUI`）发射点击射线**，导致点击模组按钮穿透触发后面的装备槽或按钮。
- **正确写法**：集中维护所有可见模组窗口与顶栏按钮的 GUI 矩形命中函数 `IsGuiPointOverAnyModUI(Vector2 guiPos)`（叠加 `0.22s` 点击余震锁 `_modUiBlockClickUntil`），同时挂钩 `UnityEngine.UI.GraphicRaycaster.Raycast` Prefix（命中时直接 `return false` 跳过射线）、`UnityEngine.EventSystems.EventSystem.RaycastAll` Prefix（清空 `raycastResults` 并 `return false`）及 `EventSystem.IsPointerOverGameObject()` Postfix（强制返回 `true`）。

### 🚨 铁律 12：【地面物品自动拾取（`BasicItem.activeObjects`）两大底层暗坑：动态掉落全局入口与单机 `zLevel = -128`】
- **真相**：
  1. **动态掉落入口陷阱**：地图预刷静态物品走 `GameController.CreateItem`，而**打死怪物（`CorpseLootDropQueue.DropBatch`）、砍树/挖矿/打爆建筑与车辆（`TerrainObject.GenerateDestroyedItems`）全部调用 `GameController.DropItem`，且 `DropItem` 内部第一句无条件调用 `NetItemSync.ClientInterceptDrop`（哪怕单机离线也会调！）**；此外按 `Y` 拆除建筑返还材料（`TerrainObject.DropDismantleItem`）、烧尸、拆解产物也会调用 `GameController.DropItemByPlayer`！若直接挂钩 `ClientInterceptDrop` 或无条件挂钩 `DropItemByPlayer` 做“防回旋镖拉黑”，会把所有打怪/砍树/挖矿/破拆掉落物全部误判成玩家主动丢弃物！
  2. **单机离线 `zLevel == -128` 陷阱**：`NetZLayers.DropLayerOf` 在单机离线（`NetworkManager.isOnline == false`）时固定返回 `0xFFFFFF80`（即 `sbyte.MinValue = -128`），导致砍树/挖矿/破拆掉落物的 `itemData.zLevel == -128`（而玩家 `zLevel == 0`），直接写 `itemData.zLevel != playerZ` 会 100% 漏捡所有采集与破拆掉落！
- **正确写法**：
  1. 同楼层检查必须对齐原版 `NearbyItemInventoryPanel.RefreshGroundItemInventoryExecute`：先调 `VoxelSurfaceAnchor.IsSameLevel(player.standVz, bi.standVz)`，且仅当 `NetworkManager.isOnline && itemData.zLevel != sbyte.MinValue && playerZ != sbyte.MinValue` 时才比对 `zLevel`；
  2. 防回旋镖拉黑必须用 `[ThreadStatic] InIntentionalPlayerDropDepth` 严格限定在真正的玩家手动丢弃 UI/按键作用域（`BasicItemUI.DropItem`、`DropDraggingGroupMembersToGround`、`DropMultiMembersToGround`、`NearbyItemInventoryPanel.OnAddItemData`、`HumanCharacterController.DropHoldingItem`）；
  3. 排除已部署陷阱（`deployedFlag`）、插怪箭矢（`stuckHost`）、集装箱隔墙（`NearbyItemInventoryPanel.IsSeparatedByContainerWall`），对带 `DropEffect` 弹跳中的新掉落物等 `dropFx.onGround` 落地瞬间再调 `bi.OnPickUp(null)`，并在拾取前做无副作用背包空间预检防满包重丢死循环。

### 🚨 铁律 13：【简 / 繁 / 英 多语言自适应（`LanguageController`）与原版名称字段优先级】
- **真相**：
  1. 原版 `LanguageController.GetLanguageType()` 返回枚举值：`0 = Chinese`（含简体及部分挂载在中文槽位的社区繁体语言包）、`1 = English`、`2+ = 其他外语（俄/日/韩/葡等）`；同时 `LanguageController.instance.currentPackId`（或 `LanguageController.GetText("UI_Backpack")` 等常见词条是否含繁体字如 `揹/櫃/槍/彈/醫/電/開/關`）可精准识别繁体中文语言包（如 `mod_zh-tw`）。
  2. `TerrainObjectAttr` 同时拥有 `chineseName`、`englishName` 与随语言刷新的 `name` 字段——若无脑优先读 `attr.chineseName`，会导致英文客户端看到中文容器名！`ItemAttr` 同理拥有 `itemName`（当前语言名）、`chineseName`、`englishName`。
  3. 自定义注册建筑（`BuildingAttr`）的 `name`、`description` 与 `TerrainObjectAttr` 名称需在语言切换回调中同步刷新，并清空分类物品目录缓存，这样按 `B` 打开建造菜单和容器筛选树时也会实时切换简/繁/英。
- **正确写法**：提供 `自动(Auto) / 简体 / 繁體 / EN` 四档（默认 `Auto`：识别到繁体包走繁體、`LanguageType == 0` 走简体、其余全部回退 English），读取容器/物品名称时按当前生效语言优先读取 `englishName`（英文模式）或 `name` / `chineseName`（繁/简模式）。

### 🚨 铁律 14：【多模组 `RecipeSearch` 跨层崩溃、挂机 Boehm GC 溢出与 `InventoryData.isLocked` 锁包保护（v1.9.7）】
- **真相**：
  1. 原版 `RecipeSearch.BuildKeys / Score / Normalize` 返回的 `RecipeSearch.Keys` 是 IL2CPP 引用对象；若将其存入托管 `Dictionary<int, RecipeSearch.Keys>`，当玩家订阅大量第三方物品 Mod（数千种 `ItemAttr`，且部分坏 Mod 物品 `itemName` 为 `null` 或缺字段）时，不仅容易在构建目录或首次存入时触发空指针崩溃，还会永久钉死数千个跨运行时 `GCHandle`！
  2. 打开终端挂机时，若 `OnGUI` 每帧 `new Il2CppStructArray<Vector3>(4)` 调 `GetWorldCorners`、每帧 `new Il2CppSystem.Collections.Generic.List<string>()` 查 `UIManager.IsWindowShowing`，且 `UpdateRangeVisuals` 每秒无条件 `Destroy` 并重新创建数十个 `LineRenderer` GameObject，几分钟内就会在 IL2CPP Boehm GC 中累积数万个待回收包装器，触发 `Fatal error in GC: Unexpected mark stack overflow` 弹窗闪退！
  3. 玩家背包或子包右下角小锁图标对应 `InventoryData.isLocked == true`；原版与自定义「放入同类 / 全部放入」（含 `InventoryButtonRow.OnStackSameClick`、`InventoryButtonRow.OnDepositAllClick`、`LootInventoryPanel.DepositSameKindItems`、`LootInventoryPanel.DepositAllItems`、`InventoryPanel.DepositAllItemsTo`）若未检查 `sourceInv.isLocked`，会把锁住的备战包里的物资一并抽走归类。
- **正确写法**：
  1. **100% 纯 C# 零 IL2CPP 拼音引擎**：使用 `CultureInfo("zh-CN").CompareInfo` 23 界标汉字二分法提取首字母（纯托管 `Dictionary<char, char>`），彻底零调用 `RecipeSearch`，并对 `ItemManager.instance.itemAttrDic` 逐项 `try/catch` 隔离坏 Mod 数据；
  2. **挂机零分配与状态签名缓存**：全局复用单一静态 `Il2CppStructArray<Vector3>(4)` 与 `Il2CppSystem.Collections.Generic.List`；`UpdateRangeVisuals` 计算位置+连线状态签名 `_lastRangeVisualSig`，无变化时 0 销毁 / 0 重建；`RebuildWindow` 复用未变套包副本，管理器 `Awake()` 挂载 `DontDestroyOnLoad`；
  3. **全入口锁包保护**：遍历随身背包及拦截上述全部 5 个「放入同类 / 全部放入」入口时，一律跳过 `inv.isLocked == true` 的背包及其内部所有子容器。

### 🚨 铁律 15：【`TurretRangeIndicator` 炮塔级正方形网格变形 & 抱起箱子 (`IsLifted`) 实时断连重接（v1.9.7）】
- **真相**：
  1. 原版 `TurretRangeIndicator` 由三层构成：`mesh`（含圆心 `APEX`、中段 `WAIST`、内亮带 `RIM_BAND_INNER`、外缘 `RIM` 同心圆环渐变填充网格）+ `outline` + `outlineShadow`（随镜头缩放自动调节像素线宽 `LateUpdate -> UpdateLineWidth` 的闭合 `LineRenderer`）。若正方形范围只画 `ElectricWireDisplay.CreateLine`，就只有 4 根细电线而丢失了炮塔地面半透明发光区域！
  2. 玩家按 `Q` 抱起箱子时，该 `TerrainObject` 并未销毁且 `activeInHierarchy` 仍为 `true`，仅 `obj.IsLifted / obj.isLifted == true`（且 `GameController.instance.playerCharacter.liftingTerrainObject == obj`；注意 `TerrainObject.liftedObject` 在 IL2CPP 元数据中是实例属性而非静态属性！）；放下箱子后，自建箱 `terrainObejctGUID` 不变，若视觉签名 `_lastRangeVisualSig` 只算 `c.Key` 而漏算 `c.WorldPos`，连线就会一直停在旧坐标直到开关界面才重绘！
- **正确写法**：
  1. **炮塔同源正方形发光范围**：先用微小参数差预热 `tri.Show` 破除同参缓存，再调标准 `tri.Show(center, radius, 0f, 360f, color)` 生成干净同心环渐变网格；随后将 `tri.mesh.vertices` 沿径向投影到正方形 `scale = r / max(|dx|, |dy|)`（并将最贴近 ±45°/±135° 的 4 条径向射线严格吸附到 90° 对角线以防四角缺角、保证内发光带等宽），同时将 `tri.outline` 与 `tri.outlineShadow` 顶点变形为正方形边界；
  2. **0 秒搬箱断线与重连**：在 `IsStorageContainer` 与 `IsBuiltAeTerminal` 中排除正在被抱起的物体（`IsLifted || player.liftingTerrainObject == obj`）；同时通过 `TerrainObject.LiftTerrainObject / PlaceTerrainObject / OnBuildFinish / DestroyTerrainObject` Harmony Postfix + `Update()` 帧级 `player.liftingTerrainObject` 指针监测实时维护 `_storageObjCache` 并清空 `_lastRangeUpdateTime`，且在状态签名 `_lastRangeVisualSig` 中纳入每个容器的实时 `WorldPos`。

### 🚨 铁律 16：【IMGUI 并排浮窗与原版 `ButtonsPanel / FoodStackPanel` 的 `MouseDown` 抢关陷阱（v1.9.8）】
- **真相**：
  1. 在非终端物品栏（玩家背包、普通箱子、地面物品）左键单击堆叠物品时，原版 `BasicItemUI.OnPointerClick` 会同时弹出 `ButtonsPanel`（拆解/丢弃/装填）或 `FoodStackPanel`。
  2. Unity IMGUI 的 `GUI.Button` 必须在 **`MouseUp`** 才触发点击；而当玩家在模组并排浮窗内按下鼠标左键（**`MouseDown`**）时，因坐标位于 `ButtonsPanel` 框外且防穿透护盾清空了 `EventSystem.RaycastAll`，原版 `ButtonsPanel.Update()` 会在 **`MouseDown` 当帧**立即调用 `ClosePanel()` 隐藏自身！
  3. 若模组在 `Update()` 中写「检测到 `ButtonsPanel` 关闭就连带关闭模组浮窗」，或每帧重算 `rightEdge = hasBtnRect ? btnGuiRect.xMax : slotGuiRect.xMax` 而不缓存 `btnGuiRect`，就会在 **`MouseDown` 与 `MouseUp` 之间**把模组浮窗提前关掉或横向瞬移 188px，导致按钮点击 100% 落空！
- **正确写法**：
  1. 绝不因 `ButtonsPanel` 隐藏而连带关闭模组浮窗（玩家若真点击 `ButtonsPanel` 按钮或空白处，IMGUI `EventType.MouseDown` 的框外检测早已 100% 自动收起模组浮窗）；
  2. 为 `ButtonsPanel.ClosePanel` 与 `FoodStackPanel.ClosePanel` 挂载 Harmony Prefix：当鼠标正位于模组数量浮窗内或正在拖动滑条时阻止其自关，同时缓存首次测得的 `_qtyLastVanillaBtnRect` 锁定浮窗坐标不跳动，待模组动作执行完毕后再统一调用 `ClosePanel()`。

### 🚨 铁律 17：【`InventoryData.isLocked` 在「世界锁箱」与「玩家随身锁包」上的双重语义隔离（v1.9.9）】
- **真相**：
  1. 在世界容器/载具上，`inv.isLocked == true` 代表地图上尚未撬开的密码箱/上锁箱，绝不可接入终端、计数或扣料；
  2. 但在玩家自身携带的背包/子包（`cd.inventoryData`、`eq.backpackItemData`、衣物口袋、包中包）上，玩家点击右下角小锁（`InventoryButtonRow.OnLockClick`）翻转为 `inv.isLocked == true` 仅代表**「防批量入库保护锁」**——原版 `InventoryData.GetTotalItemNumberByID`、`RemoveItems`、`AddItem`、`BasicItem.OnPickUp -> AddItemToCharacter` 以及拖拽绑定底部快捷栏（`ShortcutUI.SetShortcut`）均**完全无视随身栏位的 `isLocked`**！
  3. 唯独 `ShortcutUI.<SetIconImage>d__10.MoveNext` 会在 `WaitForEndOfFrame` 调用 `ShortcutManager.GetItemNumberByIdAndCookState(id, cookState)`，一旦返回 `<= 0` 就会当帧调用 `ShortcutUI.ClearShortcut()`！若模组的随身快照 `_snapshotPlayerOnlyCounts` 无条件写了 `if (inv.isLocked) continue;`，就会把玩家上锁背包里的物品算作 `0`，导致锁定背包里的物品怎么拖都放不进快捷栏，还会导致锁着主背包出门时随身自动拾取空间预检误判满包罢工！
- **正确写法**：
  1. **保留锁包保护的场景**：所有批量转移与拆包入口（存入身上全部物资、拆空衣物容器、自动拆包、5 处「全部放入 / 放入同类」）对随身包严格保持 `skipLocked = true`；
  2. **忽略随身锁状态的场景**：统计玩家自身物品（`_snapshotVanillaDirectCounts`、`_snapshotPlayerOnlyCounts`、`CountPlayerOnlyItemForShortcut`、`ShortcutManager.ResolveFreshestItem` 兜底、`IsItemInAnyCarriedPlayerInventory`）、随身自动拾取空间预检（`CanPlayerAcceptGroundItemWithoutOverflow`）以及角色自身建材扣料必须传入 `skipLocked = false`（仅对世界箱子/车辆传 `skipLocked = true`）。

### 🚨 铁律 18：【IL2CPP `s_Roots` 4,096 全局根表硬上限与全场景挂机零句柄铁律（v1.9.10）】
- **真相**：
  1. `GameAssembly.dll` 内置 Boehm GC 的动态根表 `s_Roots` 硬上限为 **4,096**（`GC_push_roots` 扫描期间无法扩容，超限即崩 `Fatal error in GC: Unexpected mark stack overflow`）。多模组玩家已被其他模组占走大半根槽位；而 `Il2CppInterop` 每次返回 `Il2CppObjectBase` 包装器都会调用 `il2cpp_gchandle_new`，每累积满 `992` 个未及时 Finalize 的包装器就会永久新增 1 个 `HandleData` 根区间！
  2. 站桩挂机（哪怕所有界面全关）的四大隐形句柄黑洞：
     - **快捷栏查询连带扫基地箱**：若快捷栏查询（`ShortcutManager.GetItemNumberById / GetItemNumberByIdAndCookState`）与基地箱子快照绑在同一个 `EnsureItemCountSnapshotFresh` 中（尤其当某格数量为 `0` 时跨帧 `Invalidate` 或 `cookState >= 0` 不走缓存），站在 30 箱大基地挂机每帧都会遍历数千格 `ItemData`，几分钟即爆满 4,096 根槽！
     - **`EventSystem.IsPointerOverGameObject` 与 `OnGUI` 每帧跨层**：每帧多次调用 `Mouse.current`、`.position`、`Event.current` 会每秒产生上千个短命 `Il2CppObjectBase` 包装器；
     - **近身交互卡委托泄漏**：周期调用 `(Action<Il2CppSystem.Object>)(_ => ...)` 会反复 `ConvertDelegate` 泄漏非托管委托与 `GCHandle`；
     - **地面掉落物未前置裁剪距离**：遍历 `BasicItem.activeObjects` 时若先读 `gameObject` / `GetComponent<DropEffect>()` 再判距离，全图数百件掉落物每 0.3 秒都会产生大量包装器。
- **正确写法**：
  1. **随身快照与基地箱子快照彻底物理拆分**：快捷栏只读纯随身快照（事件驱动由 `TryAddItem` / `DropOn` / `OnPickUp` 失效，支持 `cookState` 字典缓存，绝不因 `val == 0` 强制重扫，更绝不触碰基地箱子）；基地箱子快照独立按需缓存（挂机 TTL 12s）；
  2. **无模组界面时纯 C# 第一行短路**：`ShouldBlockVanillaWorldClickAtCurrentMouse`、`ShouldBlockVanillaUIRaycast` 与 `OnGUI` 在无可见模组 UI 时用纯 C# 布尔值第一行直接返回（0 次跨层调用），并缓存 `Mouse` 及其按钮/坐标控件引用；
  3. **委托与静态类型按 `IntPtr` 永久缓存 + 拾取先算距离平方 + 后台每 8s/40s 温和 `GC.Collect(0/1, Optimized) + WaitForPendingFinalizers()`**，确保 `il2cpp_gchandle` 槽位及时归还复用。

### 🚨 铁律 19：【宠物喂食/逗狗防误捡、家具双扣根治与 `NestedInventoryFix` 挂机 GC 护盾（v1.9.11）】
- **真相**：
  1. **喂狗与扔玩具底层机制**：原版喂宠物狗（`PetCharacterController.OnSelectFoodTool` -> `PetSystem.suppressDropNotify = true` -> `DropItemByPlayer` -> `feedingGroundItem`）、投喂流浪狗（`GOAPAgent_Pet.NotifyFoodDropped` -> `pendingFoodItem` / `PetSystem.groundItemClaims`）及扔网球逗狗（`PetSystem.NotifyToyThrown(BasicCharacterController, ItemData, BasicItem)` -> `pendingToyItem`）本质都是生成地面 `BasicItem` 让狗跑去吃/叼！自动拾取必须识别这些入口并跳过 `PetSystem.groundItemClaims` 与 `PetSystem.activePets` 正在认领/进食的目标。
  2. **地面家具建造扣料机制**：`BuildInfoPanel.UpdateBuilding` 本身就会调用 `playerCharacter.HasItem(id, 1f)` 与 `RemoveItemsFromCharacter(id, 1f)`！严禁在 `UpdateBuilding` 前额外执行「从仓库拉 1 个塞进 `cd.inventoryData` / `seq.inputItemList`」的预塞操作，否则当背包与仓库同时有材料（或口袋满格 / 装有套娃模组）时会造成双倍扣料！
  3. **第三方模组 `NestedInventoryFix` 挂机 GC 溢出与数量翻倍**：`NestedInventoryFix` 挂钩 `BasicCharacterController.GetTotalItemNumberByID` 并在玩家挂机期间每帧调用 `CharacterData.GetCarriedInventoryList()`，每秒泄漏 40,000+ 个 `il2cpp_gchandle` 撑爆 4,096 `s_Roots`，还会与终端模组的套包差额补偿叠加翻倍！
- **正确写法**：
  1. 对本地玩家 `BasicCharacterController.GetTotalItemNumberByID` 挂载 `[HarmonyPrefix] [HarmonyPriority(Priority.First)]`，用事件驱动（挂钩 `TryAddItem` + `RemoveItem` + `RemoveItems`）的纯 C# 快照直接接管返回并跳过 `NestedInventoryFix` 的每帧 `GetCarriedInventoryList()` 风暴（同时用 `[ThreadStatic] FastCountHandled` 防止 HarmonyX 在 Prefix 返回 `false` 后仍执行自身 Postfix）；
  2. `RemoveItemsFromCharacter` Postfix 挂载 `[HarmonyPriority(Priority.Last)]`，严格按 `requestedNumber - sum(resultList where itemId == id)` 单点差额补扣。

### 🚨 铁律 20：【改枪/修枪/密码锁重开虚拟容器幽灵空壳吞枪陷阱、改枪台直取外部配件静态扣料与套娃循环防吞（v1.9.12）】
- **真相**：
  1. **虚拟容器幽灵空壳吞枪与副本改枪失真**：原版 `WeaponModifyPanel`、`CombinationLockPanel` 打开时会抓拍 `LootInventoryPanel` 堆栈并在关闭时调用 `RestoreLootStackFromContext()` 重开先前的 `InventoryData`。若模组已在期间清除了虚拟汇总窗口 `_windowInv`，重开后玩家面对的是一个无人管理的空壳，后续拖入的武器会在下次清理时被连同吞掉；同时终端物品若仅传影子副本去改枪或修理，改动不会落回原箱。
  2. **`BasicCharacterController.RemoveCarriedItemFromCharacter` 为静态方法**：改枪台 `WeaponModifyPanel.InstallCandidate(ItemData part)` 调用该方法从随身携带列表扣减配件；因其属于 `static bool RemoveCarriedItemFromCharacter(CharacterData, ItemData, bool)`，Harmony 补丁**严禁声明 `__instance`**（必须使用 `__0, __1, __2, ref bool __result`），且仅应从随身寻找失败且位于 `InstallCandidate` 作用域内的外部终端来源字典精确扣减 `1` 件。
  3. **套娃循环与交易面板隔离**：`DepositAll` / `StackSame` / `HandleQuantity` 若未设筛选规则或未锁包直接透传原版，或未递归检测 `DoesInventoryContainTarget(it.inventoryData, dst)`，会将包含子包的母包整只塞进子包造成吞物与复制；同时 `TradePanel._instance` 激活时必须禁用左键数量滑动窗，避免交易界面逃课；`RecipeDetailsPanel.RefreshHeldItemNumbers` 必须读取 `CraftPanel._instance`（严禁 `.instance`）并以 `HashSet<IntPtr>` 对随身、工作台材料栏、原版附近箱子与终端容器去重汇总。
- **正确写法**：
  1. 挂钩 `LootInventoryPanel.OpenPanelCore` + `Update()` 轮询兜底检测 `!_windowOpen && !_openingTerminalInternal && !_inCloseWindowInternal` 时是否重开了 `_windowInv`，**严禁**在 `lp.OpenPanel(_windowInv, ...)` 之后才把 `_windowOpen = true`（必须在进入 `lp.OpenPanel` 前用 `_openingTerminalInternal = true` + `_windowOpen = true` 加锁并清空重开标记，否则 `OpenPanelCore` Postfix 会误判自触发并形成「关窗立即自动重开」死循环）；仅当确实因 `WeaponModifyPanel` / `CombinationLockPanel` 挂起终端时才允许 `_expectExternalWindowRestore` 在弹窗彻底销毁（`!_cachedModalCoveringInventoryUi`）后的下一帧无缝恢复终端，其余幽灵重开一律抢救物品并关闭空壳；
  2. 挂钩 `WeaponModifyPanel.OpenPanel`、`CombinationLockPanel.OpenPanel`（`Prefix + Postfix` 在第 0 帧调用 `SuspendWindowForSubModal()` 即刻退场防重叠）、`BasicItemUI.RepairItem/RepairRangedWeapon/RepairAllGunParts` 与静态 `RepairRangedWeaponWithParts/RepairAllGunPartsOf`，将影子副本切换为原箱 `Original`，改动后即时写回 `Owner`、`Copy` 与联机同步；
  3. 仅在背包/箱子/终端任一界面存在时通过各模态弹窗 `._instance` 只读字段（如 `WeaponModifyPanel`、`PauseMenuPanel`、`ItemCodexPanel`、`LetterPanel`、`GenericConfirmPanel`、`PDAPanel` 等，**严禁调用懒加载 `.instance`**）及 `PlayerInventoryPanel` 父级 `CanvasGroup.alpha < 0.85f` 检测遮挡，被遮挡时隐藏 IMGUI 侧翼/顶栏按钮并同步失效防穿透护盾。
  4. 对 `WeaponModifyPanel.GetCandidates` 注入口径兼容且未套娃冲突的终端配件与 `isShellCollector` 收集袋，并用 `InstallCandidate` + 静态 `RemoveCarriedItemFromCharacter` 后置补丁扣减外部来源 `1` 件并派发无人机与联机广播。

### 🚨 铁律 21：【2D 角色/异形原版融图画风、多段关节与实机渲染规范 (`ZedNemesis2DRig/v5`)】
> 完整细则、色板十六进制表、标准零件尺寸与后续 Batch 2/3 军团总表已冻结于：**`ZED_NEMESIS_ART_AND_ROADMAP.md`**。
- **核心 6 项强制规范**（新敌人、新生物与自定义 NPC 制作前必检）：
  1. **纯 2D 纸片分层 + 零外黑框融图（`blkBorder < 12%`）**：人体/衣物/血肉部件**严禁扩绘 1px 死黑外描边**（使用 `finalize_vanilla_body` 做“左上提亮 + 右下自色相沉暗 + 微颗粒肌理”），仅硬表面武器/金属盾/背包采用微弱自色相收边（`finalize_vanilla_gear`）。
  2. **原生双 PPU 与 `1:1` 骨架比例**：身体部位按 `PPU=32`（标准人形大腿 `12×17`、小腿 `11×16`、战靴 `14×10`、V 字背心 `26×30`、紧凑方头 `16×16`）、枪械/盾牌按 `PPU=64` 精绘（二值透明 + 左上 `2×2` 全透明 + 瞄具箍锁紧导轨零悬空），实机 `VisualScale` 收束至 **`1.06f ~ 1.12f`**，确保身高与像素颗粒双重对齐主角。
  3. **低饱和废土质感**：禁止高饱和玩具霓虹色块、光滑正圆球/几何圆锥以及 `sin*cos` 棋盘格子，大块血肉/脓泡用域翘曲有机噪点（`organic_blob`）与中段弯折角刺（`jagged_horn`），微弱发光体必须缩进粗糙金属/腐肉孔隙中作为点睛高光。
  4. **双骨 IK 多段关节 & 兽类纯两面**：双足使用 2 节手臂（手肘下垂弯折、远臂拆分胸前后层、背面武器压入包后）+ 3 节腿；四足/矮长潜行兽强制锁定**纯左/右两面横版（`isBack = false`）**；肩甲与针剂外扩防撞脸，盾牌必备内面副图。
  5. **贴地真实阴影与全套自检**：阴影中心仅统计贴地脚/爪接触跨度（剔除凸出背囊），所有新强敌须通过 `192` 帧离线自检并输出 `1:1` 原版对比板经人工视觉复核后再编译进游戏。
  6. **IL2CPP 隔离防隐身与真实扣血**：`NemesisVisualRoot` 脱离宿主节点挂载到 `Character` 层，通过 `_poseRoot.localScale.x` 镜像并固定 `sr.flipX = false`，全员 `Texture2D/Sprite` 钉入 `PinnedObjects`；伤害链路覆盖徒步真实躯干 `CharacterBodyPart`、重甲载具分级伤害及 `GetClosestBodyPoint` 贴壳表面测距。

### 🚨 铁律 22：【模组 AI 拟音音效与动态视频生成模型锁死规范（Google Flow `Omni 1.2 Flash`）】
- **强制锁定主力模型（2026-11-19 夕月小朋友拍板）**：通过音频/视频生成工坊为《隔离区》各模组生成枪械、机甲、异形或重工机械的**无配乐棚拍英语拟音视频**（剥离 `.wav` 音效母带）及宣传动画，底部模型菜单**必须锁定选择 `Omni 1.2 Flash`**（数据更多、物理质感更强）。
- **旧模型停用与防降级红线**：`Omni 1.1 Flash`、`Veo 3.1 - Fast`、`Veo 3.1 - Quality` 均已标注将于 **12月5日停用**；**严禁为省点数降级选用 `Veo 3.1 - Lite`**。
- **棚拍防串味与亲耳验收**：单刷音效视频必须全程使用全英文棚拍拟音提示词并附加防配乐锁（`isolated crisp foley sound effect, studio sound design, NO background music, NO musical score, NO speech, NO vocals`）；剥离导出后必须调用 `read_file` 亲耳多模态试听自审通过后再合入模组。

### 🚨 铁律 23：【全品类图片与像素美术资产「云端高清母版 → 原版对标 → 像素精修」强制流水线】
> 完整五步工艺、云端三大通道选型、品类尺寸/PPU 基准、防糊缩精修标准与目录约定已冻结于：**`ZEDZONE_PIXEL_ART_PIPELINE_SPEC.md`**。
- **强制立项铁律（2026-11-19 夕月小朋友拍板）**：凡为《隔离区》任何模组制作具象图片/像素美术资产（矿脉、树木、建筑/工业设备、物品/材料图标、工具武器、技能图标、角色/怪物部件等；仅纯功能性 UI 9 宫格边框可豁免），**严禁跳过高清母版直接靠几何绘图代码凭空硬画最终资产**！
- **五步强制闭环**：
  1. **提取原版基线**：先从 `resources.assets` / `sharedassets0.assets` 提取同品类原版贴图锁定尺寸、PPU、2.5D 视角与低饱和废土色域；
  2. **云端生高清母版**：经内置 `image-generator`、`tbk-ai-draw`（`gemini-nano-banana-2.1` 文生图 / 带原版风格图生图）或 Google Flow `Nano Banana Pro`（4K）生成纯色孤立无阴影高清概念母版，存入 `hd_masters\` 并先目视验收；
  3. **原版同框对标**：把高清母版与原版贴图并排比对，保留母版的真实体块/零件结构/材质肌理，同时将色温饱和度、接地底线与高光克制度对齐原版；
  4. **高清引导像素精修**：严禁糊缩交差！执行精准抠图去晕边、结构保真降采样、原版废土有限色阶量化、严格二值透明（`Alpha ∈ {0, 255}` + 左上角 `2×2` 全透明）、原版自色相收边及 `1×` 可读性高光重塑；
  5. **三联同框视觉验收**：必须生成「原版贴图 × 云端高清母版 × `1×`/`3×` 最终像素图」同框审阅板并经 `read_file` 亲自目视自审通过后，方可交付夕月小朋友或合入 DLL！

### 🚨 铁律 24：【新暗坑与底层新知识收尾必同步回填】
- **长期沉淀铁律（2026-11-20 夕月小朋友拍板）**：每次完成《隔离区》源码分析、模组开发或故障定位结束时，若新发现任何尚未收录进 [`ZEDZONE_FULL_CODE_PITFALLS.md`](ZEDZONE_FULL_CODE_PITFALLS.md) 的底层暗坑、原版拼写误差、对象池/渲染/存档机制或通用避坑经验，必须第一时间按「外部备份 → 依据实测证据补录 → 回读核验」流程补全进百科全书，持续滚雪球式沉淀团队知识库。

### 🚨 铁律 25：【全品类原版风特效（VFX）双路流水线、六层融图与无缝淡出强制规范】
> 完整规范、原版贴图 PPU/尺寸表、6 层融图积木与双模验收流程已冻结于：**`ZEDZONE_VFX_PIPELINE_SPEC.md`**，黄金打样样板工坊位于 `VfxPreviewStudio`。
- **强制立项铁律（2026-11-22 夕月小朋友打样实审拍板）**：
  1. **严禁纯几何硬凑特效**：所有新敌人、新武器与新装备特效按「**路线 A（原版 `FX/*` & `BulletTrail_HDR_*` 调色重组）** ＋ **路线 B（原版基准 → 云端高清母版 → 像素精修 → 6 层融图壳）**」双路执行，彻底告别大号亮绿圆点或单色粗折线；
  2. **像素＋烟火＋光痕混搭**：任何能量/爆燃/喷射特效必须搭配低饱和废土色阶、`1~2px` 硬像素火星碎渣、瞬时 `Light2D` 照亮周边与地面留痕贴花，充能指示格必须嵌入暗钢底框，禁止悬空漂浮；
  3. **周期无缝与消散零重叠红线**：横向滚动条带须做 `100%` 预乘周期交叉融合并通过 `4×` 半透明平铺复核；**直线激光/光束严禁分段或 `+2px` 叠盖拼接**，**折线电弧/喷流须先满透离屏合图（或单条 `LineRenderer`）再统一淡出**，杜绝消散过程浮现等距亮斑；
  4. **三件套验收闸门**：交付或进 DLL 实装前须同时产出「三联溯源审阅板」「昼夜实景对比图」与「单文件交互预览台 HTML（`node --check` 零错）」，经 `read_file` 亲眼目视审片通过后方可放行！

### 🚨 铁律 26：【所有独立模组界面必须支持 `Tab` 与 `Esc` 一键关闭且不误弹背包】
> **永久通用 UI 硬规则（2026-11-22 夕月小朋友明确指令）**：凡模组内独立的控制台、终端、工坊、装配台与遥控面板，**必须默认支持同时按 `Tab` 键和 `Esc` 键干净关闭**，且按 `Tab` 关闭时绝不能顺手把原版角色背包界面按出来！
- **双保险标准实现（已在 `ZedRV v1.2.2` / `ZedIndustry` 验证通过）**：
  1. **IMGUI 截获 `Tab`**：在 `OnGUI()` 判定窗口开启后，第一时间检测 `Event.current.keyCode == KeyCode.Tab || Event.current.character == '\t'`，在 `KeyDown` 阶段执行 `GUIUtility.keyboardControl = 0;`（**严禁调用 Unity 2023 已裁剪的 `GUI.FocusControl`，否则 Cecil 门禁报 `STRIPPED_UNITY_CALLS`**）、`ArmClickBlock(0.25f)`、武装 `0.18s` 防误弹背包抑制期、执行关窗并调用 `Event.current.Use()`；
  2. **Harmony 阻断 `TryOpenPlayerPanel`**：除 `[HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.TryClosePanels))]` 处理 `Esc` 外，必须同时挂钩 `[HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.TryOpenPlayerPanel))]` Prefix（已实测 `VA=0x181042BA0, shares=1` 非 ICF 共享函数，二进制安全）——若当前正开着模组窗口则关闭并返回 `false`，若尚在 `0.18s` 抑制期内也直接返回 `false`；
  3. **标题栏提示与隐私边界**：独立窗口标题栏右上角关闭按钮旁明确标出 `Esc / Tab 关闭`；面向玩家的界面文本与预置命名中严禁硬编码作者私人姓名。

### 🚨 铁律 27：【全模组联机同步永久禁用 `NetChatSync`，强制采用零前置 4 号独立二进制专线】
> **永久联机架构硬规则（2026-11-30 夕月小朋友 4 人实机压测拍板 + 全家桶三模组落地验证）**：经 `ZedDevToolkit v1.1.0` 4 人满房真实 UDP 回环实机压测实证，150KB 痛车 3 人广播时，旧 `NetChatSync` 聊天方案需发 `4209` 条且阻塞 `4.68s`、最低跌至 `29 FPS`；而 4 号独立二进制专线仅 `114` 包（降 `97.3%`）、耗时 `0.36s`（快 `13` 倍）、0 号主车道积压 `0`、稳跑 `92 FPS`！
- **开发强制准则**：
  1. **永久禁用 `NetChatSync` 传模组数据**：严禁借壳 `NetChatSync.SendChat` / `OnHostReceive` / `ShowSpeechBubble` 传送任何模组指令或数据（仅 `ZedCloudWorld` 等直接向玩家聊天框播报人类可读公告的场景除外）；
  2. **零前置独立内嵌 `*DirectNet.cs`**：各模组各自内嵌静态 `*DirectNet.cs`（严禁跨模组硬引用前置 DLL），向 `NetCodec.s_handlers[MOD_MSG_ID]` 注册持久委托并走 `ChannelModTransfer = 4` (`DeliveryMethod.ReliableOrdered`)，未装模组客户端自动静默忽略；
  3. **全服唯一 `MSG_ID` 预留号段 (`57600 ~ 58000`)**：`57601=AETerminal`, `57602=ZedRV`, `57603=ZedTitanMech`, `57604=ZedNemesis`, `57605=ZedIndustry`, `57606=ZedArsenal`, `57855=ZedDevToolkit`；
  4. **公网流控与收发安全红线**：结合官方中继上限 `256 KB/s`，高吞吐二进制流严守 **`120 ~ 160 KB/s`** 黄金配额（原生二进制 `4096B/片` 或大文本 `3600~3800 字符/片` + `0.04s` 节拍，`<= 25 包/秒`）；房主中继变更广播必传 `except: CurrentRxPeer`（请求应答包除外）；`FRAME_BIN` 回调必传独立拷贝的 `byte[]`。

---

## 三、 核心系统挂钩速查表（Harmony Patch 指南）

| 目标玩法需求 | 关键类与方法 (`Assembly-CSharp`) | 核心机制说明 |
| --- | --- | --- |
| **注册新建筑 / 家具配方** | `ItemManager.LoadBuildingAttr` / `BuildingAttr` | 克隆原版相近建筑（如通讯终端 `buildingType`），赋予独立 `buildingId`（如 `889527`），注入 `buildingAttrList` 与字典。 |
| **建筑近身 F 键交互与 Y 键拆除** | `Character.ShowInteractObject` / `InteractChoicePanel` | 原版拆除按键通过 `InputManager.instance.GetKeyName(GameController.instance.dismantleInteractKey)` 获取（即 `[Y]` 键）；匹配交互项文本时注意先排除含 `"拆除"` / `"Dismantle"` 的项，防止把拆除项误改名。 |
| **工作台 / 随身制作直连附近箱子** | `Character.FindNearInventory` | 原版制作面板（`CraftingPanel`）通过 `character.nearInventoryDataList` 读取附近箱子；在 `FindNearInventory` Postfix 中把终端接入的箱子/车厢 `InventoryData` 加入该列表即可打通制作扣料。 |
| **B 键建造菜单 & 地面蓝图按 F 投料** | `Character.GetTotalItemNumberByID(int, bool)`<br>`Character.HasItem(int)`<br>`Character.RemoveItemsFromCharacter(int, int)`<br>`ConstructionPanel.CheckHaveEnoughMaterials`<br>`ConstructionPanel.ShowBuildingInfo`<br>`BuildMaterialUI.SetBuildMaterial` | 原版建造系统完全不看 `nearInventoryDataList`！必须同时挂钩左侧卡片绿点检查（`CheckHaveEnoughMaterials`）、右侧详情数字与隐藏红字警告（`ShowBuildingInfo` + `materialLackText`）、地面蓝图面板数字（`BuildMaterialUI.SetBuildMaterial`）以及角色扣料差额补扣（`RemoveItemsFromCharacter`）。 |
| **熔炉 / 篝火 / 发电机自动续燃料** | `TerrainObject.UpdateObject` / `ObjectData` | 检查 `objectData` 的燃料与原料槽位，低于阈值时自动从接入箱子调拨对应物品并发送同步包。 |
| **多人联机同步（房主 + 客户端）** | `ZedZone.Net.NetCodec.s_handlers`<br>`LiteNetLib.NetPeer` (`ChannelModTransfer = 4`)<br>`ZedZone.Net.NetSharedInventory` | **强制走零前置 4 号独立二进制专线**（每模组内嵌 `*DirectNet.cs` 绑定专属 `57601~58000` 号段，严禁再挂 `NetChatSync` 传模组数据）；修改箱子或车辆物品状态时同步配合 `NetSharedInventory.SerializeItem` 等原版接口维持存档一致。 |

---

## 四、 原版废土暗黑琥珀 UI 视觉规范（复刻原版画风必用）

当模组需要绘制自定义侧边栏或控制面板时，严格使用以下配色与字体获取方式，可与原版界面浑然一体：

- **原版字体获取**：`ToolSelectPanel.GetFont()`（兜底 `GUI.skin.font`）
- **主面板底色**：深炭黑 `new Color(0.075f, 0.075f, 0.078f, 0.97f)`（`#131314`）
- **工业细边框**：暗钢灰 `new Color(0.20f, 0.20f, 0.21f, 1.0f)`（`#333336`）
- **顶部标题栏底色**：深铁灰 `new Color(0.115f, 0.115f, 0.12f, 1.0f)` + 左侧 3px 废土琥珀金边条
- **原版标志性废土琥珀金（选中/强调色）**：`new Color(0.85f, 0.50f, 0.16f, 1.0f)`（`#D98029`），高亮态 `new Color(0.92f, 0.58f, 0.22f, 1.0f)`
- **常规按钮底色**：`new Color(0.12f, 0.12f, 0.125f, 0.98f)`，悬停态 `new Color(0.17f, 0.17f, 0.18f, 0.98f)`
- **禁用字符提示**：原版字体不含 Emoji（如 `🛸`、`🔍`、`🔧` 会显示成方框 `□`），界面文案一律使用纯中文或基础几何符号（`▲`、`▼`、`·`）。
- **标准关闭热键（硬规范）**：所有独立窗口必须同时支持 `Esc` 与 `Tab` 干净关闭（双挂 `CharacterInput.TryClosePanels` + `CharacterInput.TryOpenPlayerPanel` 防误开背包，禁用 `GUI.FocusControl`），并在标题栏右侧展示 `Esc / Tab 关闭` 小提示。

---

## 五、 夕月全家桶模组状态与跨模组联动总索引

> **跨会话协作必读**：开发或升级下列任一模组时，如涉及合成配方、建筑建造材料、强敌战利品或仓储自动化，**必须同步查阅《废土重工与生化矩阵》总计划文件**，严格遵守「**未装 `ZedIndustry` 走原版材料兜底、装了 `ZedIndustry` 按 `xiyue.industry.*` GUID 动态热升级**」的零硬依赖桥接契约！所有含联机同步的模组必须遵守 **铁律 27** 使用下方专属 `MSG_ID` 走 4 号独立二进制专线。

| 模组名称 | `MOD_GUID` | 联机专线 `MSG_ID` | 建筑 ID 预留段 | 状态 / 计划文档 |
| :--- | :--- | :--- | :--- | :--- |
| **避难所智能仓储终端 (`AETerminal v2.1.1`)** | `com.xiyue.zedzone.aeterminal` | `57601`（4 号专线已实装） | `889527`（`889520 ~ 889549`） | [`AETerminalPlugin.cs`](../mods/AETerminal/src/AETerminalPlugin.cs) |
| **废土军械与战术大修 (`ZedArsenal`)** | `com.xiyue.zedzone.arsenal` | `57606`（4 号专线已实装） | 无独立建筑 | `ZED_ARSENAL_STATUS.md` |
| **双足重装泰坦机甲 (`ZedTitanMech v2.3.2`)** | `com.xiyue.zedzone.titanmech` | `57603`（4 号专线+4KB 涂装已实装） | `889550 ~ 889589`（Stage 2B 机甲工厂） | `ZED_MECH_STATUS.md` |
| **反机甲强敌先遣军团 (`ZedNemesis`)** | `com.xiyue.zedzone.nemesis` | `57604`（预留） | 无独立建筑 | `ZED_NEMESIS_STATUS.md` / **`ZED_NEMESIS_ART_AND_ROADMAP.md`（v5 画风宪章 & 二/三批规划）** |
| **废土重工与生化矩阵 (`ZedIndustry`)** | `com.xiyue.zedzone.industry` | `57605`（预留） | `889600 ~ 889699`（新矿木 & 重工生化设备） | **`ZED_INDUSTRY_PLAN.md`（跨模组动态配方桥接规范）** |
| **废土专精与技能图标大修 (`ZedSkillOverhaul`)** | `com.xiyue.zedzone.skills` | 无独立专线 | 技能节点 `890000 ~ 890999` | **`ZED_SKILLS_PLAN.md`（原版 94 图标像素重制 + 九大联动专精树总规划）** |
| **废土领地与建筑扩充 (`ZedStrongholds`)** | `com.xiyue.zedzone.strongholds` | 无独立专线 | `889700 ~ 889899`（阵营要塞 & 日常新建筑） | **`ZED_STRONGHOLDS_PLAN.md`（四大阵营领地 + 四大日常建筑蓝图 & Stage 1 沙盘）** |
| **房车与移动小家 (`ZedRV v2.1.5`)** | `com.xiyue.zedzone.rv` | `57602`（4 号专线+4KB 痛车已实装） | `889900 ~ 889999`（双款房车 + 16款通用家具 + 改装件） | **`ZED_RV_PLAN.md`（轻型复古+重型重工双款房车 & 透明屋顶真空间总规划）** |
| **联机压测与开发调试工具箱 (`ZedDevToolkit v1.1.0`)** | `com.xiyue.zedzone.devtoolkit` | `57855`（4 号专线压测调试通道） | 无独立建筑 | [`ZedDirectNet.cs`](../mods/ZedDevToolkit/src/ZedDirectNet.cs) / `net_stress_20261130_001833.txt` |
