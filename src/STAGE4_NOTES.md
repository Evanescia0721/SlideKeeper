# SlideKeeper 阶段 4 交付说明 (STAGE4_NOTES)

## 1. 默认课件库路径统一修改（`D:\课件库` → `D:\班级课件库`）

### 1.1 修改文件清单
- `src/SlideKeeper.Core/Models/AppConfig.cs`
  - 新增常量 `public const string DefaultLibraryRoot = @"D:\班级课件库";`，并将 `ApplyDefaults()` 与 `[OnDeserialized]` 中空值回落默认值由历史路径 `D:\课件库` 统一改为 `DefaultLibraryRoot`（`D:\班级课件库`）。`ConfigManager.CreateDefaultAppConfig()` 经 `new AppConfig()` 自动同步为 `D:\班级课件库`。
- `src/SlideKeeper.Agent/TrayApplicationContext.cs`
  - 更新 `DetermineInitialLibraryRoot()`：移除阶段 2 时期的双路径兼容探测（原逻辑在 `D:\课件库\_Config\config.json` 缺失且 `D:\班级课件库\_Config\config.json` 存在时切换），改为直接返回 `AppConfig.DefaultLibraryRoot`（`D:\班级课件库`），仅在注释中保留阶段 1–3 历史默认路径说明。
- `src/SlideKeeper.Viewer/ViewerConfigLoader.cs`
  - 同步更新 `DetermineInitialLibraryRoot()`，直接返回 `AppConfig.DefaultLibraryRoot`（`D:\班级课件库`），与 Agent 保持完全一致，并在注释中标明旧路径仅作历史记录。
- `src/SlideKeeper.Core.Tests/Program.cs`
  - `Test06_BuildDestinationPathAndTruncation` 测试根路径改为 `D:\班级课件库`。
  - `Test08_ConfigRecoveryAndQqDiscovery` 新增默认 `LibraryRoot == D:\班级课件库` 断言、已有 `config.json` 自定义 `LibraryRoot` 优先保留断言，以及损坏恢复回落 `D:\班级课件库` 断言（总用例 `80 → 82`）。
- `src/SlideKeeper.Agent.Tests/Program.cs`
  - `Test01_SerialMoveQueueDeduplicationAndMove` 新增 `ConfigManager.LoadOrCreateDefaults` 首次默认 `LibraryRoot == D:\班级课件库` 断言（总用例 `71 → 72`）。
- `src/SlideKeeper.Viewer.Tests/Program.cs`
  - `Test01_LibraryScanner` 新增 `ViewerConfigLoader.DetermineInitialLibraryRoot() == D:\班级课件库` 断言；`Test05_DecideLaunch` 与 `Test06_ReclassifyPathAndMove` 示例路径由 `D:\课件库` 同步改为 `D:\班级课件库`（总用例 `125 → 126`）。

### 1.2 「config 优先、默认新路径」兼容取舍说明
- 派工单要求不写迁移代码，且在原双路径兼容逻辑与新默认冲突时以「config 优先、默认新路径」为准。
- **处理方式**：
  - 未编写任何旧目录数据或配置文件迁移代码。
  - 废除了 Agent/Viewer 原来针对 `D:\课件库` 与 `D:\班级课件库` 的双路径探测逻辑（否则若机器上残留过历史测试的 `D:\课件库\_Config\config.json`，反而会阻断新默认 `D:\班级课件库` 生效，且代码中会继续保留旧路径字面量）。
  - 保留现有 `TrayApplicationContext.TryInitializeServices()` 与 `ViewerConfigLoader.Load()` 中读取 `config.json` 后的路径优先逻辑：当 `D:\班级课件库\_Config\config.json` 已存在且用户手动改写了其中的 `LibraryRoot` 时，仍以 `config.json` 写入的路径为准；未配置或损坏回落时统一使用新默认 `D:\班级课件库`。
- 全仓库 `src/`（排除 `bin/`、`obj/`）已全局 grep `D:\课件库` 复核，源码中已无将旧路径作为默认值的残留（仅 `TrayApplicationContext.cs`、`ViewerConfigLoader.cs` 注释与历史 `STAGE2_NOTES.md` / `STAGE3_NOTES.md` 提及历史背景）。

---

## 2. 图标集成情况

- **最终包内已包含应用图标**。
- 构建时检测到 `assets/icon/app.ico`（`14,280` 字节，内含 `16x16`、`24x24`、`32x32`、`48x48`、`64x64`、`128x128`、`256x256` 共 7 档 32bpp 图标）已存在。
- 已在 `src/SlideKeeper.Agent/SlideKeeper.Agent.csproj` 与 `src/SlideKeeper.Viewer/SlideKeeper.Viewer.csproj` 中配置条件属性：
  ```xml
  <ApplicationIcon Condition="Exists('..\..\assets\icon\app.ico')">..\..\assets\icon\app.ico</ApplicationIcon>
  ```
- 重新执行 Release 全量编译后校验两个可执行文件：
  - `SlideKeeper.Agent.exe`（`61,440` 字节）：7/7 档图标位图全部嵌入。
  - `SlideKeeper.Viewer.exe`（`25,418,752` 字节）：7/7 档图标位图全部嵌入（同时保留阶段 3 嵌入的三份阿里巴巴普惠体 3.0 TTF 资源）。
- 说明：本次按派工单仅将 `app.ico` 设为两个工程的 `ApplicationIcon`（EXE 文件资源与快捷方式图标生效），未修改阶段 2/3 已冻结的 WinForms 运行时 `NotifyIcon.Icon`（`SystemIcons.Application`）与 `MainForm.Icon` 代码。

---

## 2.1 图标换版补记（2026-11-28 23:33，Muse 自行重编重打包）

- 阶段 4 打包时嵌入的是 v1 图标（用户认为“有点丑”）；之后 AWS Quick（Smart）自由发挥出 v2（深蓝紫底），用户只要求换颜色，改色后为 v3（明亮天蓝渐变 #3D8BFD→#7EC3F7 + 暖橙播放钮），构图与 v2 相同。
- `assets/icon/app.ico` 已替换为 v3（43,114 字节，7 档）；重新 Release 全量编译（0 警告 0 错误），三套测试重跑 Core 82/82、Agent 72/72、Viewer 126/126 全过；两 exe 内 7 个 PNG 图标逐字节与当前 app.ico 一致。
- 重新打包，`release/SlideKeeper-完整安装包.zip` 与 goals 副本 SHA256 一致：`56b3bb156c4bb2dc3fd7ce7de8bdbad8b536efbaaa24b030897e07c5c74d2847`（17,235,810 字节）。version.txt 图标行已注明 v3。

## 3. 绿色发布包文件清单与校验

已组装至 `release/SlideKeeper/`，打包为 `release/SlideKeeper-完整安装包.zip`，并复制至 `../goals/slidekeeper/files/SlideKeeper-完整安装包.zip`。

| 包内相对路径 | 大小 (Bytes) | 说明 |
|---|---:|---|
| `SlideKeeper/安装说明.txt` | 5,745 | UTF-8 BOM + CRLF 纯文本，大白话 7 节完整使用与卸载说明 |
| `SlideKeeper/version.txt` | 494 | UTF-8 BOM + CRLF，含版本号 `1.0`、构建日期 `2026-11-28`、图标状态与三套测试通过数 |
| `SlideKeeper/Agent/SlideKeeper.Agent.exe` | 61,440 | 后台托盘守护进程（Release net48，已嵌入 `app.ico`） |
| `SlideKeeper/Agent/SlideKeeper.Core.dll` | 36,352 | 核心库（Release net48） |
| `SlideKeeper/Agent/SlideKeeper.Agent.exe.config` | 169 | `.NET Framework 4.8` 运行时配置 |
| `SlideKeeper/Agent/install_autostart.bat` | 1,140 | 原样复制 `src/install_autostart.bat`（纯 ASCII + CRLF 未改） |
| `SlideKeeper/Viewer/SlideKeeper.Viewer.exe` | 25,418,752 | 晚修查看器（Release net48，已内嵌普惠体 3.0 三档字重与 `app.ico`） |
| `SlideKeeper/Viewer/SlideKeeper.Core.dll` | 36,352 | 核心库（Release net48） |
| `SlideKeeper/Viewer/SlideKeeper.Viewer.exe.config` | 169 | `.NET Framework 4.8` 运行时配置 |

- **打包产物**：
  - `release/SlideKeeper-完整安装包.zip`：`17,177,917` 字节，SHA256：`c1926a4f63914fcf76ff3bc3a00c0efaa45a0cc8d77307016a4eb35ddeeccff7`（已设置 ZIP UTF-8 文件名标志 `0x800`，避免 Windows 资源管理器解压中文文件名乱码）。
  - `../goals/slidekeeper/files/SlideKeeper-完整安装包.zip`：`17,177,917` 字节，SHA256 与上一致。
- **纯净度核查**：包内不含任何 `.pdb` 调试符号文件、不含测试工程产物、不含散装 `assets/fonts/*.ttf` 原文件。
- **`安装说明.txt` 第 7 条说明**：核查 `src/install_autostart.bat` 实际是在系统「启动」文件夹（`shell:startup`）生成 `SlideKeeper.Agent.lnk` 快捷方式（未创建任务计划程序任务或写入注册表），因此 `安装说明.txt` 卸载步骤如实引导用户通过 `Win + R` → `shell:startup` 删除 `SlideKeeper.Agent` 快捷方式，避免实操找不到任务而误导使用者。

---

## 4. 本机编译与单元测试结果

- **构建命令**：`/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental`
  - 结果：全部 6 个工程编译通过，`0 Warning(s), 0 Error(s)`。
- **单元测试（Linux + Mono `6.8.0.105`）**：
  - `mono src/SlideKeeper.Core.Tests/bin/Release/net48/SlideKeeper.Core.Tests.exe`：`PASS=82, FAIL=0`
  - `mono src/SlideKeeper.Agent.Tests/bin/Release/net48/SlideKeeper.Agent.Tests.exe`：`PASS=72, FAIL=0`
  - `mono src/SlideKeeper.Viewer.Tests/bin/Release/net48/SlideKeeper.Viewer.Tests.exe`：`PASS=126, FAIL=0`
- **重要说明**：本机为 Linux 环境，**未运行** `SlideKeeper.Agent.exe` 与 `SlideKeeper.Viewer.exe` 程序本身（亦未执行 `install_autostart.bat`）；绿色发布包在 Windows 教室机上的解压、自启、图标显示、界面字体与文件收集实机验证需由用户在 Windows 真机完成。
