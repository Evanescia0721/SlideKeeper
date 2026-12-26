# SlideKeeper 阶段 9-B 交付说明 (STAGE9B_NOTES)

## 1. 任务执行概要

严格按照 `docs/DISPATCH_STAGE9B.md` 完成阶段 9-B 全部功能开发与测试验证（基于阶段 9-A 的 `net46` + `C# 7.3` 工程配置，零新增 NuGet 依赖，配置模型禁用 `Dictionary`，全仓零 `SearchOption.AllDirectories`，未升版本号（保持 `1.4.0.0`），未打包）。

---

## 2. 改动文件清单

### 2.1 新增文件
- `src/SlideKeeper.Core/PathDiscoveryHelper.cs`：抽取微信/QQ 路径探测共享逻辑（多编码容错读 INI、Windows/Unix 绝对路径判定、路径风格兼容拼接、就绪固定盘根枚举、目录存在性规范化去重）。
- `src/SlideKeeper.Core/WeChatPathDiscovery.cs`：新增微信 3.x / 4.0 目录探测（纯函数 `ParseWeChatIniRoot`、容错读取 `ReadWeChatIniRoot`、目录枚举 `DiscoverWeChatWatchPaths`）。
- `src/SlideKeeper.Agent/SweepPathHelper.cs`：抽取 `UserFolderSweeper` 与 `DriveSweeper` 共享的路径规范化、子树排除、`Hidden|System|ReparsePoint` 属性校验、候选过滤与安全 BFS 迭代遍历核心（含逐目录 `UnauthorizedAccessException` / `PathTooLongException` / `IOException` / `Exception` 隔离捕获）。
- `src/SlideKeeper.Agent/DriveSweeper.cs`：新增非系统固定盘全盘安全扫描器（`MaxDepth = 5`、`MaxVisitedEntries = 20000`、`MaxEnqueuedCandidates = 5000`、`BelowNormal` 后台线程、独立防重入锁、黑名单与点目录过滤、`LibraryRoot`/`BaseDirectory` 子树排除、可注入文件/目录枚举器与属性/大小/驱动器探针）。
- `src/STAGE9B_NOTES.md`：本交付说明文档。

### 2.2 修改文件
- `src/SlideKeeper.Core/Models/AppConfig.cs`：新增 `[DataMember(Order = 12)] public bool EnableDriveSweep`（默认 `true`）及反序列化存在性标记 `HasEnableDriveSweepField`，用于精确识别旧 `config.json` 是否缺少该字段。
- `src/SlideKeeper.Core/ConfigManager.cs`：
  - 新增 `MergeMissingDriveSweepDefault(AppConfig)`，在 `LoadOrCreateDefaults` 中对缺少 `EnableDriveSweep` 的旧 `config.json` 自动补齐 `true` 并回存缩进 JSON（保留用户显式设置的 `false`，完整配置不触发多余重写）。
  - `CreateDefaultRulesConfig()` 英语关键词列表在「阅读理解」后新增 `「派生词」`（10 类目合计由 866 词增至 867 词）。
  - `TryBackupLegacyRulesFile(string rulesPath, int legacyVersion)` 沿用既有升级备份机制：缺失/v1 备份为 `rules.json.v1.bak`，v2 备份为 `rules.json.v2.bak`，随后写入 `Version = 3` 默认规则。
  - `SynthesizeWatchPathsIfEmpty` 路径子目录判定扩展覆盖 `FileRecv` / `Recv`（保留原有 `nt_qq` 与 `auto` 逻辑）。
- `src/SlideKeeper.Core/Models/RulesConfig.cs`：`LatestVersion` 由 `2` 升级为 `3`。
- `docs/KEYWORDS_V2.json`：英语关键词列表同步新增 `「派生词」`（与 `ConfigManager.cs` 完全一致，共 867 词）。
- `src/SlideKeeper.Core/QqPathDiscovery.cs`：扩展读取 `%PUBLIC%\Documents\Tencent\QQ\UserDataInfo.ini`（纯函数 `ParseUserDataInfoIni`、多候选根回落顺序与双版本 `Recv`/`FileRecv` 枚举）。
- `src/SlideKeeper.Agent/UserFolderSweeper.cs`：复用 `SweepPathHelper` 消除重复逻辑，保留既有全部 API；新增内部 `extraRootsProvider` 供宿主将探测到的 QQ/微信目录以 depth=0 一并纳入启动/刷新补扫。
- `src/SlideKeeper.Agent/QqFolderWatcher.cs`：`WatchTarget` 新增 `Source` 来源标识；展开 `"auto"` 时同时挂载 `QqPathDiscovery` 与 `WeChatPathDiscovery` 目录；**确认并加固 Recv/微信目录 `IncludeSubdirectories = true`**；新增 `GetActiveWatchTargetsSnapshot()` 供启动日志汇总使用。
- `src/SlideKeeper.Agent/UsbRecentCapturer.cs`：新增 `GetMountedRemovableDrivesSnapshot()` 与 `GetExistingRecentDirectory()` 供启动日志打印真实挂载状态。
- `src/SlideKeeper.Agent/AgentServiceHost.cs`：集成 `_driveSweeper` 与 `SweepDrivesNow()`；初始化完成后先向 `agent.log` 分组写入全部实际挂载的监控/扫描路径汇总，再异步触发 `SweepUserFoldersNow()` 与 `SweepDrivesNow()`；退出/清理阶段安全释放 `_driveSweeper`。
- `src/SlideKeeper.Agent/TrayApplicationContext.cs`：独立 Agent 托盘「立即整理桌面」同步触发 `_serviceHost.SweepDrivesNow()`。
- `src/SlideKeeper.App/UnifiedApplicationContext.cs`：托盘「立即整理桌面」、托盘/单实例唤醒显示刷新（`ShowMainWindow(true)`）及主窗体 `F5` `RefreshRequested` 均在调用 `SweepUserFoldersNow()` 的同时触发 `_agentHost.SweepDrivesNow()`。
- 测试工程增量更新：
  - `src/SlideKeeper.Core.Tests/Program.cs`：更新 `Test01`/`Test10` 对 `LatestVersion = 3` 与 `867` 词的期望，新增 `Test13_Stage9bWeChatQqDiscoveryAndRulesV3`。
  - `src/SlideKeeper.Agent.Tests/Program.cs`：新增 `Test11_Stage9bDriveSweeperAndStartupMountLog`。
  - `src/SlideKeeper.Viewer.Tests/Program.cs`：新增 `Test13_Stage9bViewerConfigUpgradeAndDerivedWord`。

---

## 3. 核心逻辑与探测路径汇总说明

### 3.1 非系统固定盘全盘安全扫描 (`DriveSweeper`)
1. **盘符筛选**：调用 `DriveInfo.GetDrives()`，仅保留 `DriveType == DriveType.Fixed && IsReady == true`，排除系统盘根（由 `Environment.SystemDirectory` → `SpecialFolder.Windows` → `%SystemDrive%` 提取，如 `C:\`）。
2. **安全遍历**：采用 `Queue<DirQueueNode>` 手写 BFS 迭代遍历（严禁 `SearchOption.AllDirectories`），盘根为深度 `0`，最大深度 `MaxDepth = 5`（第 5 层目录内文件照常扫描，第 6 层子目录不进入）。
3. **容错与黑名单**：
   - 文件枚举与子目录枚举各自独立 `try-catch`（显式捕获 `UnauthorizedAccessException`、`PathTooLongException`、`IOException` 及兜底 `Exception`），单目录失败记录 `AgentLog.Warn` 后继续扫描其余目录。
   - 目录名黑名单（大小写不敏感）：`$RECYCLE.BIN`、`System Volume Information`、`Windows`、`Program Files`、`Program Files (x86)`、`ProgramData`、`Recovery`，以及以 `.` 开头的目录；同时跳过 `Hidden`、`System`、`ReparsePoint` 属性目录，整棵排除 `LibraryRoot` 子树与程序自身 `BaseDirectory` 子树。
4. **开关与触发**：受 `AppConfig.EnableDriveSweep`（默认 `true`）控制；后台 `BelowNormal` 线程执行，单次访问上限 `20000`、入队上限 `5000`，入队走 `SerialMoveQueue.Instance.MoveToLibrary`（底层由 `FileSafetyHelper` 完成安全移动并保留时间戳）；与 `UserFolderSweeper` 共享启动/托盘/界面刷新/`F5` 触发入口但防重入锁彼此完全独立。

### 3.2 微信路径探测 (`WeChatPathDiscovery`)
1. **INI 解析**：读取 `%APPDATA%\Tencent\WeChat\All Users\config\3ebffe94.ini`，纯函数 `ParseWeChatIniRoot(iniContent, documentsPath)` 取首行（去除 `\0` / BOM / 引号 / 多余换行与尾部斜杠）；若为 `MyDocument:`（不区分大小写）则回落 `documentsPath`；文件缺失、空内容或异常时静默返回 `null` 不报错不弹窗。
2. **微信 3.x**：按 `ini 路径 → 文档目录` 顺序（去重）扫描 `{root}\WeChat Files\{账号}\FileStorage\File\` 与 `{root}\WeChat Files\{账号}\FileStorage\MsgAttach\`。
3. **微信 4.0**：按 `文档目录 → ini 路径（若不同）` 顺序（去重）扫描 `{root}\xwechat_files\{账号}\msg\file\`。
4. 仅返回真实存在且去重后的目录列表，同步供 `QqFolderWatcher`（实时监听 `IncludeSubdirectories = true`）与 `UserFolderSweeper`（作为 depth=0 根进行启动/F5 补扫）挂载。

### 3.3 QQ 路径补全与 `QqFolderWatcher` 子目录监听核查
1. **`UserDataInfo.ini` 解析**：读取 `%PUBLIC%\Documents\Tencent\QQ\UserDataInfo.ini`（并兼容 `SpecialFolder.CommonDocuments` 回落），纯函数 `ParseUserDataInfoIni` 逐行容错提取形如绝对路径且末级目录为 `Tencent Files` 的条目（跳过注释、`[Section]`、相对路径及非 `Tencent Files` 路径，去引号与尾部斜杠并去重）。
2. **候选根顺序**：`UserDataInfo.ini` 给出路径 → `{MyDocuments}\Tencent Files` → 各就绪固定盘根 `\Tencent Files`，对每个实际存在的根目录枚举 `{账号}\FileRecv` 与 `{账号}\nt_qq\nt_data\File\Recv`。
3. **`QqFolderWatcher.IncludeSubdirectories` 核查与加固说明**：
   - 原实现在 `WatchPaths` 为 `"auto"` 时依赖 `WatchPathEntry.IncludeSubdirectories` 的配置值（新建配置默认为 `true`，但若旧/手改配置将 `"auto"` 项设为 `false`，或手动配置路径为 `...\FileRecv` 而不含 `nt_qq` 时，会导致 `IncludeSubdirectories = false`，漏掉按月子目录）。
   - 本次已改为：**所有经 `"auto"` 展开的 QQ 与微信接收目录均强制 `IncludeSubdirectories = true`**；同时在 `ConfigManager.ShouldIncludeSubdirectoriesForPath` 与 `QqFolderWatcher.IsQqRecvPath` 中对包含 `nt_qq`、`FileRecv`、`Recv` 路径段的手动路径也自动启用 `IncludeSubdirectories = true`。

### 3.4 启动日志打印全部挂载路径 (`AgentServiceHost`)
`AgentServiceHost` 服务就绪后向 `agent.log` 逐行写入结构化挂载摘要：
- 标题：`=== 本次启动挂载的监控/扫描路径 ===`
- 分组打印实际生效目录：`[桌面/下载/文档]`、`[QQ]`、`[微信]`、`[自定义监听]`（有则打印）、`[全盘扫描-盘根]`/`[全盘扫描-排除子树]`/`[全盘扫描-黑名单]`（禁用时打印禁用提示）、`[USB监听-可移动盘]`/`[USB监听-Recent]`（不存在的候选路径不作为已挂载项输出）。
- 汇总尾行：`=== 本次启动挂载路径总数: N (桌面/下载/文档=..., QQ=..., 微信=..., 自定义=..., 全盘盘根=..., USB=...) ===`。

### 3.5 英语关键词「派生词」与 `rules.json` v2 → v3 升级
- `docs/KEYWORDS_V2.json` 与 `ConfigManager.CreateDefaultRulesConfig()` 的英语关键词列表均新增 `「派生词」`（共 10 类目 867 词，英语 57 词）。
- `RulesConfig.LatestVersion` 升至 `3`；加载旧版 `rules.json` 时按原版本备份（v0/v1 → `rules.json.v1.bak`，v2 → `rules.json.v2.bak`）并覆盖写出 `Version = 3` 默认规则。

---

## 4. 编译与三套单元测试结果

- **全量 Release 编译**：
  ```bash
  /home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental
  ```
  结果：**`0 Warning(s), 0 Error(s)`**（全部 6 个 `net46` + `C# 7.3` 工程编译通过）。

- **Mono 单元测试实测（Linux `Mono 6.8.0.105`）**：
  - `SlideKeeper.Core.Tests`：**`PASS=297, FAIL=0`**（阶段 9-A 基线 `258`，净增 **`+39`** 项；注：同步将原 `Test01`/`Test10` 中 5 处针对旧 `LatestVersion=2` / `866` 词数的断言更新为 `Version=3` / `867` 词并补入 v2→v3 升级验证）。
  - `SlideKeeper.Agent.Tests`：**`PASS=239, FAIL=0`**（阶段 9-A 基线 `178`，净增 **`+61`** 项；覆盖 `DriveSweeper` 非系统固定盘筛选、注入 `UnauthorizedAccessException`/`PathTooLongException`/`IOException` 假枚举器安全跳过与 `agent.log` 告警、黑名单/点目录/`Hidden|System|ReparsePoint`/子树排除/深度 5 截断、开关关闭、与 `UserFolderSweeper` 独立防重入、`BelowNormal` 后台线程、`QqFolderWatcher` 子目录监听、`AgentServiceHost` 启动挂载日志及端到端 `SerialMoveQueue` 搬运）。
  - `SlideKeeper.Viewer.Tests`：**`PASS=243, FAIL=0`**（阶段 9-A 基线 `238`，净增 **`+5`** 项；覆盖 `ViewerConfigLoader` 自动补齐 `EnableDriveSweep`、v2→v3 升级备份与「派生词」分类）。

---

## 5. 环境限制与 Windows 实机待验清单

- **容器环境限制**：当前构建与测试运行在 Linux Mono 环境中，真实 Windows 磁盘驱动器（`C:\`、`D:\`、`E:\`）、NTFS `Hidden|System|ReparsePoint` 目录属性、Windows `%APPDATA%\Tencent\WeChat\All Users\config\3ebffe94.ini`、%PUBLIC% QQ `UserDataInfo.ini`、以及托盘/`F5` 实机交互需在目标 Windows 教室机验证（单元测试中通过可注入委托与临时目录替身覆盖）。
- **版本与打包**：按派工单红线，未修改程序集版本（维持 `1.4.0.0`），未执行打包。

---

## 6. 补丁：全盘扫描护栏

严格按 `docs/DISPATCH_STAGE9B_PATCH.md` 完成阶段 9-B 全盘扫描分类护栏补丁（保持 `net46` + `C# 7.3`、未升版本号、未打包）。

### 6.1 护栏设计与改动清单
- **`src/SlideKeeper.Core/ClassifierEngine.cs`**：
  - 新增纯文件名分类入口 `ClassifyByFileName(string fileName)`（与现有 `Classify` 共用 `ClassifyFileName`，仅按文件名预处理 + 显式学科锁定 + 关键词匹配裁决，不使用时间或课节上下文兜底）。
  - 新增静态判定方法 `IsClassifiedSubject(string subject)`（仅当结果非空且不等于 `UnclassifiedSubject`「其他-未归类」时返回 `true`）。
- **`src/SlideKeeper.Agent/SerialMoveQueue.cs`**：
  - 新增 `internal ClassifierEngine GetClassifierSnapshot()`，线程安全返回队列当前持有的 `ClassifierEngine` 实例（与 `ProcessItem` 正式入库分类使用同一实例与同一份 `RulesConfig`）。
- **`src/SlideKeeper.Agent/FileFilterHelper.cs`**：
  - 将 `ExtractFileName(string filePath)` 提升为 `internal static` 并补充空串守卫，供 `SweepPathHelper` 复用（避免两处路径截名逻辑重复，同时兼容 Windows 与 Linux Mono 下的测试路径风格）。
- **`src/SlideKeeper.Agent/UserFolderSweeper.cs`**：
  - `RootSweepStats` 新增 `SkippedUnclassifiedFiles`；`SweepSummary` 新增 `TotalSkippedUnclassifiedFiles` 与 `HasClassificationGuardrail`。
  - `UserFolderSweeper` 自身扫描不设置护栏（`ClassificationGuardrail = null`），桌面/公共桌面/下载/文档及 QQ/微信补扫对未分类文件仍照常入队。
- **`src/SlideKeeper.Agent/SweepPathHelper.cs`**：
  - `TraversalOptions` 新增 `ClassificationGuardrail`（类型 `ClassifierEngine`）。
  - `TryEnqueueCandidateFile` 通过扩展名/忽略前缀/大小限制后，若设置了 `ClassificationGuardrail`，在检查入队上限与调用 `_enqueueMoveFunc` 之前先调用 `classificationGuardrail.ClassifyByFileName(ExtractFileName(filePath))` 预判：仅 `ClassifierEngine.IsClassifiedSubject(predictedSubject)` 为 `true`（命中显式学科名锁定或关键词裁决到真实学科）才允许入队；落到「其他-未归类」者返回 `SkippedUnclassified`，不入队、不移动、不复制、源文件留原地，并计入 `SkippedUnclassifiedFiles` / `SkippedEntries`（不占用 `MaxEnqueuedCandidates` 配额，不逐个写日志）。
  - `FormatSummaryLogLine` 在 `HasClassificationGuardrail == true` 时于汇总行追加 `, 未分类跳过=N`（`UserFolderSweeper` 日志格式不变）。
- **`src/SlideKeeper.Agent/DriveSweeper.cs`**：
  - 新增 `DefaultClassifier`（基于 `ConfigManager.LoadOrCreateDefaults(null).Rules` 构建）作为未传外部提供器时的兜底，确保所有 `DriveSweeper` 构造路径均开启分类护栏；新增公开三参构造 `DriveSweeper(AppConfig, ClassifierEngine, Func<string, bool>)` 及内部 15 参构造支持注入 `Func<ClassifierEngine>`。
  - `ExecuteSweepCore()` 在每次扫描时解析共享 `ClassifierEngine` 并传入 `SweepPathHelper.ExecuteSweep`；除输出 `DriveSweeper 补扫汇总`（含 `未分类跳过=N`）外，当 `TotalSkippedUnclassifiedFiles > 0` 时在 `agent.log` 额外写一行汇总：`DriveSweeper 本次全盘扫描跳过未分类文件 N 个`（逐个被跳过的文件不刷日志）。
  - `EnableDriveSweep` 开关语义保持不变（`false` 不扫，`true` 带护栏扫）。
- **`src/SlideKeeper.Agent/AgentServiceHost.cs`**：
  - 创建 `_driveSweeper` 时注入 `() => SerialMoveQueue.Instance.GetClassifierSnapshot()`，确保全盘预判与队列内正式分类严格共用同一个 `ClassifierEngine` 实例与同一份 `rules.json`。
- **其余来源确认未变**：`UserFolderSweeper`、`DesktopSweeper`、`QqFolderWatcher`、`UsbRecentCapturer` 均未接入分类护栏，桌面/下载/文档/微信/QQ/U 盘监听与补扫行为完全不变。

### 6.2 单元测试与回归验证
- **`src/SlideKeeper.Core.Tests/Program.cs`**：在 `Test13` 补充 `ClassifyByFileName`（含早读课表存在下无命中仍返回「其他-未归类」）与 `IsClassifiedSubject` 共 7 项断言；`Core.Tests` 由 `297` 增至 **`PASS=304, FAIL=0`**（`+7`）。
- **`src/SlideKeeper.Agent.Tests/Program.cs`**：
  - `Test11` 适配护栏：因护栏现对全盘扫描始终生效，将原 `Test11` 中用于测试异常隔离/黑名单/深度边界/独立防重入的 4 个无特征占位文件名（`根课件.pptx`、`兄弟目录保留.pptx`、`5层边界课件.pptx`、`全盘扫描课件.pptx`）补充真实学科名以继续精确检验各自遍历边界（原第 3 部分黑名单/超深测试文件亦一并标出学科名以证明系由目录黑名单/深度截断拦截），并在端到端用例中接入 `queue.GetClassifierSnapshot`，断言数不变且全部通过。
  - 新增 **`Test12_Stage9bPatchDriveGuardrail`（+62 项断言）**：
    1. 假目录树三类文件（显式学科名、关键词命中、无命中含括号剥除与数学父目录边界）+ 早读课表时间窗验证不兜底放行 + 端到端搬运与未分类源文件留原地及不建「其他-未归类」目录；
    2. `agent.log` 汇总计数验证（`未分类跳过=3` 与单行 `DriveSweeper 本次全盘扫描跳过未分类文件 3 个`，且日志不含 3 个跳过文件名，零跳过时不写 `0 个` 汇总行）；
    3. 自定义 `rules` 下 `DriveSweeper` 与 `SerialMoveQueue` 共用同一 `ClassifierEngine` 实例一致性验证、以及两参/三参公开构造校验；
    4. 护栏不外溢验证：`UserFolderSweeper`（桌面/下载/微信/QQ）、`DesktopSweeper`、`QqFolderWatcher`、`UsbRecentCapturer` 对无分类文件照常收录并归档至「其他-未归类」；
    5. `AgentServiceHost` 启动联调与 `EnableDriveSweep=false` 开关不变验证。
  - `Agent.Tests` 由 `239` 增至 **`PASS=301, FAIL=0`**（`+62`）。
- **`src/SlideKeeper.Viewer.Tests/Program.cs`**：保持 **`PASS=243, FAIL=0`**。
- **全量 Release 编译**（`/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental`）：**`0 Warning(s), 0 Error(s)`**。
