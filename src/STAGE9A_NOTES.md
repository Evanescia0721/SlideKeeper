# SlideKeeper 阶段 9-A 进度与 `net46` 兼容性卡点报告

## 1. 当前状态结论（已按派工单红线停下）

严格按 `docs/DISPATCH_STAGE9A.md` 第一部分执行全部工程目标框架 `net48 → net46` 降版后，执行 `dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental` 命中 `.NET Framework 4.6` 不兼容的 API 编译错误。

依据派工单兼容性红线：
> 若有任何 API 在 net46 下编译不过，停下，在 NOTES 里写清是哪个 API、哪个文件、报错原文，**不要自行改判为 net462，也不要删功能或改行为绕过**，等主会话裁决。

本次已立即停下：
- **未**将目标框架改判为 `net462` 或 `net47`；
- **未**引入 `System.ValueTuple` 第三方 NuGet 包、**未**改动公开 API 签名、**未**删除或绕过任何功能代码；
- **未**继续修改任何 `.cs` 源码（时间戳保全与时间基准修改、新增测试均暂停待裁决）；
- **未**升版本号、**未**打包。

---

## 2. 已完成的降版配置改动清单

### 2.1 `.csproj` 目标框架降版（`net48` → `net46`）

以 `src/SlideKeeper.sln` 实际工程清单为准，全部 6 个工程已修改 `<TargetFramework>net46</TargetFramework>`（`LangVersion` 保持 `7.3` 不变，`Microsoft.NETFramework.ReferenceAssemblies` 保持 `1.0.3` `PrivateAssets="All"` 不变，已通过 `dotnet restore` 还原 `net46` 参考程序集）：

1. `src/SlideKeeper.Core/SlideKeeper.Core.csproj`
2. `src/SlideKeeper.Core.Tests/SlideKeeper.Core.Tests.csproj`
3. `src/SlideKeeper.Agent/SlideKeeper.Agent.csproj`
4. `src/SlideKeeper.Agent.Tests/SlideKeeper.Agent.Tests.csproj`
5. `src/SlideKeeper.Viewer.Tests/SlideKeeper.Viewer.Tests.csproj`
6. `src/SlideKeeper.App/SlideKeeper.App.csproj`

### 2.2 `App.config` 与 `app.manifest`

已将以下配置文件的 `<supportedRuntime version="v4.0" sku="..." />` 由 `.NETFramework,Version=v4.8` 改为 `.NETFramework,Version=v4.6`：

- `src/SlideKeeper.App/App.config`（派工单指定）
- `src/SlideKeeper.Agent/App.config`（派工单指定）
- `src/SlideKeeper.Viewer/App.config`（同仓对齐）
- `src/SlideKeeper.Core.Tests/App.config`（测试工程对齐）
- `src/SlideKeeper.Agent.Tests/App.config`（测试工程对齐）
- `src/SlideKeeper.Viewer.Tests/App.config`（测试工程对齐）

`src/SlideKeeper.App/app.manifest` 与 `src/SlideKeeper.Viewer/app.manifest` 中的 `PerMonitorV2` 声明均保留未动。

---

## 3. `net46` 编译兼容性卡点详录（共 3 处 `.NET 4.7+` API）

### 3.1 直接编译阻塞（在当前 `src/SlideKeeper.sln` 上直接复现）

执行命令：
```bash
/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental
```

#### 卡点 1：`System.ValueTuple`3` 与 `System.Runtime.CompilerServices.TupleElementNamesAttribute`（`.NET Framework 4.7` 起纳入 BCL）

- **所在文件与位置**：`src/SlideKeeper.Core/ConfigManager.cs` 第 21 行（方法签名 `public static (AppConfig Config, RulesConfig Rules, List<ScheduleSlot> Schedule) LoadOrCreateDefaults(string configDir)`；以及第 25、38、57 行元组字面量返回；全仓共 22 处调用，分布于 `Core.Tests`、`Agent`、`Agent.Tests`、`Viewer`、`Viewer.Tests`）。
- **影响范围**：`SlideKeeper.Core` 编译失败，导致依赖它的其余 5 个工程均无法在 `src/SlideKeeper.sln` 中继续编译。
- **报错原文**：
```text
/home/hatch/workspace/slidekeeper/src/SlideKeeper.Core/ConfigManager.cs(21,23): error CS8137: Cannot define a class or member that utilizes tuples because the compiler required type 'System.Runtime.CompilerServices.TupleElementNamesAttribute' cannot be found. Are you missing a reference? [/home/hatch/workspace/slidekeeper/src/SlideKeeper.Core/SlideKeeper.Core.csproj]
/home/hatch/workspace/slidekeeper/src/SlideKeeper.Core/ConfigManager.cs(21,23): error CS8179: Predefined type 'System.ValueTuple`3' is not defined or imported [/home/hatch/workspace/slidekeeper/src/SlideKeeper.Core/SlideKeeper.Core.csproj]

Build FAILED.

/home/hatch/workspace/slidekeeper/src/SlideKeeper.Core/ConfigManager.cs(21,23): error CS8137: Cannot define a class or member that utilizes tuples because the compiler required type 'System.Runtime.CompilerServices.TupleElementNamesAttribute' cannot be found. Are you missing a reference? [/home/hatch/workspace/slidekeeper/src/SlideKeeper.Core/SlideKeeper.Core.csproj]
/home/hatch/workspace/slidekeeper/src/SlideKeeper.Core/ConfigManager.cs(21,23): error CS8179: Predefined type 'System.ValueTuple`3' is not defined or imported [/home/hatch/workspace/slidekeeper/src/SlideKeeper.Core/SlideKeeper.Core.csproj]
    0 Warning(s)
    2 Error(s)
```

---

### 3.2 下游工程全量排查结果（不修改工作区源码，仅在隔离临时副本中跳过卡点逐层排查）

为避免主会话裁决卡点 1 后才暴露后续工程问题，我们在隔离临时目录副本中依次临时屏蔽上一处卡点并编译全套 `SlideKeeper.sln`（工作区 `src/` 未作任何绕过修改），确认下游还存在 **2 处** `.NET Framework 4.7+` WinForms API 卡点：

#### 卡点 2：`System.Windows.Forms.DpiChangedEventArgs` 与 `Form.OnDpiChanged`（`.NET Framework 4.7` 起新增 WinForms API）

- **所在文件与位置**：`src/SlideKeeper.Viewer/MainForm.cs` 第 220–225 行：
  ```csharp
  protected override void OnDpiChanged(DpiChangedEventArgs e)
  ```
- **影响工程**：`SlideKeeper.App`、`SlideKeeper.Viewer.Tests`（两者均链接编译 `SlideKeeper.Viewer/MainForm.cs`）。
- **报错原文**（隔离临时副本 `scratch/net46check` 编译输出，路径前缀已标注）：
```text
.../SlideKeeper.Viewer/MainForm.cs(220,46): error CS0246: The type or namespace name 'DpiChangedEventArgs' could not be found (are you missing a using directive or an assembly reference?) [.../SlideKeeper.Viewer.Tests/SlideKeeper.Viewer.Tests.csproj]
.../SlideKeeper.Viewer/MainForm.cs(220,46): error CS0246: The type or namespace name 'DpiChangedEventArgs' could not be found (are you missing a using directive or an assembly reference?) [.../SlideKeeper.App/SlideKeeper.App.csproj]
```

#### 卡点 3：`System.Windows.Forms.Control.DeviceDpi`（`.NET Framework 4.7` 起新增 WinForms 属性）

- **所在文件与位置**：`src/SlideKeeper.Viewer/DpiHelper.cs` 第 14、16 行：
  ```csharp
  if (control != null && control.DeviceDpi > 0)
  {
      return Math.Max(1.0f, control.DeviceDpi / 96.0f);
  }
  ```
- **影响工程**：`SlideKeeper.App`、`SlideKeeper.Viewer.Tests`（两者均链接编译 `SlideKeeper.Viewer/DpiHelper.cs`）。
- **报错原文**（隔离临时副本 `scratch/net46check2` 编译输出）：
```text
.../SlideKeeper.Viewer/DpiHelper.cs(14,48): error CS1061: 'Control' does not contain a definition for 'DeviceDpi' and no accessible extension method 'DeviceDpi' accepting a first argument of type 'Control' could be found (are you missing a using directive or an assembly reference?) [.../SlideKeeper.App/SlideKeeper.App.csproj]
.../SlideKeeper.Viewer/DpiHelper.cs(16,51): error CS1061: 'Control' does not contain a definition for 'DeviceDpi' and no accessible extension method 'DeviceDpi' accepting a first argument of type 'Control' could be found (are you missing a using directive or an assembly reference?) [.../SlideKeeper.App/SlideKeeper.App.csproj]
.../SlideKeeper.Viewer/DpiHelper.cs(14,48): error CS1061: 'Control' does not contain a definition for 'DeviceDpi' and no accessible extension method 'DeviceDpi' accepting a first argument of type 'Control' could be found (are you missing a using directive or an assembly reference?) [.../SlideKeeper.Viewer.Tests/SlideKeeper.Viewer.Tests.csproj]
.../SlideKeeper.Viewer/DpiHelper.cs(16,51): error CS1061: 'Control' does not contain a definition for 'DeviceDpi' and no accessible extension method 'DeviceDpi' accepting a first argument of type 'Control' could be found (are you missing a using directive or an assembly reference?) [.../SlideKeeper.Viewer.Tests/SlideKeeper.Viewer.Tests.csproj]
```

### 3.3 全仓其余代码兼容性结论

在隔离临时副本中将上述 3 处临时屏蔽后，全部 6 个工程（`SlideKeeper.Core`、`SlideKeeper.Core.Tests`、`SlideKeeper.Agent`、`SlideKeeper.Agent.Tests`、`SlideKeeper.Viewer.Tests`、`SlideKeeper.App`）在 `net46` 下均以 `0 Warning(s), 0 Error(s)` 编译通过——**全仓再无其他 `net46` API 编译卡点**。

---

## 4. 供主会话裁决的技术选项说明（本单未擅自决策）

上述 3 处均属于 **.NET Framework 4.7** 新引入的类型/成员，不在 `.NET Framework 4.6`（Windows 10 1507 原生自带）及 `.NET Framework 4.6.1`（Windows 10 1511 原生自带）BCL 中：

1. **若必须坚持 `net46`（兼容未装 4.7+ 的 Win10 1507/1511 实机）**，需主会话批准对以下 3 处进行兼容改造（或部分改造）：
   - `ConfigManager.LoadOrCreateDefaults`：改为返回自定义公开类/结构体（如 `ConfigLoadResult` / `LoadedConfiguration`，同步修改全仓 22 处调用），或显式批准引入 `System.ValueTuple` 包（需确认是否豁免「零 NuGet 运行期依赖」红线）。
   - `MainForm.OnDpiChanged`：改用重写 `WndProc(ref Message m)` 拦截 `WM_DPICHANGED (0x02E0)` 并在之后执行 `ApplyTopMetrics()` / `LayoutMainContent()`。
   - `DpiHelper.GetScale(Control)`：改用 `user32.dll!GetDpiForWindow(IntPtr hwnd)`（运行时动态加载或 `DllImport` + `try/catch` 回退，在 Win10 1607+ 生效、1507/1511 自动安全回退至 `Graphics.FromHwnd` / `control.CreateGraphics().DpiX`）。
2. **若目标实机实际已含 `.NET Framework 4.7+`**：需主会话明确是否改目标框架（本单已严守红线，未自行改判）。

---

## 5. 降版前基线验证与时间基准静态预审计记录（未改动 `.cs` 代码）

### 5.1 降版前（`net48` 未改状态）基线实测

- Release 编译：`0 Warning(s), 0 Error(s)`（6 个工程）。
- Mono 单元测试（Linux `Mono 6.8.0.105`）：
  - `SlideKeeper.Core.Tests`：`PASS=229, FAIL=0`
  - `SlideKeeper.Agent.Tests`：`PASS=163, FAIL=0`
  - `SlideKeeper.Viewer.Tests`：`PASS=222, FAIL=0`

### 5.2 第二部分（时间戳保全与时间基准审计）静态预查结果（尚未施工）

因 `net46` 编译卡点按指令停下，**以下两项暂未实施代码修改与测试编写**，待主会话裁决后继续：

1. **时间戳保全待改点**：
   - `src/SlideKeeper.Core/FileSafetyHelper.cs`：`SafeMoveCrossVolume` 复制前读取源 `LastWriteTimeUtc` / `CreationTimeUtc`，`.part` 写完、`Flush(true)`、长度校验、`File.Move(partPath, destPath)` 完成后立即写回，写回失败只记日志不回滚。
   - `src/SlideKeeper.Agent/FileCopyHelper.cs`：`CopyToDestination` 同上。
2. **时间基准静态审计待改点**（全仓检索结果）：
   - `src/SlideKeeper.Core/ClassifierEngine.cs`：`ResolveEffectiveFileTime(DateTime creationTime, DateTime lastWriteTime, DateTime now)` 当前按旧 B3 规则取 `earlier = min(creationTime, lastWriteTime)`，当 `CreationTime < LastWriteTime` 时会以 `CreationTime` 为准，间接影响 `SerialMoveQueue.ProcessItem` 传给 `BuildDestinationPath` 的 `yyyy-MM` 目录与 `MMdd_` 前缀日期；待改为主取 `LastWriteTime`（仅当 `LastWriteTime < 2000-01-01` 时回退有效 `CreationTime` 并钳制 `<= now`）。
   - `src/SlideKeeper.Agent/SerialMoveQueue.cs`（第 416–429 行）：通过 `ClassifierEngine.ResolveEffectiveFileTime(srcInfo.CreationTime, srcInfo.LastWriteTime, now)` 决定归档目录月份与 `MMdd_` 前缀。
   - 已核对无需修改处：`src/SlideKeeper.Viewer/LibraryScanner.cs`（已使用 `info.LastWriteTime`）、`SlideQueryHelper.cs` / `SlideDisplayHelper.cs` / `ReclassifyHelper.cs`（均消费 `LibraryScanner` 产出的 `FileTime`）、`QqFolderWatcher.cs`（补扫筛选已用 `info.LastWriteTime`）、`DesktopSweeper.cs`（延时判定已用 `info.LastWriteTime`）。

---

## 6. 续单施工结果（`net46` 兼容改造 + 时间戳保全与时间基准统一）

### 6.1 目标框架与依赖约束核对

- 全部 6 个工程（`SlideKeeper.Core`、`SlideKeeper.Core.Tests`、`SlideKeeper.Agent`、`SlideKeeper.Agent.Tests`、`SlideKeeper.Viewer.Tests`、`SlideKeeper.App`）保持 `<TargetFramework>net46</TargetFramework>` 与 `<LangVersion>7.3</LangVersion>` 不变，**未**引入任何 NuGet 包（仅保留 `Microsoft.NETFramework.ReferenceAssemblies` 1.0.3 `PrivateAssets="All"`）。
- `AssemblyVersion` / `AssemblyFileVersion`（`1.4.0.0`）及 `app.manifest` 均未升版，未执行打包。

### 6.2 三处 `net46` 卡点实际改造方案

1. **卡点 1：`ConfigManager.LoadOrCreateDefaults` 元组改公开类**
   - 在 `src/SlideKeeper.Core/ConfigManager.cs`（第 17–30、38–75 行）新增公开密封类 `ConfigLoadResult`，包含三个只读属性 `Config`（`AppConfig`）、`Rules`（`RulesConfig`）、`Schedule`（`List<ScheduleSlot>`），并将 `LoadOrCreateDefaults(string configDir)` 返回值由命名值元组改为 `ConfigLoadResult`。
   - 全仓调用点检查：`AgentServiceHost.cs`（第 300 行）、`ViewerConfigLoader.cs`（第 30、46 行）、`Core.Tests/Program.cs`（14 处）、`Agent.Tests/Program.cs`（5 处）、`Viewer.Tests/Program.cs`（1 处）共 23 处调用（其中 22 处读取属性、1 处仅触发初始化）均已改为通过 `ConfigLoadResult` 的只读属性 `.Config` / `.Rules` / `.Schedule` 读取，语义与原实现逐一对应。

2. **卡点 2：`MainForm.OnDpiChanged` 改 `WndProc` 拦截 `WM_DPICHANGED`**
   - 在 `src/SlideKeeper.Viewer/MainForm.cs` 删除 `OnDpiChanged(DpiChangedEventArgs e)` 重写，新增常量 `WmDpiChanged = 0x02E0`（第 21 行）并重写 `WndProc(ref Message m)`（第 223–227 行）：所有消息先放行 `base.WndProc(ref m)`，经 `DispatchDpiChangedMessage(m.Msg, _relayoutOnDpiChanged)` 拦截 `0x02E0` 后执行 `HandleDpiChangedRelayout()`（即原 `ApplyTopMetrics()` 与 `LayoutMainContent()`，重新向 `DpiHelper.GetScale(this)` 查询当前窗口 DPI 并重排顶栏与主内容区）。

3. **卡点 3：`DpiHelper.GetScale(Control)` 改 `GetDpiForWindow` + GDI 回退**
   - 在 `src/SlideKeeper.Viewer/DpiHelper.cs`（第 13–149 行）新增 `[DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);`。
   - 对有效且未释放的控件先沿着控件及其父链查找已创建句柄 `ResolveCreatedHandle(control)`；若存在句柄则先试 `GetDpiForWindow(hwnd)`，当老系统（如 Win10 1507/1511）抛出 `EntryPointNotFoundException` 或非 Windows 环境抛出 `DllNotFoundException` 时缓存不可用标记并回退至 `using (Graphics g = control.CreateGraphics()) { ... g.DpiX / 96.0f }`；若仍不可用或 `control == null`，继续回退 `Graphics.FromHwnd(IntPtr.Zero)`，最终兜底 `1.0f`。
   - `Scale(Control, int)`、`Scale(float, int)` 与 `CreateFont(...)` 重载及签名行为保持不变。

### 6.3 原单第二部分施工：时间戳保全与时间基准统一

1. **跨卷移动与复制路径时间戳保全**
   - 在 `src/SlideKeeper.Core/FileSafetyHelper.cs` 提取公共辅助方法 `PreserveTimestamps(string destPath, DateTime creationTimeUtc, DateTime lastWriteTimeUtc, Action<string> warnLogger = null)`（第 410–438 行）：先写回 `File.SetCreationTimeUtc`，再写回 `File.SetLastWriteTimeUtc`（使 `LastWriteTimeUtc` 不被前者或系统差异覆盖），任一步失败均只记录告警日志而不抛出异常、不回滚已到位文件。
   - `FileSafetyHelper.SafeMoveCrossVolume`（第 187–237 行）：复制前读取 `srcInfo.CreationTimeUtc` 与 `srcInfo.LastWriteTimeUtc`；`.part` 流式写入、`Flush(true)`、长度校验、`File.Move(partPath, destPath)` 完成后立即调用 `PreserveTimestamps`（默认通过 `Trace.TraceWarning` 记录写回失败），随后删除源文件。
   - `FileCopyHelper.CopyToDestination`（`src/SlideKeeper.Agent/FileCopyHelper.cs`，第 30–79 行）：复制前读取源两个 UTC 时间；`File.Move(partPath, destPath)` 完成后调用 `FileSafetyHelper.PreserveTimestamps(..., AgentLog.Warn)` 写回两个时间，写回失败仅记 `AgentLog.Warn` 不回滚。

2. **时间基准审计与统一修改结果**
   - 已改：`src/SlideKeeper.Core/ClassifierEngine.cs` `ResolveEffectiveFileTime(DateTime creationTime, DateTime lastWriteTime, DateTime now)`（第 70–88 行）已由“取较早时间”改为**主取 `lastWriteTime`**；仅当 `lastWriteTime < 2000-01-01` 时回退有效 `creationTime`（两者均无效则返回 `DateTime.MinValue`）；最终结果仍钳制为 `<= now`。
   - 联动路径：`src/SlideKeeper.Agent/SerialMoveQueue.cs`（第 416–429 行）调用 `ClassifierEngine.ResolveEffectiveFileTime(srcInfo.CreationTime, srcInfo.LastWriteTime, now)` 计算 `yyyy-MM` 月目录与 `MMdd_` 文件名前缀。
   - 已核对保持不动：`LibraryScanner.cs`（已取 `info.LastWriteTime`）、`SlideQueryHelper.cs`、`SlideDisplayHelper.cs`、`ReclassifyHelper.cs`、`QqFolderWatcher.cs`（已用 `info.LastWriteTime`）、`DesktopSweeper.cs`（已用 `info.LastWriteTime`）。

### 6.4 新增测试、模拟方式与无法本机实测说明

1. **各测试工程新增用例**
   - `SlideKeeper.Core.Tests`（`Test12_Stage9aNet46AndTimestampPreservation`，+29 断言）：
     - `ConfigLoadResult` 返回类型与三个只读属性反射校验、空配置目录默认值、构造函数引用保持、磁盘保存/重读往返等价；
     - `ResolveEffectiveFileTime` 在 `CreationTime > LastWriteTime`、`CreationTime < LastWriteTime`、`LastWriteTime < 2000-01-01` 回退、双无效与未来时间钳制五种边界；
     - `FileSafetyHelper.SafeMoveCrossVolume` 模拟跨卷时间戳保全，以及 `PreserveTimestamps` 目标缺失时仅写日志不抛异常。
   - `SlideKeeper.Agent.Tests`（`Test10_Stage9aTimestampPreservationAndBaseline`，+15 断言）：
     - `FileCopyHelper.CopyToDestination` 复制后保留源 `LastWriteTimeUtc`（及本地支持时的 `CreationTimeUtc`）；
     - `SerialMoveQueue`（走默认生产 `ExecuteTransfer`）对历史 `LastWriteTime`（2025-10-15 / 2025-08-20）且较新 `CreationTime`（2026-11-29）的文件同时验证 `MoveToLibrary` 与 `CopyToLibrary`，确认按 `LastWriteTime` 归档至 `2025-10\1015_...` 与 `2025-08\0820_...` 且保留原 `LastWriteTimeUtc`。
   - `SlideKeeper.Viewer.Tests`（`Test12_Stage9aDpiWndProcAndFallback`，+16 断言）：
     - 反射确认 `MainForm` 不再声明 `OnDpiChanged` 并已声明 `WndProc(ref Message)`；验证 `MainForm.DispatchDpiChangedMessage` 拦截 `0x02E0` 触发重排且放行非 DPI 消息（如 `WM_PAINT`）；
     - `DpiHelper.GetScaleCore` 注入桩验证 `GetDpiForWindow` 正常缩放、`EntryPointNotFoundException` / `DllNotFoundException` 回退至 `control.CreateGraphics().DpiX / 96`、系统桌面 DC 回退、`< 96 DPI` 钳制与全失败兜底 `1.0f`，以及 `DpiHelper.GetScale(null)` 与 `DpiHelper.Scale(float, int)`。

2. **时间戳测试模拟与环境限制说明**
   - **跨卷模拟方式**：Linux 容器单文件系统无法构造跨盘符路径，沿用测试工程既有做法，在临时目录下建立双子目录（`vol_src` / `vol_dest`）并直接调用 `FileSafetyHelper.SafeMoveCrossVolume` 完整覆盖 `.part` 流式写入、`Flush(true)`、长度校验、`File.Move` 改名、时间戳写回与删源流程；`FileCopyHelper.CopyToDestination` 同理采用 `usb_src` / `lib_copy` 双目录验证。
   - **POSIX `CreationTimeUtc` 行为**：本机 Linux `Mono 6.8.0.105` 文件系统不支持单独写回 `CreationTimeUtc`（测试中 `probe` 检测到 `File.SetCreationTimeUtc` 后读取值未随设定改变，因此仅在支持写回的本地文件系统如 Windows NTFS 下严格校验 `CreationTimeUtc` 一致，本机始终严格校验 `LastWriteTimeUtc` 完全一致）。
   - **无法在无头 Linux Mono 实测的 GUI 部分**：真实 Win32 窗体句柄（`MainForm` 跨屏拖动触发 OS 投递 `WM_DPICHANGED`、Win10 1507/1511 缺失 `user32.dll!GetDpiForWindow` 时触发 `control.CreateGraphics()` 真实 GDI DPI 读取）受限于无 X11/Win32 桌面环境，已在单元测试中覆盖消息拦截分发逻辑与回退状态机，真实老系统实机视觉缩放需上 Windows 验证。

### 6.5 续单终验结果与临时目录清理

- Release 全量编译（`/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental`）：**`0 Warning(s), 0 Error(s)`**（6 个工程全通过）。
- Mono 单元测试（Linux `Mono 6.8.0.105`，`net46` 产物）：
  - `SlideKeeper.Core.Tests`：`PASS=258, FAIL=0`（基线 `229`，增量 `+29`）
  - `SlideKeeper.Agent.Tests`：`PASS=178, FAIL=0`（基线 `163`，增量 `+15`）
  - `SlideKeeper.Viewer.Tests`：`PASS=238, FAIL=0`（基线 `222`，增量 `+16`）
- 临时排查副本清理：已核查整个工作区不存在 `scratch/` 临时副本。
