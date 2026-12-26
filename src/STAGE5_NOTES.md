# SlideKeeper 阶段 5 交付说明 (STAGE5_NOTES)

## 1. 合并为单程序 (`SlideKeeper.App`)

### 1.1 合并方式与工程结构
- 新建 SDK 风格 `net48` WinForms 工程 `src/SlideKeeper.App/SlideKeeper.App.csproj`（`<LangVersion>7.3</LangVersion>`、`<OutputType>WinExe</OutputType>`、`<AssemblyName>SlideKeeper</AssemblyName>`），纳入 `src/SlideKeeper.sln`（工程 GUID `{4F8D2E1A-9C3B-4A72-B651-8D2E4C9A1F77}`）。
- 通过 **linked `<Compile>`** 方式直接复用 `SlideKeeper.Agent` 与 `SlideKeeper.Viewer` 的全部源码：
  - 纳入 `..\SlideKeeper.Agent\**\*.cs`（排除 `Program.cs`、`TrayApplicationContext.cs`、`Properties\AssemblyInfo.cs` 及 `bin/`/`obj/`）；
  - 纳入 `..\SlideKeeper.Viewer\**\*.cs`（排除 `Program.cs`、`Properties\AssemblyInfo.cs` 及 `bin/`/`obj/`）；
  - 通过 `<ProjectReference>` 引用 `SlideKeeper.Core.csproj`（未复制 Core 逻辑）。
- **既有工程保留情况**：`SlideKeeper.Agent`、`SlideKeeper.Viewer` 以及三套测试工程 `SlideKeeper.Core.Tests`、`SlideKeeper.Agent.Tests`、`SlideKeeper.Viewer.Tests` 均完整保留且正常编译运行；`Agent` 中的后台服务生命周期已抽取至 `src/SlideKeeper.Agent/AgentServiceHost.cs`（不直接依赖 `System.Windows.Forms`，方便单元测试与跨宿主复用），原 `TrayApplicationContext` 改由 `AgentServiceHost` 委托驱动。
- **内嵌资源与清单**：
  - `SlideKeeper.App.csproj` 嵌入全部三份阿里巴巴普惠体 3.0 TTF（沿用 `SlideKeeper.Viewer.Fonts.*` 逻辑名供 `FontManager` 内存加载）；
  - 条件设置 `<ApplicationIcon>` 并内嵌 `assets/icon/app.ico`（逻辑名 `SlideKeeper.App.app.ico`）；
  - 挂载 `src/SlideKeeper.App/app.manifest`（声明 `PerMonitorV2` DPI 感知与 Windows 7–11 兼容，`assemblyIdentity version="1.1.0.0"`）。
- **程序集版本统一升级至 1.1**：`SlideKeeper.Core`、`SlideKeeper.Agent`、`SlideKeeper.Viewer` 与 `SlideKeeper.App` 的 `AssemblyVersion` / `AssemblyFileVersion` 均已更新为 `1.1.0.0`。

### 1.2 单实例、托盘、关窗与启动参数实现
- **统一入口 (`src/SlideKeeper.App/Program.cs` + `StartupOptions.cs`)**：
  - 入口最先调用 `SetProcessDpiAwarenessContext((IntPtr)(-4))`（老系统静默回落），挂载 `Application.ThreadException` 与 `AppDomain.CurrentDomain.UnhandledException` 零弹窗兜底。
  - 使用命名 `Mutex`（`Local\SlideKeeper.App.SingleInstance`）保证全机单实例。第二个进程在非 `--autostart` 模式下通过命名 `EventWaitHandle`（`Local\SlideKeeper.App.ShowWindow`）发送信号唤醒已运行实例显示主窗口，随后自身静默退出。
  - `StartupOptionsParser.Parse(args)` 解析 `--autostart`（大小写不敏感）以及 `--root <path>` / 单目录参数；同步被 `SlideKeeper.Viewer.Tests` 链接测试。
- **合并上下文 (`src/SlideKeeper.App/UnifiedApplicationContext.cs`)**：
  - 普通启动（无参数）：单次初始化 `AgentServiceHost` 后加载 `FontManager` 并显示 `MainForm`（最大化）。
  - `--autostart` 启动：仅初始化 `AgentServiceHost` 与托盘图标，不弹出主窗口，后台收集照常工作（同时延迟到首次打开窗口时才初始化普惠体内存字体，降低白天后台驻留内存）。
  - 后台唤醒监听线程等待 `_showWindowEvent` / `_shutdownEvent`，通过 UI 线程已创建句柄的 `_uiMarshalControl.BeginInvoke` 安全调出或激活主窗口。
- **托盘与窗体图标 (`src/SlideKeeper.App/AppIconHelper.cs`)**：
  - 直接从内嵌资源 `SlideKeeper.App.app.ico` 读取生成托盘 `NotifyIcon.Icon`（按 `SystemInformation.SmallIconSize` 选档）及 `MainForm.Icon`，不再使用 `SystemIcons.Application`（仅在资源异常读取失败时作为兜底）。
  - 托盘右键菜单包含：**打开界面**（加粗默认项）、**打开课件库**、**立即整理桌面**、**暂停收集 / 恢复收集**、**彻底退出**；左键双击托盘图标显示/激活主窗口。
- **关窗进托盘与防重复启动**：
  - `MainForm` 新增 `HideOnUserClose` 与 `ForceClose()`：当 `HideOnUserClose=true` 且 `CloseReason.UserClosing` 时，`OnFormClosing` 取消关闭改为 `Hide()` 隐藏到托盘，Agent 继续运行；再次显示窗口时调用 `RefreshLibraryAndSettings()` 刷新课件列表与自启真实状态，**不重复启动** `AgentServiceHost` 或 Watcher。
  - 仅点击托盘菜单「彻底退出」时才置位退出、关闭销毁 `MainForm`、停止 `AgentServiceHost`（停 Watcher / DesktopSweeper / UsbCapturer / DeviceChangeWindow / SerialMoveQueue）、释放托盘资源并退出进程。外部放映进程与改科弹窗行为沿用既有 Viewer 逻辑不变。

---

## 2. 搜索功能实现

- **过滤纯函数 (`src/SlideKeeper.Viewer/SlideQueryHelper.cs`)**：
  - 保留原有 5 参数 `Filter(items, subject, range, answerOnly, now)` 兼容签名，新增 6 参数重载 `Filter(..., string searchKeyword)` 及 `MatchesSearchKeyword(SlideItem, string)`。
  - 匹配规则：对 `SlideDisplayHelper.FormatDisplayName(item.FileName)`（即界面展示的去日期前缀文件名；若为空则回落原文件名）执行不区分大小写（`StringComparison.OrdinalIgnoreCase`）的子串包含匹配；空白关键字自动视为无搜索过滤。
  - 与现有学科筛选、`TimeRangeFilter` 时间分段及「仅看答案/讲评」开关严格叠加生效。
- **搜索框控件 (`src/SlideKeeper.Viewer/SearchBoxControl.cs` + `MainForm.cs`)**：
  - 沿用阶段 3 明亮主题圆角胶囊风格（白底 `#FFFFFF`、描边 `#D6E6F3` / 聚焦态 `#2F9BE8`、左侧自绘放大镜图标、右侧非空时显示触控清空 `×` 按钮），逻辑高度 `56px`（随文本高度与 DPI 自动撑开）。
  - 内嵌单行 `TextBox`（`BorderStyle.None`、字号 `18pt` 普惠体/回退雅黑，满足 `≥18pt` 下限），通过 `EM_SETCUEBANNER`（`wParam=1`）显示提示文字「搜索课件名」。
  - `TextChanged` 即时过滤列表；清空输入或点击 `×` 恢复原列表并保持其余筛选条件；输入框内及窗体 `KeyPreview` 下按 `Esc` 均可清空搜索并抑制提示音。

---

## 3. 首次运行自动化与「开机自启动」开关

- **Config 模型扩展 (`src/SlideKeeper.Core/Models/AppConfig.cs` & `ConfigManager.cs`)**：
  - 按既有 `DataContract` 模型新增 `[DataMember(Order = 10)] FirstRunCompleted`（默认 `false`）与 `[DataMember(Order = 11)] AutoStartEnabled`（默认 `true`），并在 `[OnDeserializing]` 调用的 `ApplyDefaults()` 中初始化，确保老版本 `config.json` 缺字段时无报错自动回落默认值。
  - 新增 `ConfigManager.SaveAppConfig(configDir, config)`（及 `ViewerConfigLoader.TrySaveConfigIfDirectoryExists`）：沿用 UTF-8 无 BOM、`JsonReaderWriterFactory` 缩进、`.tmp` + `Flush(true)` + 原子替换逻辑；目标盘符不存在时绝不回落 C 盘。
- **手写 COM 快捷方式创建与路径逻辑 (`src/SlideKeeper.Core/ShortcutHelper.cs`)**：
  - 零第三方包，手写 `[ComImport]` `CShellLink` (`00021401-0000-0000-C000-000000000046`)、`IShellLinkW` (`000214F9-0000-0000-C000-000000000046`, Unicode 宽字符支持中文路径) 与 `System.Runtime.InteropServices.ComTypes.IPersistFile`，使用完毕 `FinalReleaseComObject` 释放。
  - 纯逻辑与 COM 写入解耦：`BuildDesktopShortcutPath`、`BuildStartupShortcutPath`、`BuildShortcutSpec`（兼容在 Linux Mono 下测试 Windows 盘符路径不误拼当前目录）、`IsAutoStartShortcutPresent`、`TrySetAutoStart` 与 `RunFirstRunAutomationIfNeeded` 均支持目录与写入器替身注入测试。
- **首次运行自动化 (`UnifiedApplicationContext.OnAgentServicesInitialized`)**：
  - 当 `AgentServiceHost` 就绪加载 `config.json` 且 `FirstRunCompleted == false` 时，静默执行一次：
    1. 在桌面生成 `SlideKeeper.lnk`（目标当前 exe 全路径，无参数，图标为 exe 自身索引 0）；
    2. 当 `AutoStartEnabled == true`（默认）时，在 `Environment.SpecialFolder.Startup` 生成 `SlideKeeper.lnk`（目标当前 exe 全路径，参数 `--autostart`，图标为 exe 自身索引 0）；
    3. 全程不弹窗、失败仅写 `AgentLog.Warn`，随后将 `FirstRunCompleted = true` 写入 `config.json` 确保仅执行一次。
- **界面自启开关 (`MainForm.cs`)**：
  - 搜索行右侧放置「开机自启动」胶囊开关按钮（`CapsuleButton`，`IsPill=true`、`ShowCheckmarkWhenSelected=true`、`MinHeightLogical=56`、`20pt Bold`，完全沿用「仅看答案/讲评」开关样式与字号）。
  - 打开界面与从托盘重新显示时通过 `ShortcutHelper.IsCurrentAutoStartShortcutPresent()` 读取系统启动文件夹内 `SlideKeeper.lnk` 是否真实存在以同步开关状态；点击开启即创建快捷方式，关闭即删除，同步保存 `AutoStartEnabled` 至已有 `_Config\config.json`；操作失败仅以顶部横幅提示一次简短错误。

---

## 4. 打包产物清单 (v1.1)

已清理旧版 `Agent/`、`Viewer/` 子目录及 `install_autostart.bat`，按单程序三件结构重新组装至 `release/SlideKeeper/`，打包为 `release/SlideKeeper-完整安装包.zip`（ZIP 中文文件名启用 UTF-8 标志 `0x800`），并覆盖复制到 `~/workspace/goals/slidekeeper/files/SlideKeeper-完整安装包.zip`。

| 包内相对路径 | 大小 (Bytes) | 说明 |
|---|---:|---|
| `SlideKeeper/SlideKeeper.exe` | 25,540,608 | 合并单程序（Release net48，程序集版本 `1.1.0.0`，已内嵌普惠体 3.0 三档 TTF 与 7 档 `app.ico` v3） |
| `SlideKeeper/SlideKeeper.Core.dll` | 45,056 | 核心库（Release net48，程序集版本 `1.1.0.0`） |
| `SlideKeeper/SlideKeeper.exe.config` | 169 | `.NET Framework 4.8` 运行时配置 |
| `SlideKeeper/安装说明.txt` | 6,340 | UTF-8 BOM + CRLF，按单程序重写的 7 节大白话安装/使用/卸载说明 |
| `SlideKeeper/version.txt` | 668 | UTF-8 BOM + CRLF，含版本号 `1.1`、构建日期 `2026-11-29`、默认路径、图标说明与三套测试通过数 |

- **纯净度核查**：包内无 `.pdb` 文件、无测试工程产物、无散装字体 `.ttf`、无 `install_autostart.bat`。
- **压缩包校验**：
  - `release/SlideKeeper-完整安装包.zip`：`17,220,621` 字节，SHA256：`06920f1f11a9362ee3f60ac591f7ee434273475eb98db192ce44813850486812`
  - `../goals/slidekeeper/files/SlideKeeper-完整安装包.zip`：`17,220,621` 字节，SHA256 与上一致。

---

## 5. 本机编译与单元测试结果

- **构建命令**：`/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental`
  - 结果：全部 7 个工程（含新增 `SlideKeeper.App`）编译通过，**`0 Warning(s), 0 Error(s)`**。
- **单元测试（Linux + Mono `6.8.0.105`）**：
  - `mono src/SlideKeeper.Core.Tests/bin/Release/net48/SlideKeeper.Core.Tests.exe`：**`PASS=121, FAIL=0`**（基线 `82`，新增第 9 组 `39` 项：新 config 字段默认值与老配置回落、`SaveAppConfig` 原子写入与无 BOM/缩进校验、快捷方式路径/目标/参数拼装、临时目录替身下自启存在性/创建/删除/异常兜底及首次运行仅执行一次验证）。
  - `mono src/SlideKeeper.Agent.Tests/bin/Release/net48/SlideKeeper.Agent.Tests.exe`：**`PASS=81, FAIL=0`**（基线 `72`，新增第 7 组 `9` 项：`AgentServiceHost` 默认/覆盖路径判定、单次初始化幂等性、就绪回调、暂停开关及盘符缺失安全空转）。
  - `mono src/SlideKeeper.Viewer.Tests/bin/Release/net48/SlideKeeper.Viewer.Tests.exe`：**`PASS=156, FAIL=0`**（基线 `126`，新增第 9–10 组 `30` 项：搜索过滤含中文显示名匹配/大小写不敏感/去前缀边界/多条件叠加/清空恢复、`StartupOptionsParser` 对 `--autostart` 与 `--root` 判定、快捷方式目标/参数/路径拼装及临时目录自启存在性验证）。
- **测试迁移说明**：既有 Core 82、Agent 72、Viewer 126 测试项全部原位保留并继续通过，无删减或放宽断言。

---

## 6. 环境限制声明与 Windows 真机待验清单

- **本机环境声明**：本机为 Linux 环境，**未运行** `SlideKeeper.exe` Windows GUI 程序（COM `IShellLinkW` 实际写入 `.lnk`、`NotifyIcon` 托盘图标、`MainForm` 图标/高 DPI 缩放、文字水印、热键及实际单实例唤醒均未在 Linux 实机运行）；上述实机行为需由用户在 Windows 教室电脑/大屏一体机上完成最终验收。
- **建议 Windows 真机验收项**：
  1. 将发布包解压到 `D:\SlideKeeper\` 首次双击 `SlideKeeper.exe`：确认无弹窗静默在桌面和 `shell:startup` 生成 `SlideKeeper.lnk`（后者带 `--autostart` 且图标为蓝底橙钮 v3 图标），主界面正常显示且右上角搜索行「开机自启动」开关呈开启状态。
  2. 再次双击桌面 `SlideKeeper` 图标：确认不产生第二个进程，而是激活已有窗口到前台。
  3. 点击主窗口右上角 `X`：确认窗口隐藏进右下角系统托盘且任务管理器中后台服务继续收集课件；双击托盘图标或右键「打开界面」可重新唤醒主界面；点击「彻底退出」后进程完全结束。
  4. 搜索框输入关键字（如英文大小写、中文部分名）测试即时过滤、与学科/时间/「仅看答案/讲评」叠加、按 `Esc` 或点 `×` 清空恢复。
  5. 切换「开机自启动」开关并对照 `shell:startup` 确认 `.lnk` 实时创建与删除；通过重启或命令行 `SlideKeeper.exe --autostart` 验证自启仅进托盘不弹窗。
