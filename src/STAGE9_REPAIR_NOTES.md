# SlideKeeper v1.5.1 小更新交付说明（已收课件日期一次性修复 + 升版打包）

## 1. 任务执行边界确认

严格按 `docs/DISPATCH_V151_REPAIR.md` 执行 v1.5.1 小更新（历史已收课件时间戳一次性修复）与升版打包：
- **未修改任何无关功能代码、UI 皮肤或定稿尺寸**；
- **全工程维持 `net46` + `C# 7.3`**，零新增 NuGet 依赖，配置模型无 `Dictionary`，全仓零 `SearchOption.AllDirectories`；
- **未部署 Netlify、未改动复古站**：`netlify-drop/`、`netlify-drop.zip` 等保留原样未动；
- **旧版 v1.4 / v1.5 包保留未动**：
  - `~/workspace/goals/slidekeeper/files/SlideKeeper-完整安装包.zip`（v1.4）：`17,220,511` 字节，SHA256 `02653dabe71ad89317d3d8ef9394e179899aad79bdbd561325846b55a4125964`；
  - `~/workspace/goals/slidekeeper/files/SlideKeeper-完整安装包-v1.5.zip`（v1.5）：`18,388,871` 字节，SHA256 `a43583269c169fee3ca7b86a89f1c76010ec68e8ea9b200982342e3ddba1a4d6`。

---

## 2. 改动清单

### 2.1 核心与后台功能改动
1. **`src/SlideKeeper.Core/LibraryDateRepairHelper.cs`（新增）**：
   - `ShouldSkipSubjectDirectory`：跳过 `_Config`、任何以 `_` / `.` / `$` 开头目录及 `System Volume Information`；
   - `TryParseMonthFolder` / `IsValidMonthFolderName`：严格校验 `yyyy-MM`（4 位 ASCII 年 + `-` + 2 位 ASCII 月，年份 `1..9999`、月份 `1..12`）；
   - `TryParseEncodedDate` / `TryParseEncodedDateFromRelativePath`：严格要求月份文件夹 `yyyy-MM`、文件名 `MMdd_` 前缀（且前缀后至少保留 1 个字符），文件名前缀月份必须与文件夹月份一致，年/月/日必须构成合法公历日期（含闰年 `0229` 校验，拒绝 `0230`、平年 `0229` 等）；相对路径解析严格限定 3 段 `{学科}/{yyyy-MM}/{MMdd_原名}`；任一不符返回 `false`，绝不猜测；
   - `NeedsRepair`：仅当文件当前 `LastWriteTime.Date != encodedDate.Date` 时判定需要修复，同日不同时间（含已修为 `00:00`）一律跳过，保证幂等；
   - `BuildLocalMidnight`：构造编码日期当天本地时间 `00:00:00`（`DateTimeKind.Local`）。
2. **`src/SlideKeeper.Core/Models/AppConfig.cs` & `src/SlideKeeper.Core/ConfigManager.cs`**：
   - `AppConfig` 新增 `[DataMember(Order = 14)] public bool LibraryDateRepairDone`（默认 `false`），沿用 `ViewerFontScale` 的存在性追踪模式（`HasLibraryDateRepairDoneField` + `ApplyDefaults` 预置）；
   - `ConfigManager.LoadOrCreateDefaults` 新增 `MergeMissingLibraryDateRepairDoneDefault`，对缺少该字段的旧 `config.json` 自动补齐 `"LibraryDateRepairDone": false` 并原子写回；完整配置再次加载不触发多余写回。
3. **`src/SlideKeeper.Agent/LibraryDateRepairer.cs`（新增）**：
   - 手工逐层遍历 `{库根}` -> 第一层学科目录 -> 第二层 `yyyy-MM` 月份目录 -> 该层文件（全程仅使用 `SearchOption.TopDirectoryOnly`，禁用 `SearchOption.AllDirectories`，跳过目录与文件的 `ReparsePoint` 及系统目录）；
   - 对判定需要修复的文件，调用 `File.SetLastWriteTime` 与 `File.SetCreationTime` 写回编码日期当天本地 `00:00:00`，不改动文件内容、文件名和存放位置；
   - 单文件异常（占用/只读/权限等）捕获后记入 `AgentLog.Warn` 并递增 `FailedFiles`，继续处理其余文件不中断整体；
   - 正常扫描结束后向 `agent.log` 写一行汇总：`"库日期一次性修复完成: 检查 {X} 个文件，修复 {Y} 个，失败 {Z} 个"`（无文件可修时同样写出 `修复 0 个`）；若枚举阶段发生中途异常，记录告警并将 `Completed` 置 `false`。
4. **`src/SlideKeeper.Agent/AgentServiceHost.cs`**：
   - 在 `TryInitializeServices` 确定 `realLibraryRoot` 并清理残留 `.part` 之后、启动 `SerialMoveQueue` / `QqFolderWatcher` / `DesktopSweeper` / `UserFolderSweeper` / `DriveSweeper` / `UsbRecentCapturer` 之前，当 `!appConfig.LibraryDateRepairDone` 时同步执行一次 `RunOneTimeLibraryDateRepairIfNeeded`；
   - 修复扫描正常完成（`Completed == true`）后置 `appConfig.LibraryDateRepairDone = true` 并调用 `ConfigManager.SaveAppConfig` 原子写回配置（若配置写回失败或扫描中途异常，则保持 `false` 以便下次启动安全重试）。

### 2.2 单元测试新增
- **`src/SlideKeeper.Core.Tests/Program.cs`**：新增第 15 组 `Test15_V151LibraryDateRepairHelperAndConfig`（+40 项断言），覆盖合法日期与闰年解析、正反斜杠相对路径、月份不一致、`0230`/平年 `0229`/`0431`/`1100` 等非法日期、缺失/畸形前缀、非 `yyyy-MM` 月目录、非 3 段结构及 `_Config`/点/下划线目录拒绝对象、`NeedsRepair` 判定与幂等性、`LibraryDateRepairDone` 旧配置自动补齐与往返持久化；
- **`src/SlideKeeper.Agent.Tests/Program.cs`**：新增第 13 组 `Test13_V151LibraryDateRepairerAndHostIntegration`（+47 项断言），覆盖真实临时目录假库（错位时间改回编码日期且内容逐字节不变、同日非零时分原样保留、`_Config`/`_Backup`/`.sync`/学科根目录散文件/非 `yyyy-MM` 目录/深层子目录/无前缀/月份不一致/`0230` 均不动、汇总日志写入）、重复运行幂等性、空库写 0 修复日志、单文件失败隔离、中途目录枚举异常返回未完成标志、以及 `AgentServiceHost` 中途失败重试与完成后跳过复扫集成验证。

### 2.3 升版与说明文档改动（统一升至 `1.5.1.0`）
- **7 个 `AssemblyInfo.cs` 与 2 处 `app.manifest`**：
  - `src/SlideKeeper.Core/Properties/AssemblyInfo.cs`：`1.5.0.0` -> `1.5.1.0`
  - `src/SlideKeeper.Agent/Properties/AssemblyInfo.cs`：`1.5.0.0` -> `1.5.1.0`
  - `src/SlideKeeper.Viewer/Properties/AssemblyInfo.cs`：`1.5.0.0` -> `1.5.1.0`
  - `src/SlideKeeper.App/Properties/AssemblyInfo.cs`：`1.5.0.0` -> `1.5.1.0`
  - `src/SlideKeeper.Core.Tests/Properties/AssemblyInfo.cs`：`1.5.0.0` -> `1.5.1.0`
  - `src/SlideKeeper.Agent.Tests/Properties/AssemblyInfo.cs`：`1.5.0.0` -> `1.5.1.0`
  - `src/SlideKeeper.Viewer.Tests/Properties/AssemblyInfo.cs`：`1.5.0.0` -> `1.5.1.0`
  - `src/SlideKeeper.App/app.manifest`：`1.5.0.0` -> `1.5.1.0`
  - `src/SlideKeeper.Viewer/app.manifest`：`1.5.0.0` -> `1.5.1.0`
- **`release/SlideKeeper/version.txt`**：版本号更新为 `1.5.1`，新增说明行 `历史归档修复 (v1.5.1): 首次启动自动修复旧版归档文件的日期（按归档时日期改回，只修时间，不改动文件内容、文件名与位置）`，同步更新三套测试通过数字（UTF-8 BOM + CRLF，`2,289` 字节）；
- **`release/SlideKeeper/安装说明.txt`**：仅第 1 行标题 `v1.5` 改为 `v1.5.1`，其余内容一字未动，保持 UTF-8 BOM + CRLF（`8,612` 字节）。

---

## 3. 全量编译与单元测试结果

### 3.1 Release 全量编译
执行命令：
```bash
/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental
```
结果：**`Build succeeded. 0 Warning(s), 0 Error(s)`**（全 6 个工程通过）。

### 3.2 三套单元测试实测（Linux `Mono 6.8.0.105`）
升版全量编译后运行全套测试：

| 测试工程 | 命令 | 基线 | 本次实测 | 净增 |
|---|---|---:|---|---:|
| `SlideKeeper.Core.Tests` | `mono src/SlideKeeper.Core.Tests/bin/Release/net46/SlideKeeper.Core.Tests.exe` | 330 | **`PASS=370, FAIL=0`** | +40 |
| `SlideKeeper.Agent.Tests` | `mono src/SlideKeeper.Agent.Tests/bin/Release/net46/SlideKeeper.Agent.Tests.exe` | 301 | **`PASS=348, FAIL=0`** | +47 |
| `SlideKeeper.Viewer.Tests` | `mono src/SlideKeeper.Viewer.Tests/bin/Release/net46/SlideKeeper.Viewer.Tests.exe` | 321 | **`PASS=321, FAIL=0`** | 0 |
| **合计** | — | **952** | **`1,039 / 1,039`** | **+87** |

---

## 4. v1.5.1 打包产物与解压自检

### 4.1 压缩包产物
- 交付产物：`~/workspace/goals/slidekeeper/files/SlideKeeper-完整安装包-v1.5.1.zip`（本地副本 `release/SlideKeeper-完整安装包-v1.5.1.zip`）
- **文件大小**：**`18,391,491` 字节**
- **SHA256**：**`8ea7cae0cd139d5eef1ffe0f1d5d008587843b1d2f362c043550e4bda2d97d86`**

### 4.2 解压核对（9 文件齐全、无 `.pdb`、PDF 逐字节一致）
使用 `unzip` 将 `~/workspace/goals/slidekeeper/files/SlideKeeper-完整安装包-v1.5.1.zip` 解压至临时目录核对，共 **9** 个文件（中文条目 `SlideKeeper/安装说明.txt` 与 `SlideKeeper/SlideKeeper-使用说明.pdf` 均含 UTF-8 标志 `0x800`），无任何 `.pdb` 或多余文件：

| 包内相对路径 | 大小 (Bytes) | SHA256 | 备注 |
|---|---:|---|---|
| `SlideKeeper/SlideKeeper.exe` | 281,088 | `f11686f4dc401d708164731bc9c4809c39f011f645573f6dde72423d48115ec2` | v1.5.1.0 Release（net46） |
| `SlideKeeper/SlideKeeper.Core.dll` | 88,064 | `f9f969c5409e3a91f25251fc7c694108e17b1d6e487af72be3614122de104a75` | v1.5.1.0 Release（net46） |
| `SlideKeeper/SlideKeeper.exe.config` | 169 | `c3ff3b7100f1a0d0580e3f95d0b7f628d0d5a22342b888d2c647cc2ec146f5bd` | `v4.6` 运行时配置 |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-55-Regular.ttf` | 8,532,824 | `be33bc8d45ced30fa5c542f6f056565baf85003d4e079522110d76016f8a04e2` | 与 `assets/fonts/` 一致 |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-65-Medium.ttf` | 8,429,388 | `d92b378a2d08ac1e5c2b87d03b9939fdfae93d3c336b6a13ac4e00ce44f6db9e` | 与 `assets/fonts/` 一致 |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-85-Bold.ttf` | 8,371,268 | `d50f483fd8d9f95f9edbecdc199aee5fa9ddc5db8027f0d80334c3f502af61c8` | 与 `assets/fonts/` 一致 |
| `SlideKeeper/version.txt` | 2,289 | `b8f270965ee15ddae996fc242298e6fbe888a734c89519a1da1744cf2437e886` | UTF-8 BOM + CRLF |
| `SlideKeeper/安装说明.txt` | 8,612 | `0dca22b0375d164c8ce31bd032ff20587c7f01d3ddd36273c433767ea427777a` | UTF-8 BOM + CRLF，`flag_bits=0x800` |
| `SlideKeeper/SlideKeeper-使用说明.pdf` | 1,538,371 | `429f974ab95bcc62b24c5b6cc60a12bf7d4311114fa260fe220c89eca07257f9` | 与源 PDF 逐字节一致，`flag_bits=0x800` |

### 4.3 `SlideKeeper.exe.config` 原文
```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <startup>
    <supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.6" />
  </startup>
</configuration>
```
已确认 `sku=".NETFramework,Version=v4.6"`。

### 4.4 解压产物与全套构建版本实测
```text
SlideKeeper.exe | AssemblyVersion=1.5.1.0 | FileVersion=1.5.1.0 | ProductVersion=1.5.1.0
SlideKeeper.Core.dll | AssemblyVersion=1.5.1.0 | FileVersion=1.5.1.0 | ProductVersion=1.5.1.0
SlideKeeper.Core.Tests.exe | AssemblyVersion=1.5.1.0 | FileVersion=1.5.1.0 | ProductVersion=1.5.1.0
SlideKeeper.Agent.exe | AssemblyVersion=1.5.1.0 | FileVersion=1.5.1.0 | ProductVersion=1.5.1.0
SlideKeeper.Agent.Tests.exe | AssemblyVersion=1.5.1.0 | FileVersion=1.5.1.0 | ProductVersion=1.5.1.0
SlideKeeper.Viewer.Tests.exe | AssemblyVersion=1.5.1.0 | FileVersion=1.5.1.0 | ProductVersion=1.5.1.0
```

### 4.5 全工程目标框架核查
执行 `grep -rn "<TargetFramework>" src/*/*.csproj` 输出：
```text
src/SlideKeeper.Agent.Tests/SlideKeeper.Agent.Tests.csproj:5:    <TargetFramework>net46</TargetFramework>
src/SlideKeeper.Agent/SlideKeeper.Agent.csproj:5:    <TargetFramework>net46</TargetFramework>
src/SlideKeeper.App/SlideKeeper.App.csproj:5:    <TargetFramework>net46</TargetFramework>
src/SlideKeeper.Core.Tests/SlideKeeper.Core.Tests.csproj:5:    <TargetFramework>net46</TargetFramework>
src/SlideKeeper.Core/SlideKeeper.Core.csproj:4:    <TargetFramework>net46</TargetFramework>
src/SlideKeeper.Viewer.Tests/SlideKeeper.Viewer.Tests.csproj:5:    <TargetFramework>net46</TargetFramework>
```

---

## 5. 环境声明

本机为 Linux 容器环境，单元测试运行于 `Mono 6.8.0.105`（注：Linux/Mono 文件系统不支持直接写回文件 `CreationTime` 诞生时间戳，但 `LibraryDateRepairer` 已在生产代码中同时调用 `File.SetLastWriteTime` 与 `File.SetCreationTime`；Windows 实机下的 `CreationTime` 写回与 `SlideKeeper.exe` 首次启动修复待在目标教室 Windows 机器上实测确认）。
