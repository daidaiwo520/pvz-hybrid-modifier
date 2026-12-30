# 植物大战僵尸杂交版 0.35.1 修改器（电脑独立窗口版 · v1.8.1）

给《植物大战僵尸杂交版》重制版 **0.35.1（Godot 4.8 / .NET 10 C# 版）** 做的轻量修改器，不破坏游戏本体文件。

- **💻 电脑独立窗口版（本项目，`dist/PVZHE修改器.exe`，约 184 KB，仅限 Windows 电脑）**：游戏外独立桌面窗口，已将桥接模组 `pvzhe_trainer_bridge.pmod` 内嵌到 `.exe` 中，支持全局快捷键、窗口置顶、「操作不暂停」、自动识别新版 `PVZHE-0.35.1.exe`、一键安装并启动与渲染接口切换。
- **📱/💻 游戏内置悬浮窗版（同级目录 `../pvz-hybrid-modifier-mobile`，约 72 KB，手机 Android & 电脑 Windows 通用）**：纯 `.pmod` 单文件模组，直接在游戏内渲染悬浮球与 5 标签面板（展开自动静默冻结游戏时间）。

![智能场景 - 实机联调](docs/images/smart-online.png)

---

## 更新日志（v1.8.1 · 适配游戏 0.35.1）

- **全面兼容 0.35.1（Godot 4.8 / .NET 10.0.11 裁剪环境）**：基于 0.35.1 最新 `PlantsVsZombies.dll` 与 .NET 10 裁剪程序集重新编译桥接模组，逐项验证所有直接引用与反射目标（0 缺失类型、0 缺失成员）。
- **适配新版主程序命名 `PVZHE-0.35.1.exe`**：更新自动扫描游戏程序、运行状态检测与自动切回游戏窗口逻辑，按官方启动补丁优先级匹配 `植物大战僵尸杂交版` / `PVZHE` / `植物大战僵尸` / `PlantsVsZombies`，并优先选择最新版本。
- **顶部版本号动态同步**：窗口标题栏默认显示 `0.35.1`，连接游戏后自动同步读取游戏实时版本号。
- **桥接版本升级至 `1.8.1`**：替换新版 `.exe` 后自动识别旧版 `1.8.0` 桥接模组并支持一键更新。

---

## 核心特色与功能概览

- **智能场景（自动识别组件与阵营）**：
  - 按当前场上真实组件（迷雾、罐子、传送带、老虎机、宝石迷阵、观星、警戒线、传送门、锤子、小推车、大脑、手套等）动态展示对应开关与操作，原生兼容官方关、DIY 自制关与 Mod 关。
  - 进入「我是僵尸 / 我是僵尸 2」自动切换暗紫主题，阳光栏切为脑光，功能切为僵尸无敌、植物一击必杀、僵尸狂暴加速、清空敌方植物。
- **核心修改能力**：
  - **资源与卡牌**：真正无限阳光（0 消耗不改乱数值）、阳光/金币/钻石自定义、卡牌无冷却、五倍种植、自由种植、扩展 14 卡槽、局内唤起内置选卡（传送带支持多选连选与顶部浮动撤销栏）、特效铲子切换。
  - **战斗辅助**：植物/僵尸/大脑无敌、一击必杀、无限火力（6 倍攻速）、僵尸狂暴加速（3 倍速）、全场定身、点击改血量（单个 / 当局同类型 / 永久同类型）、僵尸肢解特效、集体魅惑、清空护甲、植物满血、清障碍、小推车恢复/移除、一键过关。
  - **波次与倍速**：1.0x–8.0x 自定义加速倍率（自动记住偏好）、精准跳波、无尽/生存跳轮、暂停波次、禁刷僵尸及全套小游戏辅助。
  - **花园、商店与存档**：商店免费、花园消耗品全 999、一键解锁花园升级与蜗牛、全植物成熟收币、自定义智慧树高度、永久解锁特性/关卡/卡牌、一键备份与还原存档。
- **操作不暂停 & 快捷键**：切到修改器操作时游戏不暂停，切到其他软件仍正常暂停；支持全局快捷键 `F1`–`F6`（可在「进度与解锁」页开关）。

| 常规模式（植物阵营 · 翠绿主题） | 我是僵尸模式（僵尸阵营 · 自动切紫） |
| :---: | :---: |
| ![智能场景 - 已连接](docs/images/smart-online.png) | ![智能场景 - 僵尸阵营暗紫主题](docs/images/smart-zombie.png) |

### 全局快捷键（独立窗口版）

| 按键 | 植物方效果 | 僵尸方效果（我是僵尸） |
| :---: | :--- | :--- |
| `F1` | 开关无限阳光 | 开关无限脑光 |
| `F2` | 开关卡牌无冷却 | 开关卡牌无冷却 |
| `F3` | 开关植物无敌 | 开关僵尸无敌 |
| `F4` | 开关无限火力（6 倍攻速） | 开关僵尸狂暴加速（3 倍速） |
| `F5` | +500 阳光 | +500 脑光 |
| `F6` | 秒杀全屏僵尸 | 清空敌方植物 |

---

## 安装与使用

1. 直接运行 `dist/PVZHE修改器.exe`（桥接模组已内嵌，无需单独放 `.pmod`）。
2. 建议放到游戏目录（与 `PVZHE-0.35.1.exe` 同目录）下，修改器会自动识别；若放在其他位置，首次启动弹窗选择游戏 `.exe` 即可记住。
3. 首次使用点 **「一键安装并启动」**；从旧版升级时，直接打开新版 `.exe`，点击「模组与连接」→ **「安装并启用」**（或直接点启动会自动更新）后重启游戏即可。
4. ⚠️ **切勿在游戏模组管理中同时启用本桌面桥接模组（`pvzhe.trainer.bridge`）与悬浮窗版模组（`pvzhe.trainer.mobile`）**。

---

## 一键编译命令

依赖环境：Windows 10/11、.NET 9/10 Runtime（系统 `dotnet`）、.NET Framework 4.x（系统自带 `csc.exe`）、本地已安装新版游戏目录：

```powershell
.\build.ps1 -GameData "<游戏目录>\data_PlantsVsZombies_windows_x86_64"
```

编译流程与产物：
1. 调用 `compiler/RoslynCompile.dll` 直接引用游戏 `data_PlantsVsZombies_windows_x86_64\*.dll` 编译生成 `bridge/build/Runtime/ModAssembly.dll`。
2. 打包 `bridge/mod.json` + `Runtime/ModAssembly.dll` 为 `dist/pvzhe_trainer_bridge.pmod`。
3. 调用系统 `csc.exe` 将 `gui/*.cs` 与内嵌资源 `pvzhe_trainer_bridge.pmod` 编译为单文件 `dist/PVZHE修改器.exe`。

---

## 开发与快速更新维护手册（重要代码索引）

> 本节专门面向后续版本升级与功能迭代，方便快速定位关键代码，无需通读几千行源码。

### 1. 项目目录结构

```text
pvz-hybrid-modifier/
├── build.ps1                          # 一键编译桥接 DLL、打包 .pmod、编译内嵌版 .exe
├── bridge/                            # 【游戏内运行】.NET 10 桥接模组（注入到游戏进程）
│   ├── mod.json                       # 模组清单（schemaVersion=3, runtimeApiVersion=3, version）
│   ├── TrainerBridge.cs               # 核心修改引擎 + NamedPipe 服务端 + 局内选卡/改血 UI
│   └── build/Runtime/ModAssembly.dll  # 编译生成的模组程序集
├── gui/                               # 【游戏外运行】.NET Framework 4.x WinForms 桌面端
│   ├── Program.cs                     # 单实例互斥锁、Per-Monitor DPI 感知、程序入口
│   ├── MainForm.cs                    # 主窗口布局、7 个功能页、轮询同步、快捷键、双阵营换色
│   ├── BridgeClient.cs                # NamedPipe 客户端（通信协议与 ExpectedBridgeVersion）
│   ├── ModInstaller.cs                # .pmod 释放/SHA256 检测、enabled_mods.json、exe 探测、存档备份
│   ├── Theme.cs                       # 植物/僵尸双主题色板、自绘控件、FocusGameWindow 窗口聚焦
│   ├── TrainerSettings.cs             # 持久化偏好设置（%APPDATA%\PVZHE_Trainer\settings.json）
│   └── TrainerLog.cs                  # 异常日志、JSON 转义、原子文件替换
├── compiler/                          # 独立 Roslyn 编译器（直接以游戏 DLL 为引用，避免版本错配）
│   ├── RoslynCompile.cs / .dll        # 编译脚本源码与预编译工具
└── dist/                              # 最终发布产物
    ├── PVZHE修改器.exe                # 独立可执行文件（已内嵌 .pmod）
    └── pvzhe_trainer_bridge.pmod      # 独立桥接模组包
```

### 2. 重要代码定位速查表

#### A. 游戏内桥接引擎（`bridge/TrainerBridge.cs`）

| 模块 / 功能 | 方法或常量 | 约略行号 | 说明 |
| :--- | :--- | :---: | :--- |
| 桥接版本号与管道名 | `PipeName` / `BridgeVersion` | L19–L20 | 升级版本时需与 `mod.json`、`BridgeClient.cs` 保持一致 |
| 模组入口与 Hook 注册 | `Initialize(XWModRuntimeContext)` | L224 | 注册伤害修改、0 阳光、角色生命周期、进出战斗回调及管道线程 |
| 模组卸载与状态清理 | `Shutdown()` | L313 | 关闭所有开关、恢复修改值、释放 UI 与管道线程 |
| 进出关卡同步 | `OnBattleEntered()` / `OnBattleExited()` | L410 / L437 | 进关重挂加速/改血/五倍种植等状态，出关清理临时缓存 |
| 伤害判定（无敌/一击必杀） | `OnModifyDamage(...)` | L461 | 植物无敌、僵尸无敌、大脑无敌、一击必杀核心逻辑 |
| 自定义倍速 & 无限火力 | `ApplyCustomAccelSpeed` / `ApplyRapidFireToAllPlants` | L565 / L619 | 绑定游戏内置「加速」勾选框；6 倍攻速与原速备份 |
| 小游戏专项修改 | `ApplyVaseXray` / `ApplyConveyorFast` / `ApplySlotFree` / `ApplyFreePlace` / `ApplyGemFree` | L1036–L1326 | 罐子透视、传送带加速、老虎机免费、自由种植、宝石迷阵免费 |
| 智能场景与阵营识别 | `DetectSceneContext(...)` | L1812 | 读取 `TowerDefenseControlNew.process` 与各 `Feature` 生成 `SceneKey` 和 `Traits` |
| 命令总路由 | `ProcessRequestOnMainThread(string)` | L2316 | 处理 `status` / `toggle` / `action` / `set_sun` / `hotkey` / `set_shovel` 等 JSON 指令 |
| 所有开关实现入口 | `ApplyToggle(string key, bool val)` | L2588 | **新增开关时在此加 `case`**，并在 `ResetAll` 列表（L2978）登记 |
| 所有一次性操作入口 | `ExecuteAction(string name, int val)` | L2785 | **新增按钮动作时在此加 `case`**（秒杀、跳波、小游戏操作、解锁等） |
| 商店免费 | `ApplyShopFreeToScene(bool)` | L3313 | 遍历当前 `Shop` 节点临时置 0 价格并记录原价 |
| 局内选卡 & 传送带多选 | 局内选卡逻辑区域 | L3780–L4150 | 唤起原版选卡面板、传送带连选与顶部浮动撤销栏 |
| 点击改血量 & 局内弹窗 | `ShowUnitHpEditorModal` / `SetClickEditHpHook` | L4779 / L5124 | 桌面端游戏内 Godot 改血弹窗与命中检测 |
| 五倍种植 | `SetFiveFoldPlantHook(bool)` | L5610 | 监听 `BattleEventBus.OnPlantManuallyPlanted` 同格复制 4 株 |
| 禅境花园 & 永久存档解锁 | `UnlockAllFeaturesSave` / `UnlockAllLevelsSave` / `UnlockAllPacketsSave` | L6010–L6130 | 通过 `GameSaveManager` 写存档并调用 `Save()` |
| 状态快照序列化 | `BuildStatusJson(string)` | L6139 | **新增开关同步到 GUI 时**，必须在此写入 `"toggles"` JSON |

#### B. 桌面端界面与系统交互（`gui/*.cs`）

| 文件 | 关键方法 / 类 | 约略行号 | 说明 |
| :--- | :--- | :---: | :--- |
| `gui/BridgeClient.cs` | `ExpectedBridgeVersion` | L50 | 桌面端校验游戏内桥接版本的基准值 |
| `gui/BridgeClient.cs` | `SendCommandOnce` / `ParseStatus` | L150 / L200 | 命名管道收发与 `GameStatus` 反序列化 |
| `gui/ModInstaller.cs` | `AppDataRoot` / `InstallAndEnable` | L38 / L138 | 游戏存档/模组目录（`%APPDATA%\Godot\app_userdata\植物大战僵尸杂交版`）及 `.pmod` 覆盖安装 |
| `gui/ModInstaller.cs` | `IsGameRunning` / `DetectGameExe` | L297 / L341 | 识别 `PVZHE-*.exe` / `植物大战僵尸杂交版.exe` / `PlantsVsZombies.exe` 进程与主程序 |
| `gui/ModInstaller.cs` | `CreateSaveBackup` / `RestoreLatestSaveBackup` | L496 / L553 | 过滤缓存目录备份 `Csharp`、`save.res`、`config.res` 并带回滚保护 |
| `gui/Theme.cs` | `Palette` / `FocusGameWindow` | L10 / L151 | 翠绿/暗紫双主题配色、切回游戏窗口进程匹配 |
| `gui/MainForm.cs` | `SyncHotkeys` | L379 | 注册全局快捷键 `F1`–`F6` |
| `gui/MainForm.cs` | `BuildLayout` | L494 | 顶部栏（含 `_lblGameVer` 动态版本号）、侧边导航栏、主内容区 |
| `gui/MainForm.cs` | `BuildPageSmart` / `RefreshSmartPage` | L832 / L897 | 智能场景动态卡片组装规则（根据 `SceneKey`、`Traits`、`IsZombieSide`） |
| `gui/MainForm.cs` | `BuildPageResources` ~ `BuildPageModSetup` | L1376–L2148 | 其余 6 个固定功能页构建入口 |
| `gui/MainForm.cs` | `DoLaunchGame` / `ApplyCampTheme` / `ApplyStatusToUi` | L2344 / L2504 / L2541 | 自动更新模组并启动游戏、阵营换色、轮询刷新 UI 状态 |

### 3. 游戏更新时重点排查清单（高危反射与硬编码节点）

每次《植物大战僵尸杂交版》发布新版本时，除编译报错外，**必须重点检查以下反射成员、节点路径和模组协议版本**：

1. **模组系统协议常量**（位于游戏 `PlantsVsZombies.dll`）：
   - `PVZHE.ModEditor.ModSystem.XWModManifest.CurrentSchemaVersion`（当前 `3` → 对应 `bridge/mod.json` 的 `schemaVersion`）
   - `PVZHE.ModEditor.ModSystem.XWModRuntimeApi.CurrentVersion`（当前 `3` → 对应 `bridge/mod.json` 的 `runtimeApiVersion`）
   - `enabled_mods.json` 的 `schemaVersion`（当前 `2` → 位于 `gui/ModInstaller.cs` 的 `WriteSelection`）
2. **`TrainerBridge.cs` 中的全部非公开反射调用**（编译不会报错，需确认游戏中未改名）：
   - `TowerDefenseBattleFeatureGemMatchConfig._upgradeMap`（私有字段）
   - `TowerDefenseBattleFeatureWarningLine.ClearWarningLines`（私有方法）
   - `TowerDefenseBattleFeatureGemMatch.ExecuteFillHole`、`TryCompleteMatchObjective`（私有方法）
   - `ShovelCommand._UpdateShovelManager`（静态私有方法）
   - `TowerDefenseBattleFeaturePacketBank._signalsConnected`（私有字段）、`_ConnectPacketBankSignals`（私有方法）
   - `TowerDefensePlant.OnBodyHealthRestored`（方法）
   - `ZenGardenScreen.Refresh`、`RefreshTools`（私有方法）
   - `GameSaveManager.FEATURE_INIT_DICT`、`LEVEL_INIT_DICT`、`TOWER_DEFENSE_PACKET_INIT_DICT`（静态字段/属性）
3. **硬编码 Godot 节点与分组名**：
   - 节点路径：`%PacketShow`、`%BackgrounderCheckBox`、`RockButton`、`ViewButton`、`ReSelectButton`、`PacketGroup`、`ShopButton`、`AlmanacButton`
   - 节点组名：`"Sun"`、`"Coin"`
   - 特征名（`ctrl.GetFeature`）：`SeedBank`、`PacketBank`、`Fog`、`ConveyorBelt`、`SlotMachine`、`Map`、`GemMatch`、`RainMode`、`Brain`、`LookStar`、`Hammer`、`Portal`、`WarningLine`、`Sun`、`Mower`、`Wave`、`Glove`、`Shovel`
4. **`.NET 10` 裁剪陷阱**：
   - 游戏发布时开启了 IL Trimming，**务必始终通过 `compiler/RoslynCompile.dll` 直接引用新版游戏目录下的 `data_PlantsVsZombies_windows_x86_64\*.dll` 编译**，不要引用外部完整版 .NET SDK 的引用程序集，避免出现类似 `MemoryStream.GetBuffer()` 这种编译通过但运行闪退的 `MissingMethodException`。

### 4. 快速更新到新游戏版本的标准流程（SOP）

1. **检查新版游戏目录**：确认新版 `.exe` 命名规则（如有新前缀，同步更新 `gui/ModInstaller.cs` 和 `gui/Theme.cs`）、`PlantsVsZombies.runtimeconfig.json`（确认 .NET 版本）、`data_PlantsVsZombies_windows_x86_64\PlantsVsZombies.dll` 中的模组 API 版本与反射成员。
2. **更新版本号**（以下 4 处同步递增）：
   - `bridge/mod.json` → `"version"`
   - `bridge/TrainerBridge.cs` → `BridgeVersion`
   - `gui/BridgeClient.cs` → `ExpectedBridgeVersion`
   - `gui/MainForm.cs` → `_lblGameVer` 默认文本
3. **运行构建脚本**：
   ```powershell
   .\build.ps1 -GameData "<新版游戏目录>\data_PlantsVsZombies_windows_x86_64"
   ```
4. **同步手机/悬浮窗版**：前往 `../pvz-hybrid-modifier-mobile` 执行相同升级与编译，确保双端功能与版本号对齐。

### 5. 如何快速新增一个功能

- **新增一个开关（Toggle）**：
  1. `bridge/TrainerBridge.cs`：加状态字段 → 在 `ApplyToggle`（L2588）加 `case` → 在 `Shutdown` / `ResetAll` 清理 → 在 `BuildStatusJson`（L6139）的 `toggles` 中输出。
  2. `gui/MainForm.cs`：在对应固定页面（`BuildPage*`）用 `AddToggle(...)` 加控件；若需要智能场景推荐，在 `RefreshSmartPage`（L897）用 `AddUniqueToggle(...)` 追加规则。
- **新增一个一次性按钮（Action）**：
  1. `bridge/TrainerBridge.cs`：在 `ExecuteAction`（L2785）加 `case`。
  2. `gui/MainForm.cs`：在对应页面绑定 `BridgeClient.RunAction("你的动作名")`，必要时在 `RefreshSmartPage` 添加智能推荐。

---

> 仅限个人单机娱乐与学习交流使用。动存档前建议顺手点一下「一键备份存档」。
