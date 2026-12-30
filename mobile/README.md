# 植物大战僵尸杂交版 0.35.1 修改器（游戏内置悬浮窗版 · 手机/电脑通用 · v1.8.1-mobile）

基于 `pvz-hybrid-modifier` v1.8.1 打造的**纯 `.pmod` 单文件游戏内置悬浮窗版本**，适配《植物大战僵尸杂交版》重制版 **0.35.1（Godot 4.8 / .NET 10 C# 版）**：**手机（Android）和电脑（Windows）都能直接导入使用**。通过 Godot 原生 `CanvasLayer` 在游戏画面内渲染可拖动「改」悬浮球与 5 标签面板，无需外部程序、无需 Root、无需系统悬浮窗权限。

---

## 更新日志（v1.8.1-mobile · 适配游戏 0.35.1）

- **全面兼容 0.35.1（Godot 4.8 / .NET 10.0.11 裁剪环境）**：基于 0.35.1 最新 `PlantsVsZombies.dll` 与裁剪程序集重新编译跨平台 `ModAssembly.dll`，逐项验证所有直接调用与非公开反射目标（0 缺失类型、0 缺失成员）。
- **保持 Android / Windows 跨平台安全隔离**：所有 Win32 P/Invoke 仅在 `OperatingSystem.IsWindows()` 分支执行，Android 端完全跳过管道服务并正常运行内置 Godot 悬浮窗。
- **模组版本号升级至 `1.8.1-mobile`**（`BridgeVersion = "1.8.1"`），同步更新 `dist/` 下的全部打包产物。

---

## 核心特性

- **展开自动静默冻结游戏时间**：点击「改」悬浮球展开面板时自动冻结战斗时间（不触发原版暂停弹窗），收起面板或卸载时自动恢复，且不干扰手动开启的原版暂停界面。
- **全功能对齐电脑版 v1.8.1**：
  - **智能场景（自动识别组件 + 植物/僵尸双主题换色）**：自动区分主菜单、图鉴、商店、禅境花园、选关、编辑器、沙盒、开局选卡与战斗中的植物/僵尸阵营（兼容官方关、DIY 关与 Mod 关）。
  - **资源卡牌**：阳光/脑光、金币、钻石自定义数值输入与快捷修改；无限阳光/金币、卡牌无冷却、五倍种植、自由种植、扩展 14 卡槽、局内唤起内置选卡（传送带支持连选/重复多选与顶部浮动撤销栏）、弹窗直选特效铲子。
  - **战斗辅助**：植物/僵尸/大脑无敌、一击必杀、无限火力、僵尸狂暴加速、全场定身、点击改血量（单个 / 当局同类型 / 永久同类型）、僵尸肢解特效、集体魅惑、清空护甲、植物满血、清障碍、恢复/移除小推车、一键过关。
  - **波次倍速**：1.0x–8.0x 内置加速滑块与预设档位（自动记住偏好）、精准跳波、无尽/生存跳轮、暂停波次、禁刷僵尸及迷雾/罐子/传送带/卡牌雨/观星/警戒线/传送门/宝石迷阵/老虎机全套小游戏辅助。
  - **花园与存档**：禅境花园消耗品全 999、解锁全升级与蜗牛、全植物成熟收币、自定义智慧树高度；支持**存档一键备份与回滚恢复**，永久写存档操作均带二次确认防误触。
- **全分辨率自适应与触控防误触**：面板与弹窗自动适配手机/PC 屏幕并限制在可视区，列表支持 `ScrollDeadzone` 与滑动结束防误触保护。

---

## 安装与使用（手机 / 电脑通用）

1. 获取 `dist/pvzhe_trainer_mobile.pmod`（手机端传到手机，电脑端直接保存在本地）。
2. 打开《植物大战僵尸杂交版》重制版 **0.35.1** → 进入 **「模组管理」** → **导入** 该 `.pmod` 并勾选 **启用** → **彻底重启游戏**。
3. 进游戏后屏幕右上角会出现可拖动的 **「改」** 悬浮球：轻点展开面板（自动冻结游戏），点击面板外阴影区域或右上角 `✕` 收起并恢复运行。
4. ⚠️ 请与电脑独立窗口版二选一使用，**切勿在模组管理中同时启用两个修改器模组**（`pvzhe.trainer.mobile` 与 `pvzhe.trainer.bridge`）。

---

## 一键编译命令

依赖环境：.NET 9/10 Runtime（系统 `dotnet`），以及游戏 DLL 目录（Android 解压出的 `arm64` DLL 目录或 PC 版 `data_PlantsVsZombies_windows_x86_64` 均可）：

```powershell
.\build.ps1 -GameData "<游戏目录>\data_PlantsVsZombies_windows_x86_64"
```

编译产物输出至 `dist/pvzhe_trainer_mobile.pmod`。若 `dist/` 下保留了中文别名分发包（如 `同时兼容手机电脑，悬浮窗版.pmod`），编译后记得一并覆盖同步。

---

## 开发与快速更新维护手册（重要代码索引）

> 本节专门面向后续版本升级与功能迭代，方便快速定位关键代码与排查 Android/PC 跨平台问题。

### 1. 项目目录结构

```text
pvz-hybrid-modifier-mobile/
├── build.ps1                          # 一键编译跨平台 ModAssembly.dll 并打包 .pmod
├── bridge/
│   ├── mod.json                       # 模组清单（id=pvzhe.trainer.mobile, schemaVersion=3, runtimeApiVersion=3）
│   ├── TrainerBridge.cs               # 核心修改引擎（partial class，Win32 管道已按平台隔离）
│   ├── MobileOverlay.cs               # 游戏内 Godot 4 触控悬浮球、5 标签面板、内嵌弹窗、静默冻结、存档备份
│   └── build/Runtime/ModAssembly.dll  # 编译生成的跨平台模组程序集
├── compiler/
│   ├── RoslynCompile.cs / .dll        # 独立 Roslyn 编译器（直接以游戏 DLL 为元数据引用）
└── dist/
    └── pvzhe_trainer_mobile.pmod      # 最终单文件发布包（手机 Android & 电脑 Windows 通用）
```

> **架构提示**：本项目把 `TrainerBridgeEntry` 拆成两个 `partial class` 文件——`TrainerBridge.cs` 负责所有游戏修改逻辑（与电脑版高度同源），`MobileOverlay.cs` 负责游戏内 UI 渲染与交互；因此同步电脑版新功能时，通常只需将修改逻辑合并进 `TrainerBridge.cs`，再在 `MobileOverlay.cs` 补上对应按钮/开关即可。

### 2. 重要代码定位速查表

#### A. 核心修改引擎（`bridge/TrainerBridge.cs`）

| 模块 / 功能 | 方法或常量 | 约略行号 | 说明 |
| :--- | :--- | :---: | :--- |
| 版本号与类声明 | `partial class TrainerBridgeEntry` / `BridgeVersion` | L17–L20 | 升级时与 `mod.json` 保持同步 |
| 模组入口与跨平台初始化 | `Initialize(XWModRuntimeContext)` | L205 | 注册全部 Hook；仅 `OperatingSystem.IsWindows()` 启管道；延迟调用 `InitMobileOverlay()` |
| 模组卸载清理 | `Shutdown()` | L309 | 恢复所有修改与时间冻结、卸载悬浮窗 UI |
| 进出战斗同步 | `OnBattleEntered()` | L409 | 进关重挂倍速、改血、五倍种植等运行态 |
| 伤害修改（无敌/秒杀） | `OnModifyDamage(...)` | L466 | 植物/僵尸/大脑无敌、一击必杀 |
| 智能场景与阵营识别 | `DetectSceneContext(...)` | L1817 | 读取当前场景、`process` 类型与场上 `Feature`，供悬浮窗「智能场景」页动态渲染 |
| 命令分发入口 | `ProcessRequestOnMainThread(string)` | L2321 | `MobileOverlay` 也是通过此统一入口调用开关/操作并拿回状态 JSON |
| 开关总路由 | `ApplyToggle(string key, bool val)` | L2593 | **新增开关时在此加 `case`**，并在 `ResetAll` 列表中登记 |
| 一次性操作总路由 | `ExecuteAction(string name, int val)` | L2790 | **新增按钮动作时在此加 `case`** |
| 点击改血量 Hook | `SetClickEditHpHook(bool)` | L4506 | 监听点击/触摸场上单位并调用 `MobileOverlay.cs` 中的改血弹窗 |
| 五倍种植 Hook | `SetFiveFoldPlantHook(bool)` | L4998 | 监听手动种植事件同格补种 4 株 |
| 永久存档解锁 | `UnlockAllFeaturesSave` 等 | L5398 | 通过 `GameSaveManager` 写全局特性/关卡/卡牌解锁 |
| 轻量轮询维护 & 状态快照 | `MaintainActiveCheatsLightweight` / `BuildStatusJson` | L5561 / L5581 | 定时维护生效中作弊项，**新增开关必须写入 `BuildStatusJson` 的 `toggles`** |

#### B. 游戏内触控悬浮窗 UI（`bridge/MobileOverlay.cs`）

| 模块 / 功能 | 方法 | 约略行号 | 说明 |
| :--- | :--- | :---: | :--- |
| 本地备份目录与初始化 | `MobileBackupDir` / `InitMobileOverlay()` | L123 / L125 | 在 `OS.GetUserDataDir()/TrainerSaveBackups` 存备份；创建 `CanvasLayer` 与定时刷新 |
| 静默冻结游戏时间 | `ApplyOverlayFreeze()` | L197 | 展开面板或改血弹窗时静默暂停游戏（不弹原版暂停菜单），关闭自动恢复 |
| 偏好持久化 | `LoadMobilePreferences` / `SaveMobilePreferences` | L230 / L249 | 记住用户自定义加速倍率等偏好 |
| 悬浮球与面板树构建 | `BuildOverlayTree(SceneTree)` | L262 | 悬浮球「改」、拖动/防误触、标题栏、状态条、5 标签页框架 |
| 状态刷新与主题切换 | `RefreshOverlayState` / `ApplyOverlayTheme` | L849 / L996 | 解析快照 JSON，根据 `IsZombieCamp` 自动切换翠绿/暗紫配色 |
| 5 个标签页内容构建 | `RebuildTabContent` | L1048 | 分发构建 5 个页面：智能场景 / 资源卡牌 / 战斗辅助 / 波次倍速 / 花园与存档 |
| ① 智能场景页 | `BuildSmartSceneTab()` | L1081 | 按场景与场上组件动态推荐开关与操作 |
| ② 资源卡牌页 | `BuildResourcesTab()` | L1293 | 阳光/脑光、金币、钻石输入与快捷修改、换卡、铲子 |
| ③ 战斗辅助页 | `BuildCombatTab()` | L1419 | 无敌、秒杀、无限火力、定身、改血、五倍种植等 |
| ④ 波次倍速页 | `BuildWaveSpeedTab()` | L1450 | 加速滑块/预设档位、跳波/跳轮、全套小游戏专项开关 |
| ⑤ 花园与存档页 | `BuildGardenUnlockTab()` | L1602 | 禅境花园、商店、永久解锁（带二次确认）、存档备份与还原 |
| 局内改血量弹窗 | `ShowUnitHpEditorModal(...)` | L2055 | 单个 / 当局同类型 / 永久同类型血量修改弹窗 |
| 传送带选卡顶部撤销栏 | `ShowConveyorPickerBarUI(bool)` | L2361 | 传送带换卡时的悬浮已选队列提示、撤销与清空按钮 |
| 铲子选择与二次确认弹窗 | `ShowShovelPickerModal` / `ShowConfirmModal` | L2469 / L2435 | 触控友好的内嵌模态弹窗 |
| 移动端/跨平台存档备份还原 | `RunBackupSave` / `ExecuteRestoreSaveBackup` | L2662 / L2747 | 基于 `OS.GetUserDataDir()` 备份/回滚 `Csharp`、`save.res`、`config.res` |

### 3. 跨平台与新版本适配注意事项

1. **Android 端绝对禁忌**：
   - 不可在非 Windows 分支调用任何 `kernel32.dll` / `user32.dll` P/Invoke，必须包裹在 `if (OperatingSystem.IsWindows())` 中。
   - 不可硬编码 `%APPDATA%` 路径，文件读写必须使用 `OS.GetUserDataDir()`。
   - 避免使用在 `.NET 10` 裁剪中被移除的 BCL API（例如 `MemoryStream.GetBuffer()`），始终使用 `compiler/RoslynCompile.dll` 直接引用新版游戏的裁剪后 DLL 编译。
2. **游戏更新高危检查点（模组协议 + 13 个非公开反射目标）**：
   - 确认 `PlantsVsZombies.dll` 中 `XWModManifest.CurrentSchemaVersion == 3`、`XWModRuntimeApi.CurrentVersion == 3`（与 `bridge/mod.json` 匹配）。
   - 核对以下反射成员是否改名：`TowerDefenseBattleFeatureGemMatchConfig._upgradeMap`、`TowerDefenseBattleFeatureWarningLine.ClearWarningLines`、`TowerDefenseBattleFeatureGemMatch.ExecuteFillHole` / `TryCompleteMatchObjective`、`ShovelCommand._UpdateShovelManager`、`TowerDefenseBattleFeaturePacketBank._signalsConnected` / `_ConnectPacketBankSignals`、`TowerDefensePlant.OnBodyHealthRestored`、`ZenGardenScreen.Refresh` / `RefreshTools`、`GameSaveManager.FEATURE_INIT_DICT` / `LEVEL_INIT_DICT` / `TOWER_DEFENSE_PACKET_INIT_DICT`。
   - 核对硬编码节点路径：`%PacketShow`、`%BackgrounderCheckBox`、`RockButton`、`ViewButton`、`ReSelectButton`、`PacketGroup`、`ShopButton`、`AlmanacButton`。
3. **与电脑版的差异对照**：
   - 电脑版 `TrainerBridge.cs` 自带一份给桌面模式用的局内弹窗 UI（`ShowUnitHpEditorModal`、`ShowConveyorPickerBarUI`、`ShowDesktopToast`）；本项目的同名 UI 方法放在 `MobileOverlay.cs` 中，由 `partial class` 直接对接，合代码时注意不要把电脑版的桌面弹窗重复拷入本项目的 `TrainerBridge.cs`。

### 4. 快速更新到新游戏版本的标准流程（SOP）

1. **同步更新核心逻辑**：如新版游戏有新机制/API 变动，先核对反射目标和 API 签名，再同步更新 `bridge/TrainerBridge.cs` 与 `bridge/MobileOverlay.cs`。
2. **更新版本号**（2 处同步递增）：
   - `bridge/mod.json` → `"version"`（如 `"1.8.1-mobile"`）
   - `bridge/TrainerBridge.cs` → `BridgeVersion`（如 `"1.8.1"`）
3. **执行一键编译**：
   ```powershell
   .\build.ps1 -GameData "<新版游戏目录>\data_PlantsVsZombies_windows_x86_64"
   ```
4. **同步分发包**：如 `dist/` 存在用于分享的中文重命名副本，将新生成的 `dist/pvzhe_trainer_mobile.pmod` 同步覆盖过去，确保无残留旧包。

### 5. 如何快速新增一个功能

- **新增开关（Toggle）**：
  1. `bridge/TrainerBridge.cs`：加状态字段 → `ApplyToggle`（L2593）加 `case` → `Shutdown`/`ResetAll` 复位 → `BuildStatusJson`（L5581）输出到 `toggles`。
  2. `bridge/MobileOverlay.cs`：在对应标签页（`BuildResourcesTab` / `BuildCombatTab` / `BuildWaveSpeedTab` / `BuildGardenUnlockTab`）用 `AddToggleButton(...)` 添加按钮；如属场景相关，在 `BuildSmartSceneTab`（L1081）同步加入推荐。
- **新增操作（Action）**：
  1. `bridge/TrainerBridge.cs`：在 `ExecuteAction`（L2790）加 `case`。
  2. `bridge/MobileOverlay.cs`：在对应标签页用 `AddActionButton(...)` 添加按钮（涉及永久修改存档的请包裹 `ConfirmPermanentAction(...)` 二次确认）。
