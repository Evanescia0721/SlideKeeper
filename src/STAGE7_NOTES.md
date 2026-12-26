# SlideKeeper 阶段 7 交付说明 (STAGE7_NOTES)

## 1. 实现方式概述

针对阶段 6 结束后遗漏的下载目录、文档子目录（微信 `Documents\WeChat Files` / `Documents\xwechat_files` 等）及桌面子文件夹场景，在 `SlideKeeper.Agent` 新增 `UserFolderSweeper`（`src/SlideKeeper.Agent/UserFolderSweeper.cs`，并随 `SlideKeeper.App` linked compile 自动编入单程序 `SlideKeeper.exe`），在严格遵循既有红线（C# 7.3、`net48`、无 `SearchOption.AllDirectories`、过滤规则复用 `FileFilterHelper` + `AppConfig.IgnorePrefixes`、串行搬运复用 `SerialMoveQueue`、零弹窗）的前提下完成桌面/下载/文档递归补扫与 v1.3 打包。

### 主要代码改动文件
- `src/SlideKeeper.Agent/UserFolderSweeper.cs`（新增）：实现根目录解析 Helper、手写 BFS 队列迭代递归、深度/属性/路径排除/单次条目与入队上限边界、`BelowNormal` 后台线程调度、防重入锁及单行汇总日志。
- `src/SlideKeeper.Agent/AgentServiceHost.cs`：新增 `SweepUserFoldersNow()`；服务初始化成功末尾异步调用一次 `SweepUserFoldersNow()`（不阻塞托盘/窗口启动）；`CleanupPartialStartup()`/`Stop()` 时安全释放 `_userFolderSweeper`。
- `src/SlideKeeper.App/UnifiedApplicationContext.cs`：托盘右键「立即整理桌面」、从托盘/单实例唤醒显示或刷新主界面（`ShowMainWindow(true)`）及主窗体 `F5` 刷新回调均同步触发 `_agentHost.SweepUserFoldersNow()`。
- `src/SlideKeeper.Agent/TrayApplicationContext.cs`：独立 Agent 托盘「立即整理桌面」同步调用 `_serviceHost.SweepUserFoldersNow()`。
- `src/SlideKeeper.Viewer/MainForm.cs`：新增可选回调属性 `RefreshRequested`，按 `F5` 刷新课件库时触发（独立运行 `SlideKeeper.Viewer.exe` 时为 `null`，不引入 Agent 依赖）。
- `src/SlideKeeper.Agent.Tests/Program.cs`：扩展 `Test07_AgentServiceHostBehavior`（隔离用户目录并验证启动异步补扫、手动刷新触发与未就绪保护），新增 `Test08_UserFolderSweeperBoundariesAndTriggers`（65 项新增断言中的主体部分，含端到端 `SerialMoveQueue` 移动验证）。
- 版本元数据（统一升级为 `1.3.0.0` / `1.3`）：`SlideKeeper.Core/Properties/AssemblyInfo.cs`、`SlideKeeper.Agent/Properties/AssemblyInfo.cs`、`SlideKeeper.Viewer/Properties/AssemblyInfo.cs`、`SlideKeeper.App/Properties/AssemblyInfo.cs`、`SlideKeeper.App/app.manifest`、`SlideKeeper.Viewer/app.manifest`、`release/SlideKeeper/version.txt`、`release/SlideKeeper/安装说明.txt`。

---

## 2. 边界落实逐条对照

| 派工单边界要求 | 工程落地方案（精确代码对应） |
|---|---|
| **扫描根目录与可测解析 Helper** | `UserFolderSweeper.ResolveScanRoots` + `BuildDownloadsPath` 解析 4 个根：<br>- 桌面：`SpecialFolder.Desktop` + `SpecialFolder.CommonDesktopDirectory`<br>- 下载：`SpecialFolder.UserProfile` 拼接 `Downloads`<br>- 文档：`SpecialFolder.MyDocuments`<br>每个 `SpecialFolder` 独立 `try/catch`，解析异常、空路径、不存在目录与重复路径均跳过。 |
| **最大深度 6 层** | `MaxDepth = 6`：根目录为深度 `0`，进入子目录递增至 `depth = 6`（可完整覆盖 `Documents\WeChat Files\<wxid>\FileStorage\File\yyyy-MM` 第 5 层及其下属 1 层子目录），`depth >= 6` 时仅扫描当前目录文件、不再枚举第 7 层子目录。 |
| **跳过重解析点与 Hidden / System 目录** | `UserFolderSweeper.ShouldEnterDirectoryAttributes` 统一校验 `(attributes & (FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System)) == 0`，用于递归子目录（`depth >= 1`）；读取属性异常时写 `AgentLog.Warn` 并跳过（根级 `CommonDesktopDirectory` 在 Windows 默认带 `Hidden`，在根级不误排）。 |
| **排除课件库子树与程序自身目录** | `BuildExcludedDirectories(_config.LibraryRoot, appDir)` 收集 `LibraryRoot` 与 `AppDomain.CurrentDomain.BaseDirectory`；`IsPathEqualOrSubtree` 采用规范化路径 + 尾部分隔符前缀匹配（`OrdinalIgnoreCase`），排除自身目录与课件库根目录及全部子目录，同时不误伤同前缀兄弟目录（如 `班级课件库备份`）。 |
| **单次访问条目上限 20000 / 入队上限 5000** | `MaxVisitedEntries = 20000`、`MaxEnqueuedCandidates = 5000`：<br>- 每次文件与子目录访问前检查 `totalVisited >= _maxVisitedEntries`，超限立即停止遍历并写 `AgentLog.Warn`；<br>- 每次候选文件通过过滤并准备入队前检查 `currentEnqueuedTotal >= _maxEnqueuedCandidates`，超限立即停止遍历并写 `AgentLog.Warn`。 |
| **后台 BelowNormal 线程 + 串行去重入队** | `StartBackgroundSweep()` 启动独立后台线程（`Name = "SlideKeeper.UserFolderSweeper"`、`IsBackground = true`、`Priority = ThreadPriority.BelowNormal`）；入队统一走 `SerialMoveQueue.Instance.MoveToLibrary`，不新建并行搬运。 |
| **手写队列迭代 + 逐目录容错** | 采用 `Queue<DirQueueNode>`（BFS 广度优先，避免单棵深大目录提前耗尽 20000 配额导致浅层文件饿死），全仓零 `SearchOption.AllDirectories`；文件枚举与子目录枚举均逐目录 `try/catch`，单目录失败写 `AgentLog.Warn` 后继续其余目录。 |
| **过滤规则与既有延迟政策隔离** | 文件依次经过 `FileFilterHelper.IsCandidateFileName`（扩展名白名单 + `IgnorePrefixes` `{ "~$", ".", "~" }`，逻辑未改）及 `FileFilterHelper.IsWithinSizeLimit` 后再入队；不套用 24 小时延迟；原 `DesktopSweeper` 每日定时巡检与 24 小时规则原封不动保留。 |
| **单行汇总日志** | 每次补扫结束通过 `AgentLog.Info` 写出一行汇总（含根目录数、总访问条目、总扫描文件、总入队、总跳过、截断状态及各根 `扫描/入队/跳过` 明细）。 |

---

## 3. 触发点与防重入

1. **启动自动触发**：`AgentServiceHost.TryInitializeServices()` 初始化就绪并执行完 `_onInitialized` 后，异步调用 `SweepUserFoldersNow()`（不阻塞托盘图标、首次运行快捷方式及主界面显示；若 D 盘延迟就绪，60 秒重试成功初始化后同样会触发一次）。
2. **托盘「立即整理桌面」**：`UnifiedApplicationContext.OnSweepNowClicked`（及 `TrayApplicationContext.OnSweepNowClicked`）在调用 `SweepDesktopNow()` 的同时一并调用 `SweepUserFoldersNow()`。
3. **打开 / 刷新界面路径**：
   - `UnifiedApplicationContext.ShowMainWindow(true)`（托盘双击、右键「打开界面」、单实例唤醒已有窗口，包含 `--autostart` 静默启动后首次打开界面及关闭进托盘后重新打开刷新 `RefreshLibraryAndSettings()`）会调用 `_agentHost.SweepUserFoldersNow()`；普通启动首开由 `AgentServiceHost.Start()` 已触发，不重复触发。
   - `MainForm` 按键盘 `F5` 刷新时通过 `RefreshRequested` 回调同步触发 `_agentHost.SweepUserFoldersNow()`。
4. **防重入**：`UserFolderSweeper` 内部通过 `Interlocked.CompareExchange(ref _isSweeping, 1, 0)` 保证并发或重入触发直接日志跳过并返回 `false` / `0`，不会同时存在两个补扫线程。

---

## 4. 编译与单元测试结果

- **全量编译命令**：`/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental`
  - 结果：全部 7 个工程编译通过，**`0 Warning(s), 0 Error(s)`**。
- **Mono 单元测试实测（Linux `Mono 6.8.0.105`）**：
  - `SlideKeeper.Core.Tests`：**`PASS=121, FAIL=0`**（持平基线 121，零删改）。
  - `SlideKeeper.Agent.Tests`：**`PASS=146, FAIL=0`**（基线 81 → 净增 65 项，覆盖 `AgentServiceHost` 启动/刷新异步触发与未就绪保护、4 根解析与 `Downloads` 拼装/异常缺失跳过/去重、深度 6 截断、重解析点与 `Hidden`/`System` 纯函数与磁盘替身跳过、`~$`/`.`/`~`/非白名单/超大小过滤、课件库子树与程序目录排除、20000/5000 上限截断告警、单行汇总日志、`BelowNormal` 后台线程与防重入、以及 `SerialMoveQueue` 端到端下载/微信目录移动归档）。
  - `SlideKeeper.Viewer.Tests`：**`PASS=187, FAIL=0`**（持平基线 187，Viewer 测试未受影响）。

---

## 5. v1.3 打包清单与 SHA256 校验

`release/SlideKeeper/` 保持 5 件绿色免安装结构（无 `.pdb`、无测试工程产物、无散装字体）：

| 包内相对路径 | 大小 (Bytes) | SHA256 |
|---|---:|---|
| `SlideKeeper/SlideKeeper.Core.dll` | 45,056 | `b06a3bf1cd1bf2584dd79027819af7af0023dc07187b3b67a038757eacf9b24f` |
| `SlideKeeper/SlideKeeper.exe` | 25,576,448 | `302fdd46d4aa9a9aa1f56c504567ed962eaee0b0a8d3d7571e85a04c460f7bd9` |
| `SlideKeeper/SlideKeeper.exe.config` | 169 | `d3ac458f80301bf7e6b9428a5a479317a613e0145a23d98315a3a3906ba9436a` |
| `SlideKeeper/version.txt` | 1,183 | `b5832eff4154e6da5e7f3ca660c645ca86a3d609b4bfabbec81c0a49e788e872` |
| `SlideKeeper/安装说明.txt` | 7,554 | `f45d98801cf7df58216a76264dca3c7fa42068a416086fe3cc400f3db362b079` |

- **发布安装包校验**：
  - `release/SlideKeeper-完整安装包.zip`：`17,237,676` 字节，SHA256：**`7a16ed288aecfeb90e4d9481843a5d14c307d041dc63cc92fce6750e63f7550e`**（ZIP 内中文文件名 `安装说明.txt` 已启用 UTF-8 标志 `0x800`）。
  - `~/workspace/goals/slidekeeper/files/SlideKeeper-完整安装包.zip`：已覆盖复制，大小（`17,237,676` 字节）与 SHA256 完全一致。

---

## 6. 环境限制声明与 Windows 真机待验清单

- **声明**：本机为 Linux 容器环境，**未运行** `SlideKeeper.exe` Windows GUI 程序；Windows `SpecialFolder`（桌面 / `Public\Desktop` / `Downloads` / `Documents` 含微信 `WeChat Files` 与 `xwechat_files` 目录、NTFS Junction 重解析点与 `Hidden`/`System` 目录属性、托盘菜单与 F5 刷新联动）**真机验证待用户完成**。
- **建议 Windows 真机验收项**：
  1. 解压 `SlideKeeper-完整安装包.zip` 后运行 `SlideKeeper.exe`，在 `D:\班级课件库\_Config\agent.log` 中检查启动后自动记录的 `UserFolderSweeper 补扫汇总` 日志，核对各根扫描/入队/跳过数。
  2. 在「下载」、桌面子文件夹及「文档\WeChat Files / xwechat_files」放置测试 `.pptx` 与临时 `~$*.pptx`，验证启动、关闭进托盘再打开界面、界面按 `F5` 刷新及托盘右键「立即整理桌面」均能即时捕获有效课件且不误动 `~$` 临时文件。
  3. 确认即使 `D:\班级课件库` 或 `SlideKeeper.exe` 所在目录被放到桌面/文档中，也不会被 `UserFolderSweeper` 重复扫入。
