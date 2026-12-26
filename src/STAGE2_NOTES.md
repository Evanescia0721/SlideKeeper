# SlideKeeper 阶段 2 交付说明 (STAGE2_NOTES)

## 1. 交付文件清单

### 解决方案与安装脚本
- `src/SlideKeeper.sln` — 解决方案已加入 `SlideKeeper.Agent` 与 `SlideKeeper.Agent.Tests`（SDK 风格 `net48` 项目类型 GUID `{9A19103F-16F7-4668-BE54-9A1E7A4F7556}`），`SlideKeeper.Core` 与 `SlideKeeper.Core.Tests` 保持原样未改。
- `src/install_autostart.bat` — 纯 ASCII + CRLF 批处理脚本，幂等调用 PowerShell `WScript.Shell` 在 `shell:startup` 创建/覆盖 `SlideKeeper.Agent.lnk` 快捷方式，完成后输出 `DONE` 并 `pause`。

### 后台守护进程 `SlideKeeper.Agent`
- `src/SlideKeeper.Agent/SlideKeeper.Agent.csproj` — SDK 风格 `WinExe`（`net48` + `LangVersion 7.3` + `Microsoft.NETFramework.ReferenceAssemblies` `PrivateAssets="All"`），仅引用 `SlideKeeper.Core` 与 BCL `System.Windows.Forms` / `System.Drawing`，零第三方包。
- `src/SlideKeeper.Agent/App.config` — `.NET Framework 4.8` 运行时配置。
- `src/SlideKeeper.Agent/Properties/AssemblyInfo.cs` — 程序集元数据与 `[assembly: InternalsVisibleTo("SlideKeeper.Agent.Tests")]`。
- `src/SlideKeeper.Agent/Program.cs` — 入口 `Main`，通过命名互斥量 `Local\SlideKeeper.Agent.SingleInstance` 保证单实例静默退出，挂载 `Application.ThreadException` 与 `AppDomain.CurrentDomain.UnhandledException` 实现全程零弹窗兜底，并以 `TrayApplicationContext` 启动无主窗体消息循环。
- `src/SlideKeeper.Agent/AgentLog.cs` — 静态线程安全日志类（`lock` 保护），写入 `LibraryRoot\_Config\agent.log`，格式 `yyyy-MM-dd HH:mm:ss [INFO|WARN|ERROR] 消息`；Root/盘符不存在或写入失败时静默吞掉绝不回落 C 盘；超过 2MB 时用 64KB 缓冲流式截取后半部分（按换行符/UTF-8 边界对齐）并结合 `FileShare.ReadWrite` 覆盖重写。
- `src/SlideKeeper.Agent/FileFilterHelper.cs` — 跨平台统一过滤辅助（按 `\` 和 `/` 提取文件名、忽略前缀 `IgnorePrefixes`、白名单扩展名 `AllowedExtensions` 及 `MaxFileSizeMB` 校验）。
- `src/SlideKeeper.Agent/FileCopyHelper.cs` — 流式 64KB 缓冲拷贝至 `{destDir}\{dest}.{Guid:N}.part`，调用 `FileStream.Flush(true)` 落盘并校验长度后同卷改名，不删除源文件。
- `src/SlideKeeper.Agent/SerialMoveQueue.cs` — 单例串行搬运队列（`ThreadPriority.BelowNormal`、`IsBackground = true`），支持 `MoveToLibrary` / `CopyToLibrary`、`HashSet` 在队/执行中路径去重、`Paused` 暂停开关；严格按 `WaitStable(2次, 2秒)` → `IsFileLocked` → `ResolveEffectiveFileTime` + `ClassifierEngine.Classify` → `BuildDestinationPath` → `ResolveUniqueDestination` → `SafeMove` / `CopyToDestination` 流程执行。
- `src/SlideKeeper.Agent/QqFolderWatcher.cs` — 消费 `AppConfig.WatchPaths`，将 `"auto"` 经 `QqPathDiscovery.DiscoverQqWatchPaths` 展开为真实存在目录；每个目录建立 `InternalBufferSize = 32768` 的 `FileSystemWatcher`（仅监听 `Created` + `Renamed`），每 5 秒定时器扫描防抖表（改名连环事件重置到期时间）；`Error` 时销毁旧 Watcher 并在 10 秒后重建，同时执行顶层（开启 `IncludeSubdirectories` 时含一级子目录）近 24 小时白名单轻量补扫。
- `src/SlideKeeper.Agent/DesktopSweeper.cs` — 启动 2 分钟后首次执行、之后每 30 分钟巡检 `Desktop` 与 `CommonDesktopDirectory` 顶层文件（不递归）；提供纯函数 `ShouldSweep(lastWrite, now, delayHours, sweepTime)` 判定超时或晚间每日收口条件。
- `src/SlideKeeper.Agent/UsbRecentCapturer.cs` — 维护可移动盘符集合，仅集合非空时启用 `Recent\*.lnk` `Created` 监听，变空即停用；通过 `ShellLinkParser.TryParseTarget` 解析目标路径，仅对命中可移动盘符、白名单扩展名且 `<= 150MB` 的课件入队 `CopyToLibrary`（只拷不删源）。
- `src/SlideKeeper.Agent/DeviceChangeWindow.cs` — `NativeWindow` 隐藏顶层窗体（`Parent = IntPtr.Zero`，无 `WS_VISIBLE`），监听 `WM_DEVICECHANGE (0x0219)` 的 `DBT_DEVICEARRIVAL (0x8000)` / `DBT_DEVICEREMOVECOMPLETE (0x8004)` 广播并回调刷新可移动盘符。
- `src/SlideKeeper.Agent/TrayApplicationContext.cs` — 托盘图标（`SystemIcons.Application`）与四项右键菜单（打开课件库、立即整理桌面、暂停收集/恢复收集、退出）；启动时校验盘符存在性（不存在则 60 秒定时器重试，绝不回落 C 盘），就绪后对 `LibraryRoot` 各学科及月份目录执行 `FileSafetyHelper.CleanupStaleParts` 并启动各监听模块。

### 测试工程 `SlideKeeper.Agent.Tests`
- `src/SlideKeeper.Agent.Tests/SlideKeeper.Agent.Tests.csproj` — SDK 风格 `net48` + `LangVersion 7.3` 控制台测试工程（不引用 WinForms，仅测试可测非 UI 模块）。
- `src/SlideKeeper.Agent.Tests/App.config`、`src/SlideKeeper.Agent.Tests/Properties/AssemblyInfo.cs`
- `src/SlideKeeper.Agent.Tests/TestAssert.cs`、`src/SlideKeeper.Agent.Tests/Program.cs` — 覆盖队列去重（排队期与执行期）、防抖到期与改名重置、轻量补扫、`ShouldSweep` 四组合与边界、2MB 日志流式截断后可写、`CopyToLibrary` 不删源且内容一致、U 盘盘符过滤与停用逻辑。

---

## 2. 关键取舍与实现说明

1. **保持 `SlideKeeper.Core` 零改动**：
   - 阶段 1 已验收通过且派工单要求不改 Core 公开 API；阶段 2 所需的 `.part` 只拷不删逻辑 `FileCopyHelper.CopyToDestination` 独立放在 `SlideKeeper.Agent` 内实现，完全复用 Core 的 `ConfigManager`、`ClassifierEngine`、`FileSafetyHelper`、`ShellLinkParser`、`QqPathDiscovery`。
2. **`LibraryRoot` 默认值衔接 (`D:\课件库` vs `D:\班级课件库`)**：
   - 阶段 1 已定死的 `AppConfig` 默认 `LibraryRoot` 为 `D:\课件库`（`SlideKeeper.Core.Tests` 第 8 组亦明确断言该值）；若 Agent 单方面改用 `D:\班级课件库` 传给 `ConfigManager.LoadOrCreateDefaults`，首次生成的 `config.json` 仍会写出 `D:\课件库`，导致配置文件与课件库分裂成两个目录。
   - 取舍：Agent 启动默认与 `new AppConfig().LibraryRoot`（`D:\课件库`）保持一致；同时若 `D:\课件库\_Config\config.json` 不存在而 `D:\班级课件库\_Config\config.json` 已预先存在，则自动优先加载 `D:\班级课件库`。若用户手动修改 `config.json` 中的 `LibraryRoot`（如改为 `D:\班级课件库`），Agent 会在校验其盘符存在后自动切换过去。
3. **`CopyToLibrary` 遇重复文件与文件锁的处理**：
   - 当 `ResolveUniqueDestination` 返回 `null`（库内已存在同名同大小文件）时，`Move` 任务按规范删除源文件，`Copy` 任务（U 盘模式）**绝不删源文件**，仅记录日志跳过。
   - 若老师从 U 盘直接双击打开 PPT，PowerPoint/WPS 常占用锁使 `IsFileLocked` 为 `true`。为避免单线程队列被长期阻塞且不丢失备份，队列遇到占用先记录并放行后续任务，同时通过 `CopySkippedLocked` 事件通知 `UsbRecentCapturer` 在 U 盘仍在线时每 60 秒非阻塞重试入队（最多 30 次），拔出 U 盘立即取消重试。
4. **`DeviceChangeWindow` 隐藏句柄父窗口选择**：
   - Windows 不会向 `HWND_MESSAGE`（message-only）窗口投递 `WM_DEVICECHANGE` 广播，因此 `DeviceChangeWindow` 使用 `Parent = IntPtr.Zero`、`WS_POPUP`（不含 `WS_VISIBLE`）及 `WS_EX_TOOLWINDOW` 创建 0x0 尺寸顶层隐藏窗口，在 `TrayApplicationContext` 的 UI 消息循环中接收插拔消息。
5. **右键“立即整理桌面”行为**：
   - 定时巡检严格遵守 `ShouldSweep` 的 `DesktopDelayHours` / `DesktopDailySweepTime + 30分钟` 规则；用户手动点击托盘菜单“立即整理桌面”时调用 `DesktopSweeper.SweepNow()` 跳过时间等待直接整理顶层白名单文件，仍保留队列的 `WaitStable` 与 `IsFileLocked` 防误搬正在编辑的课件。
6. **UI 与可测逻辑分离**：
   - `AgentLog`、`FileFilterHelper`、`FileCopyHelper`、`SerialMoveQueue`、`QqFolderWatcher`、`DesktopSweeper`、`UsbRecentCapturer` 均不引用 `System.Windows.Forms` / `System.Drawing`，可直接在无 GUI 的测试工程与 Linux/Mono 环境下构建验证。

---

## 3. 本机编译与测试情况

- 本机环境（Linux + .NET SDK 8.0.428 + Mono）：
  - 执行 `dotnet build src/SlideKeeper.sln -c Release`：4 个工程全部编译通过（`0 Warning(s), 0 Error(s)`），包含 WinForms 引用程序集编译成功。
  - 执行 `mono src/SlideKeeper.Core.Tests/bin/Release/net48/SlideKeeper.Core.Tests.exe`：`PASS=78, FAIL=0`。
  - 执行 `mono src/SlideKeeper.Agent.Tests/bin/Release/net48/SlideKeeper.Agent.Tests.exe`：`PASS=71, FAIL=0`。
- **说明**：受限于 Linux 容器环境，**未运行** `SlideKeeper.Agent.exe` 托盘进程本身；WinForms 托盘图标、菜单交互、`WM_DEVICECHANGE` 真实硬件广播及自启脚本需在 Windows 实机验收。

---

## 4. Windows 实机手测清单

### 4.1 启动、D 盘缺失重试与单实例
1. 无 D 盘（或配置指向不存在盘符）环境启动 `SlideKeeper.Agent.exe`：确认无任何弹窗崩溃、C 盘未产生任何配置文件或日志；挂载盘符后 60 秒内自动创建 `LibraryRoot\_Config\{config.json, rules.json, schedule.csv, agent.log}` 并就绪。
2. 在已有实例运行时双击第二次 `SlideKeeper.Agent.exe`：确认任务栏仅 1 个托盘图标，第二个进程静默退出。
3. 在 `LibraryRoot\数学\2026-11\` 手工放置一个 `test.pptx.0123456789abcdef0123456789abcdef.part`，重启 Agent：确认启动时自动清理且日志有记录。

### 4.2 QQ 收文件搬运
1. 打开桌面端 QQ / QQNT（确保 `Documents\Tencent Files\<QQ号>\FileRecv` 或 `nt_qq\nt_data\File\Recv` 存在）。
2. 向该账号发送 `圆锥曲线专题.pptx` 与 `~$圆锥曲线专题.pptx`：确认约 5 秒防抖 + 2 秒稳定性检测后，`圆锥曲线专题.pptx` 被移入 `LibraryRoot\数学\yyyy-MM\MMdd_圆锥曲线专题.pptx`，源目录文件消失，且 `~$` 临时文件不被搬运。
3. 连续拖入多个文件后观察 `agent.log` 无未处理异常。

### 4.3 桌面延时与手动整理
1. 将测试 `.pptx` 放到桌面，修改其 `LastWriteTime` 为 13 小时前（或在到达 `DesktopDailySweepTime` 后保持 30 分钟以上未改动）：等待巡检周期（首次 2 分钟、之后每 30 分钟）触发自动归档。
2. 新建一个刚保存的 `.pptx` 在桌面并用 PowerPoint 打开占用，右键托盘选择 **立即整理桌面**：确认正在打开的课件被跳过不报错；关闭 PowerPoint 后再次点击 **立即整理桌面**，确认立即完成归档。
3. 右键托盘测试 **暂停收集 / 恢复收集**：暂停期间新增桌面/QQ 课件不搬运，恢复后立即串行处理。

### 4.4 U 盘打开备份（只拷不删源）
1. 尚未插 U 盘时确认日常打开 C/D 盘文件不会触发拷贝。
2. 插入 U 盘，打开 U 盘中一个中文路径课件（如 `E:\高一物理\牛顿定律.pptx`，大小 `<= 150MB`），确保 Windows 生成了 `%AppData%\Microsoft\Windows\Recent\*.lnk`：若打开时处于占用，关闭 PowerPoint 后约 1 分钟内观察 `LibraryRoot\物理\yyyy-MM\` 生成备份副本，且 **U 盘原文件完好保留**。
3. 再次打开同一未改动课件：日志记录同大小去重跳过，不生成 `_2` 副本，U 盘原文件仍保留。
4. 拔出 U 盘后确认 `agent.log` 记录已停用 Recent 监听。

### 4.5 开机自启与内存观察口径
1. 双击 `src/install_autostart.bat`（或部署目录同级执行）：确认输出 `DONE` 后按回车退出，检查 `shell:startup` 下生成 `SlideKeeper.Agent.lnk`；重复双击覆盖无报错。
2. **内存观察方法**：打开 **任务管理器 → 详细信息（Details）**，右键表头 → **选择列** → 勾选 **“工作集（内存）”与“私有工作集（内存）(Private Working Set / Commit Size 区分，Windows 10/11 中文版列名为‘内存(活动私有工作集)’或使用资源监视器/Process Explorer 查看 Private Working Set）**；静置及搬运 100MB 级别课件期间观察 **私有工作集** 应稳定在目标低内存范围内，不随大文件拷贝产生线性飙升。
