# SlideKeeper 阶段 1 交付说明 (STAGE1_NOTES)

## 1. 交付文件清单

### 解决方案与工程文件
- `src/SlideKeeper.sln` — Visual Studio 解决方案，包含 `SlideKeeper.Core` 与 `SlideKeeper.Core.Tests`（已同步更新为 SDK 风格项目类型 GUID `{9A19103F-16F7-4668-BE54-9A1E7A4F7556}`）
- `src/SlideKeeper.Core/SlideKeeper.Core.csproj` — SDK 风格类库工程（`net48` + `LangVersion 7.3` + `Microsoft.NETFramework.ReferenceAssemblies` `PrivateAssets="All"`，仅引用 `System.Runtime.Serialization` 与 `System.Xml`，零第三方运行期依赖、零 UI 依赖）
- `src/SlideKeeper.Core.Tests/SlideKeeper.Core.Tests.csproj` — SDK 风格控制台测试工程（`net48` + `LangVersion 7.3` + `Microsoft.NETFramework.ReferenceAssemblies` `PrivateAssets="All"`）
- `src/SlideKeeper.Core.Tests/App.config` — 指定 `.NET Framework 4.8` 运行时配置
- `src/SlideKeeper.Core/Properties/AssemblyInfo.cs` — 程序集元数据与 `[assembly: InternalsVisibleTo("SlideKeeper.Core.Tests")]`
- `src/SlideKeeper.Core.Tests/Properties/AssemblyInfo.cs` — 测试工程程序集元数据

### 核心库 `SlideKeeper.Core`
- `src/SlideKeeper.Core/Models/AppConfig.cs` — 主配置模型（保留 `QqWatchPaths` 兼容，新增阶段2预留字段 `WatchPaths: List<WatchPathEntry>`）
- `src/SlideKeeper.Core/Models/WatchPathEntry.cs` — 目录监听配置项模型（`Path`、`IncludeSubdirectories`，供阶段2 `FileSystemWatcher` 消费）
- `src/SlideKeeper.Core/Models/SubjectRule.cs` — 学科规则模型
- `src/SlideKeeper.Core/Models/RulesConfig.cs` — 分类规则与答案关键词配置模型
- `src/SlideKeeper.Core/Models/ScheduleSlot.cs` — 课程时间槽模型（`DayOfWeek` 固定 `1=周一..7=周日`）
- `src/SlideKeeper.Core/Models/SlideItem.cs` — 课件元数据模型
- `src/SlideKeeper.Core/ConfigManager.cs` — `config.json` / `rules.json` / `schedule.csv` 原子读写、损坏 `.bad` 备份回落、以及 `WatchPaths` 为空时由 `QqWatchPaths` 合成逻辑
- `src/SlideKeeper.Core/ClassifierEngine.cs` — 关键词优先分类、B3 时间钳制与双时间选择、B2 显式星期映射与 `[Start-15min, End)` 课表匹配、答案识别、目标路径拼接与 `<= 240` 字符安全截断
- `src/SlideKeeper.Core/FileSafetyHelper.cs` — 稳定性检测（`IsFileStable` / `WaitStable`）、独占锁检测（`IsFileLocked`）、同卷原子移动与跨卷 `.{Guid:N}.part` 64KB 流式拷贝 + `Flush(true)` 落盘 + 长度校验、`CleanupStaleParts`、`ResolveUniqueDestination`
- `src/SlideKeeper.Core/ShellLinkParser.cs` — 纯托管 MS-SHLLINK 二进制解析（`LocalBasePath(+Unicode)` 拼接 `CommonPathSuffix(+Unicode)`、`StringData` 字符/字节区分、`EnvironmentVariableDataBlock` `0xA0000001` 回退及损坏保护）
- `src/SlideKeeper.Core/QqPathDiscovery.cs` — 老版 QQ `FileRecv` 与 QQNT `nt_qq\nt_data\File\Recv` 探测与去重

### 测试工程 `SlideKeeper.Core.Tests`
- `src/SlideKeeper.Core.Tests/TestAssert.cs` — 轻量自研断言统计器，逐项输出 `[PASS]` / `[FAIL]`
- `src/SlideKeeper.Core.Tests/Program.cs` — 覆盖派工单全部 8 组测试及补遗验收项（退出码 `0` 全通过，非 `0` 有失败）

---

## 2. 关键取舍与实现说明

1. **`AssemblyInfo.cs` 冲突处理取舍**：
   - 在两个 `.csproj` 中保留原有的 `Properties/AssemblyInfo.cs`，并显式配置 `<GenerateAssemblyInfo>false</GenerateAssemblyInfo>`，避免 SDK 自动生成重复程序集特性导致 CS0579 编译冲突，同时保留 `InternalsVisibleTo("SlideKeeper.Core.Tests")` 与既有 `Guid`/`ComVisible` 元数据。
2. **`.lnk` ANSI 编码在英文系统 CI 与中文教室机间的兼容**：
   - 在中文 Windows 下 `Encoding.Default` 即为 GBK（代码页 936），直接用于解码老式无 Unicode 字段的 `.lnk`；
   - 在英文系统 CI（如 GitHub Actions `windows-latest`，`Encoding.Default` 为 1252）下遇到含高字节（`>= 0x80`）的 ANSI 字符串时，先以严格 GBK 解码器（`ExceptionFallback`）尝试按 936 解码，非法 GBK 序列再退回 `Encoding.Default`，既满足中文机运行规范，也保障测试向量第 5 组在英文 CI Runner 上稳定通过。
3. **跨卷 `.part` 流程与单盘符测试**：
   - 公开入口 `FileSafetyHelper.SafeMove` 用 `Path.GetPathRoot`（`OrdinalIgnoreCase`）判定同卷，同卷直接 `File.Move`，跨卷走 `SafeMoveCrossVolume`（64KB 缓冲 + `FileStream.Flush(true)` + 长度校验 + 原子改名 + 删源）；
   - 通过 `InternalsVisibleTo` 向测试工程暴露 `SafeMoveCrossVolume`，使单盘符环境也可完整验证 `.part` 落盘与失败清理逻辑；同时当目标路径接近 240 字符时自动截短 `.part` 临时前缀以避免 `+ .{32hex}.part` 超过 260 字符限制。
4. **`AppConfig.WatchPaths` 合成时机与阶段 2 预留**：
   - `AppConfig` 构造函数与 `[OnDeserializing]` 将 `WatchPaths` 初始化为空集合，使反序列化旧配置（缺省 `WatchPaths` 或 `WatchPaths: []`）后由 `ConfigManager.SynthesizeWatchPathsIfEmpty` 根据 `QqWatchPaths` 合成（`"auto"` 与含 `nt_qq` 路径段设为 `IncludeSubdirectories=true`，其余手动路径为 `false`）；
   - 阶段 2 将直接消费 `AppConfig.WatchPaths` 构建 `FileSystemWatcher`（对 `IncludeSubdirectories=true` 路径开启子目录监听、缓冲提升至 `32768` 字节，并挂载 `FileSystemWatcher.Error` 事件实现断线重连与顶层轻量补扫）。
5. **红线自检**：
   - 全仓库阶段 1 代码禁止 `File.ReadAllBytes`（`.lnk` 解析与测试校验均采用流式分块读取），禁止 C# 8+ 语法（无 `using var`、无 `string?`、无 switch 表达式、无切片语法），配置文件模型均采用 `List<T>` 而非 `Dictionary`。

---

## 3. 如何编译与运行测试

> 注：当前开发容器为 Linux 环境，未安装 `dotnet` / `msbuild` / `.NET Framework 4.8`，阶段 1 真实编译与测试运行需在 Windows 环境或 GitHub Actions `windows-latest` 中完成。

### 方式一：命令行（.NET SDK / GitHub Actions `windows-latest`）
```powershell
cd src
dotnet restore SlideKeeper.sln
dotnet build SlideKeeper.sln -c Release --no-restore
dotnet run --project SlideKeeper.Core.Tests\SlideKeeper.Core.Tests.csproj -c Release --no-build
```

### 方式二：命令行（Visual Studio Developer Command Prompt / MSBuild）
```powershell
cd src
msbuild SlideKeeper.sln /t:Restore /p:Configuration=Release
msbuild SlideKeeper.sln /p:Configuration=Release
SlideKeeper.Core.Tests\bin\Release\net48\SlideKeeper.Core.Tests.exe
```

### 方式三：Visual Studio 2019 / 2022 IDE
1. 打开 `src/SlideKeeper.sln`；
2. 右键解决方案资源管理器中的 `SlideKeeper.Core.Tests` → **设为启动项目**；
3. 按 `F5`（或 `Ctrl+F5`）编译运行，检查控制台输出 `[PASS]`/`[FAIL]` 明细及返回码 `0`。
