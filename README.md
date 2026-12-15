# ZED ZONE Mods — 《隔离区-丧尸末日生存》原创模组开源全集

> **📢 毕业与全面开源公告（2026-12-16）**  
> 本系列《隔离区》(ZED ZONE) 原创模组现已适配官方 **`V1.1.0`** 并正式封版。原作者 **夕月 (xiyue)** 接下来将专心投入原创独立游戏《星壁物语》的开发，现将名下 **全部 9 款原创模组源码与资产（含 5 款已发布工坊作品 + 4 款尚未上架的 WIP 原型模组）** 以及深度沉淀的 **《隔离区 IL2CPP 代码防坑大全》(`docs/ZEDZONE_FULL_CODE_PITFALLS.md`)** 与 **《模组开发避坑与架构宝典》(`docs/ZEDZONE_MOD_DEV_BIBLE.md`)** 按 **MIT 协议** 全面开源！  
> 欢迎各位社区开发者、模组作者与玩家自由 Fork、学习、接力维护或二次创作。
>
> **📢 Open-Source & Sunset Notice (2026-12-16)**  
> This ZED ZONE mod series has been updated for official game version **V1.1.0** and is now feature-complete. The author (**xiyue**) is moving on to develop an original indie game. All **9 original mods** (5 Workshop releases + 4 unfinished WIP prototypes) along with our comprehensive **IL2CPP Modding Pitfalls Encyclopedia & Dev Bible (`docs/`)** are now open-sourced under the **MIT License**. Community forks, fixes, and derivative works are warmly welcome!

---

## ⚠️ 前置依赖与权利边界 / Prerequisites & Attribution

- **必需前置加载器（非本仓库作者制作）**：  
  全部模组运行均依赖第三方作者制作的 Steam 创意工坊前置工具 **《ZED ZONE 代码模组加载器》（`ZedModsLoader`）**：  
  👉 [Steam Workshop ID: `3834614258`](https://steamcommunity.com/sharedfiles/filedetails/?id=3834614258)  
  **说明**：`ZedModsLoader` 及其配套官方模板示例（`ExampleMod`、`HarmonyOnlyMod`、`ScriptModExample`）均**不是**本仓库作者开发，因此本仓库严格遵守边界，**不包含**加载器任何文件及游戏本体程序集。编译或运行模组前请先在创意工坊订阅并按说明安装该加载器。

---

## 📦 全部 9 款原创模组一览 / All 9 Original Mods

### 1. 已上架 Steam 创意工坊作品（5 款 / Released on Steam Workshop）

| 模组目录 | 中文名称 / 简介 | 当前封版 | Steam 创意工坊 |
| :--- | :--- | :--- | :--- |
| [`mods/AETerminal/`](mods/AETerminal/) | **避难所智能仓储终端**：全箱网联存取、制作建造跨箱扣料、无人机空投、防误拆保护 | `v2.1.4` | [Workshop 3837536724](https://steamcommunity.com/sharedfiles/filedetails/?id=3837536724) |
| [`mods/ZedArsenal/`](mods/ZedArsenal/) | **废土军械与战术大修**：枪械拓展、战术配件、护甲词条与强化版下挂榴弹/霰弹体系 | `v2.0.2` | [Workshop 3842635321](https://steamcommunity.com/sharedfiles/filedetails/?id=3842635321) |
| [`mods/ZedRV/`](mods/ZedRV/) | **房车与移动小家大修**：3D 车厢建造装修、痛车喷漆工坊、车顶炮塔与移动基地循环系统 | `v2.1.10` | [Workshop 3846715855](https://steamcommunity.com/sharedfiles/filedetails/?id=3846715855) |
| [`mods/ZedTitanMech/`](mods/ZedTitanMech/) | **重装泰坦模块化机甲**：总装龙门架建造、17 类高清 3D 模块化机甲部件与防卡材料配方 | `v2.3.4` | [Workshop 3849251744](https://steamcommunity.com/sharedfiles/filedetails/?id=3849251744) |
| [`mods/ZedRoadFix/`](mods/ZedRoadFix/) | **道路修缮与驾驶辅助**：修路修复工具、野外道路接驳与自动驾驶舒适度修正 | `v1.1.0 兼容版` | [Workshop 3846459735](https://steamcommunity.com/sharedfiles/filedetails/?id=3846459735) |

### 2. 未上架开发中原型（4 款 / Unreleased WIP Prototypes）

| 模组目录 | 中文名称 / WIP 进度与遗留说明 |
| :--- | :--- |
| [`mods/ZedIndustry/`](mods/ZedIndustry/) | **废土重工与生化矩阵（WIP）**：重工业设备、动画帧、自动化导管物流、矿床勘探与跨模组动态配方桥接框架已完成核心骨架，尚未最终平衡打包上架。 |
| [`mods/ZedNemesis/`](mods/ZedNemesis/) | **反机甲强敌与势力攻防（WIP）**：四大敌对势力、3D 首领/无人机/哨塔与钢铁要塞原型已成型；为控制开源仓库体积，本仓库仅收录模组运行时资产（约 45 MB），未包含 816 MB 的原始无损 BGM 母带。 |
| [`mods/ZedCloudWorld/`](mods/ZedCloudWorld/) | **世界存档云同步实验模组（WIP）**：支持本地目录与 WebDAV 后端的联机/云端世界存档打包与同步原型，未做大规模实机发布。 |
| [`mods/ZedDevToolkit/`](mods/ZedDevToolkit/) | **内部开发调试与联机压测工具箱（WIP）**：虚拟队友回环压测 (`DevLoopbackBot`)、跨岛传送诊断、4 号二进制专线吞吐检测等开发辅助工具。 |

---

## 🛠️ 编译与二次开发指南 / Build & Modding Guide

### 推荐方式：零 Visual Studio / .NET SDK 一键编译（PowerShell 7 + Roslyn）

每个模组的 `src/` 目录都附带一个 `build_*.ps1` 脚本，直接调用游戏 `BepInEx\core\` 自带的 `Microsoft.CodeAnalysis.CSharp.dll`（Roslyn）与 Mono.Cecil / LibCpp2IL / Iced 二进制门禁进行编译与 Harmony 安全检查。

1. 先确保已在 Steam 安装《隔离区》(ZED ZONE) 并安装前置 **BepInEx 6 (IL2CPP)** 与 **ZedModsLoader (`3834614258`)**，启动过一次游戏以生成 `BepInEx\interop\`。
2. 安装并使用 **PowerShell 7 (`pwsh.exe`)**（Windows 自带的 PowerShell 5.1 无法加载 .NET 6 编译组件）。
3. 设置游戏根目录环境变量，并运行对应模组的构建脚本：

```powershell
$env:ZED_ZONE_DIR = "你的 Steam 路径\steamapps\common\ZED ZONE"
cd mods/ZedArsenal/src
pwsh -NoProfile -ExecutionPolicy Bypass -File ./build_zed_arsenal.ps1
```

编译产物会直接输出到 `<ZED_ZONE_DIR>\Mods\<ModName>\<ModName>.dll` 并自动同步已打包资产。

### `AETerminal` 的 `AE_HIDE_ME_AND_FIBER` 编译开关说明

- Steam 创意工坊公开正式版（`-PublicRelease209`）在编译 `AETerminal` 时传入了条件编译常量 **`AE_HIDE_ME_AND_FIBER`**，用于临时隐藏尚未完全定型的 ME 驱动器/存储卡与光纤中继杆内容：

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File ./mods/AETerminal/src/build_aeterminal.ps1 -DefineConstants AE_HIDE_ME_AND_FIBER
```

- 不加该参数直接编译，即可解锁源码内完整的试验性 ME 网络与光纤部分特性供参考学习。

---

## 📚 开源文档与代码防坑大全 / IL2CPP Pitfalls & Developer Docs

开发《隔离区》(Unity 2023.1.18f1 IL2CPP) 模组时踩过的全部底层暗坑、官方 API 拼写误差与二进制钩子规范已全部整理收录如下：

- [`docs/ZEDZONE_FULL_CODE_PITFALLS.md`](docs/ZEDZONE_FULL_CODE_PITFALLS.md) — **《隔离区》IL2CPP 代码防坑大全（约 762 KB · 12 章全源码深度扫雷百科全书）**：涵盖 89 个禁用 `Nullable` 补丁清单、官方拼写误差对照表、ICF 共享函数桩避坑、物体重量/炉温/电网/容器套娃红点机理及合法存档扩槽规则。
- [`docs/ZEDZONE_MOD_DEV_BIBLE.md`](docs/ZEDZONE_MOD_DEV_BIBLE.md) — **《隔离区》模组开发避坑与架构宝典（约 52 KB）**：总结木材 ID=0 陷阱、UI 懒加载锁死鼠标、IL2CPP `GUI.DrawTexture` 闪退、4 号独立二进制专线规范、原版暗黑琥珀 UI 色值表等 27 条核心实战铁律。

---

## 📄 开源协议 / License

本项目全部原创源码与自制模组资产以 [MIT License](LICENSE) 开源授权发布。  
（仅请注意：`ZED ZONE` 游戏本体的商标、原版美术/音频及反编译衍生参考信息归原游戏开发商所有；第三方模组加载器 `ZedModsLoader` 归原加载器作者所有。）