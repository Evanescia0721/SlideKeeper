# SlideKeeper 阶段 8 交付说明（主体 + 补丁合并版，v1.4）

## 1. 接手盘点与前期遗留修复说明

本次为阶段 8 第三次派发。接手时针对源码树对照 `docs/DISPATCH_STAGE8.md` 逐项核查并完成如下修复与收尾：

1. **修复重复定义编译错误（CS0111）**：`src/SlideKeeper.Core.Tests/Program.cs` 中 `Test10_Stage8ClassificationAndRulesMigration` 被连续重复定义了 3 份完全相同的实现，导致编译报 2 个 `CS0111` 错误；已清理重复副本，仅在 `Test09_Stage5ConfigAndShortcutHelper` 之后保留 1 份。
2. **修复外置字体后的 GDI 渲染兼容与 Viewer 测试失配**：
   - `SlideKeeper.Viewer` 界面文本全部使用 GDI `TextRenderer.DrawText` 与 `Label` 渲染，Windows 下仅调用 `PrivateFontCollection.AddFontFile` 只对 GDI+ 生效。已在 `src/SlideKeeper.Viewer/FontManager.cs` 补充 Windows 平台 `gdi32.dll!AddFontResourceEx(..., FR_PRIVATE, IntPtr.Zero)`（回退失败时调用 `RemoveFontResourceEx` 清理），确保 GDI 与 GDI+ 均可正常命中外置普惠体。
   - `src/SlideKeeper.Viewer.Tests/Program.cs` 中 `Test08` 仍残留旧版「校验 3 个 `.ttf` 作为 `EmbeddedResource` 嵌入」断言（外置后必然失败），且尚未覆盖 `FontFamilyResolver` 新增的外置路径拼装与容错映射纯函数；已替换为「校验程序集内无任何 `.ttf` 嵌入资源」并新增 21 项纯函数断言。
   - `src/SlideKeeper.Viewer.Tests/Program.cs` 中 `Test09` 仍残留 `"待分类"` 字面量，已改为 `ClassifierEngine.UnclassifiedSubject`；`Test11` 仍校验旧资源名 `SlideKeeper.Viewer.app.ico`，已改为校验合并工程嵌入逻辑名 `SlideKeeper.App.app.ico`。
3. **补齐版本升档与打包交付**：将 Core / Agent / Viewer / App 四处 `AssemblyInfo.cs`、`App`/`Viewer` 两处 `app.manifest`、`release/SlideKeeper/version.txt` 与 `release/SlideKeeper/安装说明.txt` 统一升至 `1.4` / `1.4.0.0`，生成含 `fonts/` 子目录的完整安装包并完成主体与补丁合并记录。

---

## 2. 阶段 8 主体改动清单

- **规则模型与版本迁移**：
  - `src/SlideKeeper.Core/Models/RulesConfig.cs`：新增 `LatestVersion = 2` 常量与 `[DataMember(Order = 3)] public int Version { get; set; }`（`InitDefaults()` 默认 `0`，兼容缺失 `Version` 的旧版 `rules.json`）。
  - `src/SlideKeeper.Core/ConfigManager.cs`：
    - `CreateDefaultRulesConfig()` 严格按 `docs/KEYWORDS_V2.json` 的内容与顺序内置 10 类目共 866 词，9 个传统学科沿用原有 `ColorHex`，新增「班级与综合」使用 `#607D8B`，`Version = 2`，`AnswerKeywords` 维持原 8 词不变；运行时不读取 `docs/KEYWORDS_V2.json`。
    - `LoadOrCreateRules(string rulesPath)`：加载 `rules.json` 后若 `loaded.Version < RulesConfig.LatestVersion`，先覆盖备份为同目录 `rules.json.v1.bak`，再用新默认规则原子覆盖写出 `rules.json`；`Version >= 2` 时按原逻辑加载，不备份也不触碰用户文件。
- **三级分类引擎重写**：
  - `src/SlideKeeper.Core/ClassifierEngine.cs`：
    - `UnclassifiedSubject` 由 `"待分类"` 改为 `"其他-未归类"`（避免 Windows 路径分隔符 `/` 破坏 `学科\yyyy-MM` 两层目录结构）。
    - 移除所有按课表猜科目的调用（保留 `ClassifierEngine(RulesConfig, List<ScheduleSlot>)` 构造签名及 `ConfigManager` 课表解析/模板代码以兼容现有调用方，分类不再消费课表）。
    - 新增 `PreprocessFileName` 预处理纯函数（提取不带扩展名的主名、`(...)` 与 `（...）` 非嵌套括号剥除、剥除开头连续非字母/数字/汉字字符、合并并裁剪多余空白）。
    - `Classify` 严格执行三级顺序：第一优先级显式科目锁定（九大传统学科全称出现即锁定，多学科取最靠前者） → 第二优先级词库大小写不敏感 `Contains` 匹配（首要得分：最长命中关键词长度；次要得分：命中去重词数；并列按词库类目顺序取先者） → 第三优先级兜底 `"其他-未归类"`。
- **字库外置与工程清理**：
  - `src/SlideKeeper.App/SlideKeeper.App.csproj`：移除 3 个 TTF `EmbeddedResource`，仅保留 `SlideKeeper.App.app.ico`。
  - `src/SlideKeeper.Viewer/FontFamilyResolver.cs` 与 `src/SlideKeeper.Viewer/FontManager.cs`：新增纯函数 `ResolveFontsDirectory`、`ResolveFontFilePaths` 与 `ResolveExternalFamilyMapping`；`FontManager` 保持对外静态 API（`IsUsingFallback`、`Initialize`、`CreateFont`）不变，改为从 `AppDomain.CurrentDomain.BaseDirectory\fonts` 逐个通过 `PrivateFontCollection.AddFontFile` + Windows `AddFontResourceEx(FR_PRIVATE)` 加载 3 个普惠体 TTF，缺失单个文件跳过并由已加载字重补位，全部缺失或加载失败时回退 `Microsoft YaHei UI`。
  - `src/SlideKeeper.sln` 与 `src/SlideKeeper.Viewer/`：从解决方案移除独立 `SlideKeeper.Viewer` 工程并删除 `src/SlideKeeper.Viewer/SlideKeeper.Viewer.csproj`；`src/SlideKeeper.Viewer/*.cs` 源码全部保留原地供 `SlideKeeper.App` 与 `SlideKeeper.Viewer.Tests` 链接编译。
  - `src/SlideKeeper.Viewer.Tests/SlideKeeper.Viewer.Tests.csproj`：改为直接引用 `SlideKeeper.Core.csproj` 并链接 `..\SlideKeeper.Viewer\**\*.cs`（排除 `Program.cs`、`Properties\AssemblyInfo.cs`、`obj\**`、`bin\**`）与 `..\SlideKeeper.App\StartupOptions.cs`，同时嵌入 `SlideKeeper.App.app.ico`。
- **版本标注统一升级至 `1.4` / `1.4.0.0`**：
  - `src/SlideKeeper.Core/Properties/AssemblyInfo.cs`、`src/SlideKeeper.Agent/Properties/AssemblyInfo.cs`、`src/SlideKeeper.Viewer/Properties/AssemblyInfo.cs`、`src/SlideKeeper.App/Properties/AssemblyInfo.cs`、`src/SlideKeeper.App/app.manifest`、`src/SlideKeeper.Viewer/app.manifest`、`release/SlideKeeper/version.txt`、`release/SlideKeeper/安装说明.txt`。
  - `src/SlideKeeper.Viewer/ReclassifyDialog.cs` 文件头注释保留历史说明「（原名待分类）」，运行时全部走 `ClassifierEngine.UnclassifiedSubject`。

---

## 3. V2 词库类目与词数统计

唯一数据源：`docs/KEYWORDS_V2.json`（已完整落盘至 `ConfigManager.CreateDefaultRulesConfig()`，共 **10** 个类目、**866** 个关键词）：

| 顺序 | 类目名称 | `ColorHex` | 关键词数 |
|---:|---|---|---:|
| 1 | 语文 | `#FB8C00` | 123 |
| 2 | 数学 | `#E53935` | 70 |
| 3 | 英语 | `#1E88E5` | 56 |
| 4 | 物理 | `#8E24AA` | 101 |
| 5 | 化学 | `#00897B` | 72 |
| 6 | 生物 | `#43A047` | 93 |
| 7 | 历史 | `#6D4C41` | 103 |
| 8 | 地理 | `#00ACC1` | 77 |
| 9 | 政治 | `#D81B60` | 158 |
| 10 | 班级与综合 | `#607D8B` | 13 |
| **合计** | **10 类** | — | **866** |

---

## 4. 分类新旧行为对照与课表用例改写清单

### 4.1 分类新旧行为对照

| 维度 | v1.3 旧行为 | v1.4 新行为 |
|---|---|---|
| 默认词库 | 9 科旧词表，无版本号 | V2 10 类目 866 词（含「班级与综合」），`Version = 2`；旧 `rules.json` 备份 `.v1.bak` 后自动升级 |
| 预处理 | 无括号/符号前缀剥除，直接对文件名匹配 | 先去扩展名，剥除半角 `(...)` 与全角 `（...）` 片段，剥除开头连续非字母/数字/汉字字符，合并多余空白（原文件名不改） |
| 第一优先级 | 仅按词库顺序简单命中 | **显式科目锁定**：匹配文本含九大传统学科全称之一即锁定，多个时取位置最靠前者（如 `数学阅读理解` → `数学`、`思想政治` → `政治`） |
| 第二优先级 | 按类目顺序首个命中的关键词即返回 | **最优关键词匹配**：大小写不敏感 `Contains`，按「最长命中关键词长度 > 去重命中个数 > 词库类目顺序」裁决；「班级与综合」为正式类目 |
| 第三优先级 | 无命中时调用 `ClassifyBySchedule` 按课表 `[Start-15min, End)` 猜科目 | **彻底取消按课表猜科目**，直接落入未归类 |
| 未归类目录名 | `"待分类"` | `"其他-未归类"`（历史已存在的 `待分类` 文件夹不做自动迁移，保持原样） |

### 4.2 课表用例改写清单（`SlideKeeper.Core.Tests` `Test02_ScheduleAndFileTimeRules`）

原 `Test02_ScheduleAndFileTimeRules` 中共有 **6** 条断言原本验证「无特征文件名 `课件1.pptx` 按课表时间窗猜科目」，阶段 8 全部改写为断言落入 `ClassifierEngine.UnclassifiedSubject`（`"其他-未归类"`）（另 2 条原有时间边界反例 `monday0729` 与 `invalid1998Monday` 本身即断言未归类，仅同步使用新常量值）：

1. `课件1.pptx`（周一 `07:35`，处于 `07:45~08:25` 语文课前 15 分钟缓冲内）：原断言 `"语文"` → 改写为 `"其他-未归类"`。
2. `课件1.pptx`（周一 `07:30`，课表缓冲左边界）：原断言 `"语文"` → 改写为 `"其他-未归类"`。
3. `课件1.pptx`（周一 `08:20`，多节缓冲重叠）：原断言 `"数学"` → 改写为 `"其他-未归类"`。
4. `课件1.pptx`（周一 `08:25`，半开区间边界切换至第二节）：原断言 `"数学"` → 改写为 `"其他-未归类"`。
5. `课件1.pptx`（周日 `18:50`，周日映射 `DayOfWeek = 7` 物理课缓冲内）：原断言 `"物理"` → 改写为 `"其他-未归类"`。
6. `课件1.pptx`（未来时间周一 `15:00`，按 `now = 07:40` 钳制后原本命中语文课）：原断言 `"语文"` → 改写为 `"其他-未归类"`。

同时 `Test01` 中原 `PYTHON算法导论.pptx`（阶段 3 已由 `信息技术` 改入 `待分类`）现同步通过常量断言落入 `"其他-未归类"`；新增 `Test10_Stage8ClassificationAndRulesMigration` 覆盖派工单全部 15+ 条必测样例、得分排序规则及 `rules.json` 迁移（缺失 Version / Version=1 备份覆盖、Version=2 不触碰）。

---

## 5. `SlideKeeper.Viewer.Tests` 处理方式与阶段 8 主体基线测试结果

- **工程链接方式**：阶段 8 已移除 `SlideKeeper.Viewer.csproj`，`SlideKeeper.Viewer.Tests.csproj` 采用与 `SlideKeeper.App.csproj` 相同的源码链接方式——通过 `<Compile Include="..\SlideKeeper.Viewer\**\*.cs" Exclude="..\SlideKeeper.Viewer\Program.cs;..\SlideKeeper.Viewer\Properties\AssemblyInfo.cs;..\SlideKeeper.Viewer\obj\**;..\SlideKeeper.Viewer\bin\**" />` 直接编译 Viewer 源码，并链接 `..\SlideKeeper.App\StartupOptions.cs`、引用 `SlideKeeper.Core.csproj`、嵌入 `SlideKeeper.App.app.ico`。
- **阶段 8 主体完成时实测基线（补丁叠加前）**：
  - `dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental`：`0 Warning(s), 0 Error(s)`
  - `SlideKeeper.Core.Tests`：`PASS=179, FAIL=0`（v1.3 `121` → `+58`）
  - `SlideKeeper.Agent.Tests`：`PASS=146, FAIL=0`（持平 v1.3 `146`）
  - `SlideKeeper.Viewer.Tests`：`PASS=205, FAIL=0`（v1.3 `187` → `+18` 净增：移除 3 条旧内嵌 TTF 断言，新增 21 条外置字体路径/非嵌入/容错映射断言）
  - 主体构建产物 `SlideKeeper.exe`：`243,200` 字节（较 v1.3 的 `25,576,448` 字节缩减 99.05%）。

---

## 6. 补丁：`docs/DISPATCH_STAGE8_PATCH.md` 合并实施记录

在阶段 8 主体全绿通过后，继续合入补丁需求并统一打包为唯一最终版 `v1.4`：

### 6.1 新增扩展名清单（共 17 项）

- **代码改动**：`src/SlideKeeper.Core/Models/AppConfig.cs` 定义唯一名单常量 `DefaultAllowedExtensions` 并由 `ApplyDefaults()` 使用：
  - 原有 10 项（顺序不变）：`.ppt`、`.pptx`、`.pps`、`.ppsx`、`.pdf`、`.doc`、`.docx`、`.hht`、`.hhtx`、`.enb`
  - 本次新增 7 项（追加末尾）：`.enbx`（希沃白板 5）、`.dps`（WPS 演示）、`.wps`（WPS 文字）、`.iwb`（通用白板）、`.notebook`（SMART）、`.flipchart`、`.flp`（Promethean）
  - 完整 17 项顺序：`.ppt .pptx .pps .ppsx .pdf .doc .docx .hht .hhtx .enb .enbx .dps .wps .iwb .notebook .flipchart .flp`

### 6.2 旧 `config.json` 扩展名自动补齐合并逻辑

- 在 `src/SlideKeeper.Core/ConfigManager.cs` 新增 `MergeMissingAllowedExtensions(AppConfig)` 并在 `LoadOrCreateDefaults` 加载与合成 `WatchPaths` 后执行：
  1. 先对已有 `AllowedExtensions` 逐项执行 `Trim().ToLowerInvariant()`（缺失前导 `.` 时补 `.`），并以 `StringComparer.OrdinalIgnoreCase` 去重保留顺序，保证用户自加扩展名（如 `.xyz`）不丢失、大小写混写（如 `.DOCX`）不重复且统一小写存储。
  2. 再遍历 `AppConfig.DefaultAllowedExtensions`（17 项），凡当前名单缺失的默认扩展名一律按顺序追加至末尾（只增不删，用户误删过的默认项一并补回），并记录入 `addedExtensions`。
  3. 仅当 `addedExtensions.Count > 0`（确实发生补齐）时，调用 `TrySaveJsonAtomic` 按原缩进 JSON 格式回存 `config.json`，并输出一行 `Trace.TraceInformation` 日志记录补入的扩展名清单；全新安装（无 `config.json`）仍直接走 `ApplyDefaults()`，名单已完整时不改动文件也不写盘。

### 6.3 Viewer 格式标签与打开方式适配

- `src/SlideKeeper.Viewer/SlideDisplayHelper.cs` 更新 `ResolveFileTypeLabel`：
  - `.enb` / `.enbx` → `"希沃"`
  - `.hht` / `.hhtx` → `"鸿合"`
  - `.dps` → `"WPS演示"`
  - `.wps` → `"WPS文字"`
  - `.iwb` / `.notebook` / `.flipchart` / `.flp` → `"白板"`
  - 已有 `.ppt`/`.pptx`/`.pps`/`.ppsx`（`"PPT"`）、`.pdf`（`"PDF"`）、`.doc`/`.docx`（`"DOC"`）、`.xls`/`.xlsx`（`"XLS"`）及未知格式兜底逻辑保持不变。
- `src/SlideKeeper.Viewer/SlideLauncher.cs` 保持不变：上述新扩展名及 `.hht`/`.hhtx`/`.enb`/`.doc`/`.docx`/`.pdf` 均走 `LaunchMethod.ShellOpen`（`Process.Start` `UseShellExecute = true` 交由系统关联程序打开），不做任何格式解析。

### 6.4 补丁测试增量与最终全量测试结果

- **全量编译命令**：`/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental`
  - 结果：全部 6 个工程编译通过，**`0 Warning(s), 0 Error(s)`**。
- **Mono 单元测试实测（Linux `Mono 6.8.0.105`）**：
  - `SlideKeeper.Core.Tests`：**`PASS=229, FAIL=0`**（主体 `179` → 补丁后 `229`，净增 `50` 项：新增 `Test11_Stage8PatchAllowedExtensionsAutoMerge`，校验 17 项默认顺序、旧 `[.ppt,.pptx,.pdf]` 自动补齐到 17 项并缩进回存且写 Trace 日志、完整名单不回存、` .xyz` 自定义保留、`.DOCX` 大小写去重并统一小写落盘）。
  - `SlideKeeper.Agent.Tests`：**`PASS=163, FAIL=0`**（主体 `146` → 补丁后 `163`，净增 `17` 项：新增 `Test09_Stage8PatchWhiteboardExtensionsAndClassification`，校验 `.enbx`/`.dps`/`.wps`/`.iwb`/`.notebook`/`.flipchart`/`.flp`/`.docx` 过滤、`~$` 忽略、`数学.docx -> 数学`、`细胞呼吸.enbx -> 生物` 新分类联动，以及加载旧 `config.json` 自动补齐后 `SerialMoveQueue` 端到端搬运归档）。
  - `SlideKeeper.Viewer.Tests`：**`PASS=222, FAIL=0`**（主体 `205` → 补丁后 `222`，净增 `17` 项：`Test05` 新增 7 种格式 `ShellOpen` 决策断言、`Test07` 新增 `.enbx`/`.enb`/`.hht`/`.hhtx`/`.dps`/`.wps`/`.iwb`/`.notebook`/`.flipchart`/`.flp` 格式标签映射断言）。

---

## 7. v1.4 最终打包清单、exe 字节数与 SHA256

`release/SlideKeeper/` 打包目录结构（无 `.pdb`、无测试产物）：

| 包内相对路径 | 大小 (Bytes) | SHA256 |
|---|---:|---|
| `SlideKeeper/SlideKeeper.Core.dll` | 61,440 | `590133677200f84935243e500826b3e400b42aa6cb61ce8785b9d6223ee9335d` |
| `SlideKeeper/SlideKeeper.exe` | 243,712 | `84aefff220fb354e3f7bce9c0bf3f086cceef72f4cd7bfbed815cf6fb4c1402f` |
| `SlideKeeper/SlideKeeper.exe.config` | 169 | `d3ac458f80301bf7e6b9428a5a479317a613e0145a23d98315a3a3906ba9436a` |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-55-Regular.ttf` | 8,532,824 | `be33bc8d45ced30fa5c542f6f056565baf85003d4e079522110d76016f8a04e2` |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-65-Medium.ttf` | 8,429,388 | `d92b378a2d08ac1e5c2b87d03b9939fdfae93d3c336b6a13ac4e00ce44f6db9e` |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-85-Bold.ttf` | 8,371,268 | `d50f483fd8d9f95f9edbecdc199aee5fa9ddc5db8027f0d80334c3f502af61c8` |
| `SlideKeeper/version.txt` | 1,390 | `b8922a8b09a2dc8e5f78cb4335c320fb9fde6973ff90e1f545c47d0d64ec5190` |
| `SlideKeeper/安装说明.txt` | 8,610 | `f4ffe1882d8d029a8450109f733aeb98e2d7cf19db65503e849848a7b63bed86` |

- **`SlideKeeper.exe` 体积变化**：由 v1.3 的 `25,576,448` 字节降至 v1.4 的 **`243,712` 字节**（剥离 3 份内置 TTF 后净减 `25,332,736` 字节）。
- **最终安装包**：`release/SlideKeeper-完整安装包.zip`
  - 大小：**`17,220,511` 字节**
  - SHA256：**`02653dabe71ad89317d3d8ef9394e179899aad79bdbd561325846b55a4125964`**（中文条目 `SlideKeeper/安装说明.txt` 已启用 UTF-8 标志 `0x800`）。

---

## 8. 环境限制声明与 Windows 真机待验清单

- **环境声明**：本机为 Linux 容器环境，编译采用 `/home/hatch/workspace/tools/dotnet/dotnet`（Release），单元测试运行于 `Mono 6.8.0.105`，**未在本机运行 Windows GUI 程序 `SlideKeeper.exe`**。
- **建议 Windows 真机验收项**：
  1. 解压 `SlideKeeper-完整安装包.zip` 后保持 `fonts/` 与 `SlideKeeper.exe` 同级目录运行，验证全界面文字（含 `TextRenderer` 与 `Label` 控件）正常渲染阿里巴巴普惠体 3.0；将 `fonts/` 临时改名后重启，验证自动回退「微软雅黑」且不崩溃、`viewer.log` 正常记录。
  2. 使用含旧版 `rules.json`（无 `Version` 或 `Version=1`）及仅含旧扩展名的 `config.json` 目录启动，验证自动生成 `rules.json.v1.bak` 并升级 `rules.json` 至 `Version=2`，同时 `config.json` 自动补齐 17 项扩展名并回存。
  3. 测试 `.enbx`、`.dps`、`.wps`、`.iwb` 等文件自动收集与列表格式徽章（「希沃」「鸿合」「WPS演示」「WPS文字」「白板」）显示，并验证历史 `待分类` 文件夹不被改动、新未命中课件归入 `其他-未归类`。
