# SlideKeeper v1.6.0 交付说明（全量版 A→B→C→D）

## 1. 断点续作说明与每部分完成状态

本次交付是在运行环境重启中断（上一轮进行至 **Part A 收尾/测试验证阶段**）后的**断点续作**：

1. **环境恢复与断点盘点（已完成）**：
   - 在容器内恢复安装 `Mono 6.8.0.105` 及 WinForms / Serialization / Compression 运行时组件，确认 `dotnet build src/SlideKeeper.sln -c Release` 在未修改前即以 **0 Warning(s), 0 Error(s)** 通过。
   - 核对并复跑上一轮遗留的 **Part A** 实现（`LibraryIndex`、`LibraryIndexManager`、`VirtualSlideListPanel`、`VirtualListLayoutHelper`、`ClassifierEngine` 首字分桶、`FileSafetyHelper`/`FileCopyHelper` 1MB 缓冲及 `SerialMoveQueue` 同步写索引）：基线+Part A 三套回归一次通过（`Core 406` / `Agent 360` / `Viewer 469`，全部 `FAIL=0`）。

| 模块分部 | 核心内容 | 完成状态 | 实测结果 |
|---|---|---|---|
| **Part A（速度）** | `_Config/library-index.json` 缓存与后台核对、取消 `300` 行上限与 `VirtualSlideListPanel` 虚拟化、`200ms` 搜索防抖、分类词典首字索引、1MB + `SequentialScan` 缓冲 | **已完成（延续并复核）** | 全套回归通过 |
| **Part B（易用）** | 桌面 24h 自动收走首次托盘气泡 (`DesktopSweepNotified`)、QQ 监听自归档防循环、「今日新增」优先按 `ArchivedAt`、`LibraryWatcher` 实时监听与防抖/防循环、「多选」+ 批量改科/批量放映及窄屏双行布局 | **已完成** | `Core 412` / `Agent 379` / `Viewer 513` → 全过 |
| **Part C（安全与准确）** | `DriveSweepConfirmed` 默认 `false` 首次全盘预览+弹窗确认（`_Config/drive-sweep-preview.json`）、最近 200 条操作日志与设置页安全撤销（`_Config/operation-log.json`）、前 256KB 正文兜底分类（`SlideContentExtractor`）、快速文件指纹去重与同名同大小 `_2` 防覆盖（`FileFingerprintHelper`） | **已完成** | 并入终版全过 |
| **Part D（可切换双皮肤）** | 默认「蓝绿 (`Teal`, v1.5.2)」与「暖纸课堂 (`WarmPaper`, v1.5.3)」全量双皮肤切换、`AppConfig.SkinTheme`（旧配置升级补齐 `"Teal"`）、`SettingsDialog` 唯一切换入口、只重建 `MainForm` 保留 `MainFormViewState` 而不断开 `AgentServiceHost` | **已完成** | 终版三套全过 (`460 / 403 / 577`) |

---

## 2. 本次各部分主要改动清单

### Part A（速度，断点核对与保留）
- `src/SlideKeeper.Core/Models/LibraryIndex.cs`、`src/SlideKeeper.Core/LibraryIndexManager.cs`：维护 `<LibraryRoot>/_Config/library-index.json`（含 `RelativePath`、`Subject`、`SizeBytes`、`FileModifiedAt`、`ArchivedAt`、`IsAnswer`），支持 `TryLoadSlideItems`、`ReconcileAndSave`、`UpsertFile`、`MoveOrMergeFile`、`RemoveFile`；新增 `FindCandidatePathsBySize(libraryRoot, sizeBytes)`（索引缺失或损坏返回 `null` 以退回磁盘扫描）供 Part C 指纹查重复用。
- `src/SlideKeeper.Viewer/VirtualSlideListPanel.cs`、`VirtualListLayoutHelper.cs`：视口控件复用 + 取消 `MaxRenderedRows (300)` 与溢出页脚 + `200ms` 搜索防抖。
- `src/SlideKeeper.Core/ClassifierEngine.cs`：保留 `_firstCharBuckets` 关键词首字索引并新增 `ClassifyWithContentFallback(string filePath)`。
- `src/SlideKeeper.Core/FileSafetyHelper.cs`、`src/SlideKeeper.Agent/FileCopyHelper.cs`：`1MB` (`1048576`) 拷贝缓冲 + `FileOptions.SequentialScan`。

### Part B（易用）
- `src/SlideKeeper.Core/Models/AppConfig.cs`、`ConfigManager.cs`：新增 `DesktopSweepNotified`（`DataMember(Order = 15)`，默认 `false`）及 `MergeMissingDesktopSweepNotifiedDefault`。
- `src/SlideKeeper.Agent/DesktopSweeper.cs`、`UserFolderSweeper.cs`、`AgentServiceHost.cs`、`TrayApplicationContext.cs`、`src/SlideKeeper.App/UnifiedApplicationContext.cs`：仅当定时 24h / `UserFolderSweeper` 因超 24h 规则自动收走桌面课件时触发一次 `NotifyIcon.ShowBalloonTip`（文案 `"桌面上的课件已自动收进课件库"`）并持久化 `DesktopSweepNotified=true`；手动立即整理不弹气泡。
- `src/SlideKeeper.Agent/QqFolderWatcher.cs`：`RecordCandidateForDebounce` 忽略位于 `LibraryRoot` 子树下的事件防止自归档死循环。
- `src/SlideKeeper.Viewer/SlideQueryHelper.cs`、`LibraryWatcher.cs`：`IsTodayNew` 及 `todayNewOnly` 筛选优先按 `SlideItem.ArchivedAt`（不可用时回退 `FileTime`）；`LibraryWatcher` 实现 `1s` 防抖 / `3s` 合并上限 / `2.5s` 自写路径抑制 / 错重连。
- `src/SlideKeeper.Viewer/FilterStripPanel.cs`、`SlideRow.cs`、`BatchActionBarPanel.cs`、`ReclassifyHelper.cs`、`SlideLauncher.cs`、`MainForm.cs`：实现「多选」按钮、左侧 `>= 48px` 勾选触控区、底部批量操作栏（`已选 N 份` / `批量改科` / `批量放映` / `取消多选`）与窄屏两行自适应。

### Part C（安全与准确）
- **全盘首扫预览与手工确认**：
  - `AppConfig.DriveSweepConfirmed`（`DataMember(Order = 16)`，默认 `false`；旧配置缺字段自动补 `false`）。
  - `src/SlideKeeper.Core/Models/DriveSweepPreview.cs`、`src/SlideKeeper.Core/DriveSweepPreviewManager.cs`：`DriveSweepConfirmed == false` 时 `DriveSweeper` 与 `SweepPathHelper` 仍严格执行仅按文件名的分类护栏，但不调用 `EnqueueMove`，只将命中项写入 `<LibraryRoot>/_Config/drive-sweep-preview.json` 并触发 `AgentServiceHost.DriveSweepPreviewGenerated`。
  - `src/SlideKeeper.Viewer/DriveSweepBannerPanel.cs`、`DriveSweepPreviewDialog.cs`、`MainForm.cs`：`MainForm` 顶部展示 `"全盘扫描找到 N 份课件待确认"` + `查看并确认` 按钮；点击「暂不」不搬运任何文件、保持 `DriveSweepConfirmed=false` 并隐藏本次提示；点击「确认搬运」仅对仍存在且 `SizeBytes` 未变的文件执行搬运（缺失/大小变更跳过并记日志），更新索引与操作日志、清空预览并持久化 `DriveSweepConfirmed=true`。
- **最近 200 条操作日志与安全撤销**：
  - `src/SlideKeeper.Core/Models/OperationLog.cs`、`src/SlideKeeper.Core/OperationLogManager.cs`：记录 `Move` 到 `<LibraryRoot>/_Config/operation-log.json`（滚动上限 `200` 条）。
  - `src/SlideKeeper.Viewer/SettingsDialog.cs`、`MainForm.cs`：新增「撤销最近归档」按钮，校验目标存在且原路径未被占用（若原路径已有文件存在则明确拒绝覆盖返回 `SourceOccupied`），移回原位、移除索引记录并弹出日志条目。
- **正文兜底分类（仅兜底，不越界）**：
  - `src/SlideKeeper.Core/SlideContentExtractor.cs`：严格限读取单文件 `<= 256KB`、`<= 500` 字、超时 `~500ms`，安全提取 `.pptx`/`.ppsx`（`ppt/slides/slide1..5.xml`）、`.docx`（`word/document.xml`）、`.pdf`（原文文本与 `/FlateDecode` 流），`XmlReader` 禁用 DTD（`DtdProcessing.Prohibit`、`XmlResolver = null`），损坏/加密/超时静默返回空串。
  - `ClassifierEngine.ClassifyWithContentFallback` 仅在 `ClassifyByFileName` 返回 `"其他-未归类"` 时读取正文关键词，确保文件名显式前缀与关键词永远优先；`DriveSweeper` 护栏继续严格仅调用 `ClassifyByFileName`。
- **文件指纹识别与去重防覆盖**：
  - `src/SlideKeeper.Core/FileFingerprintHelper.cs`、`FileSafetyHelper.cs`、`SerialMoveQueue.cs`：采用 `SHA256(head 64KB + tail 64KB + 8-byte totalSize)`；先从 `library-index.json`（缺失时降级磁盘枚举）筛同大小候选再比指纹：同内容不同名在 `Move` 模式删除重复源文件并记日志、在 `Copy` 模式跳过复制并记日志；同名同大小但不同内容走 4 参 `ResolveUniqueDestination` 生成 `_2` / `_3` 递增后缀，绝不静默覆盖或误删。

### Part D（可切换双皮肤）
- `AppConfig.SkinTheme`（`DataMember(Order = 17)`，默认 `"Teal"`，旧配置迁移补 `"Teal"`，`NormalizeSkinTheme` 仅放行 `"Teal"` / `"WarmPaper"`）。
- `src/SlideKeeper.Viewer/AppTheme.cs`、`ColorHelper.cs`、`SubjectColorPalette.cs`、`SlideDisplayHelper.cs`、`FontManager.cs`：整合 `AppTheme.Teal`（v1.5.2：蓝绿主调 `#0EA5A3` + 珊瑚橙 `#FF6B4A`、浅灰页底 `#F3F6F8`、全药丸胶囊、3px 青绿搜索框且聚焦保持 `#0EA5A3`、无衬线标题、`ShowFontScaleContainerBorder=false`）与 `AppTheme.WarmPaper`（v1.5.3：暖纸 `#F7F4EC` / 墨黑 `#1F1E1B` / 陶土橙 `#C96442`、固定圆角矩形、衬线标题）。
- `src/SlideKeeper.Viewer/SettingsDialog.cs`：在设置弹窗新增唯一「界面风格」选择行（`蓝绿` / `暖纸课堂`），切换立即写回 `config.json` 并触发 `MainForm.ThemeSwitchRequested`。
- `src/SlideKeeper.Viewer/MainFormViewState.cs`、`MainForm.cs`、`src/SlideKeeper.App/UnifiedApplicationContext.cs`：导出当前视图状态快照（学科、今日新增、时间筛选、仅看答案、搜索关键字、多选勾选及 `ScrollOffsetY`），仅关闭销毁并重建 `MainForm` 后恢复状态，全程**不重启** `AgentServiceHost`、`SerialMoveQueue`、`LibraryWatcher` 等后台服务。

---

## 3. 既有用例调整说明（透明度记录，无删减断言）

1. `Agent.Tests` `Test10_Stage9aTimestampPreservationAndBaseline`：原测试中 `oldSlide` 与 `usbHistorySlide` 均使用 `WritePatternFile(..., 90 * 1024)` 生成字节完全一致的 90KB 测试文件；v1.6 启用按内容指纹的跨文件名查重后，`CopyToLibrary` 正确识别并跳过该重复文件，故将 `usbHistorySlide` 调整为 `92 * 1024` 字节以构造真实“不同课件文件”，保留原时间戳保全断言。
2. `Agent.Tests` `Test11` 与 `Test12`：在既有直接测试全盘扫入队与分类护栏的 `AppConfig` 实例中显式置 `DriveSweepConfirmed = true`；同时在新增 `Test16` 中专测默认 `DriveSweepConfirmed = false` 的只生成预览、零 `EnqueueMove` 调用完整流程。
3. `Viewer.Tests` `Test07`、`Test15`、`Test16`：将原单皮肤硬编码常量断言适配为通过 `ThemeManager.ApplyTheme(...)` 分别核对 `WarmPaper` 与 `Teal` 双皮肤，原有 v1.5.2 / v1.5.3 全部色值、圆角与字栈断言均 1:1 保留，并新增 `Test20` 验证默认 `Teal` 与状态保持换皮逻辑。

---

## 4. 编译、版本号与验证实测结果

- **版本统一**：全部 7 处 `AssemblyInfo.cs`（Core / Agent / Viewer / App / Core.Tests / Agent.Tests / Viewer.Tests）与 2 处 `app.manifest`（App / Viewer）已升至 `1.6.0.0`；通过二进制字节检索确认全部 6 份产物内嵌 `1.6.0.0`（无 `1.5.3.0` 残留）；`release/SlideKeeper/version.txt` 已更新为 `1.6.0`（UTF-8 BOM + CRLF）。
- **Clean Release 编译**：
  ```
  /home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental
  Build succeeded.
      0 Warning(s)
      0 Error(s)
  ```
- **三套单元测试（Linux Mono 6.8.0.105 实测全绿，基线 Core 370 / Agent 348 / Viewer 436）**：
  - `SlideKeeper.Core.Tests.exe`：**`PASS=460, FAIL=0`**（较基线 +90）
  - `SlideKeeper.Agent.Tests.exe`：**`PASS=403, FAIL=0`**（较基线 +55）
  - `SlideKeeper.Viewer.Tests.exe`：**`PASS=577, FAIL=0`**（较基线 +141）
- **Xvfb WinForms 冒烟实测（Linux `xvfb-run -a mono`）**：
  - 成功创建 `MainForm`（`Teal` 默认模式展示 `DriveSweepBannerPanel`，`BannerVisible=True`）、切换 `ThemeManager.ApplyTheme("WarmPaper")` 重建 `MainForm` 并还原 `MainFormViewState`、并完整构建 `DriveSweepPreviewDialog`（`640x508`）、`ReclassifyDialog`（`684x590`）、`SettingsDialog`（`520x579`），返回 `XVFB_SMOKE_OK`（进程退出码 `0`）。（注：Mono `XplatUIX11` 仅作窗口创建与布局验证，实际触摸与 GDI+ 渲染仍需在 Windows 10 实机复核。）

---

## 5. 发布包清点（仅本地交付，未部署未上传）

- **打包路径**：`release/SlideKeeper-v1.6.0.zip`
- **压缩包大小**：`18,444,947` 字节
- **压缩包 SHA256**：`e02f8d3c29237dd2de1ba159a2b31a337d3f0267de2ac0b5abebc3a7135c5c98`
- **完整性核验**：Python `zipfile.testzip()` 无损坏条目；零 `.pdb` 文件；中文文件名带 UTF-8 `flag_bits=0x800`；精确 9 份交付文件如下：

| 包内路径 | 大小 (Bytes) | SHA256 | 说明 |
|---|---:|---|---|
| `SlideKeeper/SlideKeeper.Core.dll` | 123,392 | `c9b8c9b941286c0ec1353aaa80d81f9d9bad161d0114d8332048abebab43022c` | Release net46，`1.6.0.0` |
| `SlideKeeper/SlideKeeper.exe` | 378,880 | `2104161ba08d9c89982cb158f22b97ab592c63a059b2163195029eb55b05b253` | Release net46，`1.6.0.0` |
| `SlideKeeper/SlideKeeper.exe.config` | 169 | `c3ff3b7100f1a0d0580e3f95d0b7f628d0d5a22342b888d2c647cc2ec146f5bd` | net46 运行配置 |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-55-Regular.ttf` | 8,532,824 | `be33bc8d45ced30fa5c542f6f056565baf85003d4e079522110d76016f8a04e2` | 外置常规字体 |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-65-Medium.ttf` | 8,429,388 | `d92b378a2d08ac1e5c2b87d03b9939fdfae93d3c336b6a13ac4e00ce44f6db9e` | 外置中等字重 |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-85-Bold.ttf` | 8,371,268 | `d50f483fd8d9f95f9edbecdc199aee5fa9ddc5db8027f0d80334c3f502af61c8` | 外置粗体 |
| `SlideKeeper/version.txt` | 2,991 | `96585f0894bc7e96b0480ef7695bb5e9f6be286408cb872d43bee0c901d2e827` | `1.6.0` 说明（UTF-8 BOM + CRLF） |
| `SlideKeeper/安装说明.txt` | 8,612 | `0dca22b0375d164c8ce31bd032ff20587c7f01d3ddd36273c433767ea427777a` | 与 v1.5.3 逐字节一致 |
| `SlideKeeper/SlideKeeper-使用说明.pdf` | 1,538,371 | `429f974ab95bcc62b24c5b6cc60a12bf7d4311114fa260fe220c89eca07257f9` | 与 v1.5.3 逐字节一致 |

---

## 6. Windows 实机终验建议清单

1. **首次运行与皮肤默认外观**：解压 `SlideKeeper-v1.6.0.zip` 启动 `SlideKeeper.exe`，确认默认进入**「蓝绿 (`Teal`)」**界面（全药丸胶囊、青绿 `#0EA5A3`、无衬线标题、`#F2FAF9` 3px 搜索框聚焦不变橙），且后台 500+ 课件秒开、列表上下流畅滚动突破 300 条上限。
2. **皮肤热切换**：打开「设置」→「界面风格」切换为**「暖纸课堂」**再切回**「蓝绿」**，核对当前选中学科、时间筛选、仅看答案、搜索框内容、勾选状态及滚动位置均保持，且托盘与后台归档不中断。
3. **全盘首扫预览确认**：首次启动若非系统盘存在学科明确的课件，核对非系统盘文件未被静默搬走；主界面顶部出现「全盘扫描找到 N 份课件待确认」，点「查看并确认」核对「暂不」与「确认搬运」均符合预期；删除/改动其中一个待确认文件后点确认应安全跳过并记日志。
4. **撤销最近归档**：将测试课件归档入库后，进入「设置」点击「撤销最近归档」，确认还原回原路径且列表自动刷新消失；若在原路径预先放同名占位文件再点撤销，应拒绝覆盖并给出清晰错误提示。
5. **正文兜底与指纹去重**：拖入无特征名 `.pptx`/`.docx`/`.pdf`（首页正文含「一次函数」或「牛顿第二定律」）验证自动归数学/物理；拷贝同一课件改名后再次归档验证去重（Move 删源 / Copy 跳过），同文件名同大小但不同内容验证生成 `_2` 不覆盖。
6. **自动刷新与批量操作**：「今日新增」核对今天新入库的十天前旧课件能显示；打开库目录拖入/删除课件验证 1 秒左右自动刷新；开启「多选」批量改科、批量放映并切换 `840x600` + `大屏` 档位验证筛选条与底部批量栏自动折行不压盖。

---

## 7. 追加修复：快捷方式/自启动「换版自愈」（`docs/DISPATCH_V16_ADDENDUM_SHORTCUT.md`）

### 7.1 修复内容与根因说明
- **根因**：`AppConfig` 存于课件库 `_Config/config.json`（跨版本替换安装程序时不删除），升级后首次启动时 `FirstRunCompleted` 已为 `true`，导致 `ShortcutHelper.RunFirstRunAutomationIfNeeded` 直接跳过；桌面与启动文件夹内残留的旧版 `.lnk` 仍指向已删除的旧版 exe 路径。
- **实现改动**：
  - `src/SlideKeeper.Core/ShortcutHelper.cs`：保留 `FirstRunCompleted` 仅负责「首次创建」语义与 `WriteWindowsShortcutCom` COM 双编码写入实现不变；新增 `HealShortcutsOnStartup`（含可注入临时目录与 `writerOverride` 的 `internal` 重载，不依赖 `FirstRunCompleted`）：
    1. **开机自启**：`AutoStartEnabled == true` 时无条件复用 `TrySetAutoStart` 以当前 exe 路径重写启动文件夹 `SlideKeeper.lnk`（`--autostart`、工作目录、描述文案与 `BuildShortcutSpec` 一致）；`AutoStartEnabled == false` 时若启动项存在则删除，确保不存在。
    2. **桌面快捷方式**：仅当桌面已存在同名 `SlideKeeper.lnk` 时无条件用当前 exe 路径重写修复（无启动参数）；不存在时尊重用户手动删除，绝不主动重建。
    3. **容错**：异常与失败路径均静默捕获并仅通过 `logWarn`（生产为 `AgentLog.Warn`）记录单行告警，不弹窗、不阻断启动；同路径重写保持幂等，不产生重复文件。
  - `src/SlideKeeper.App/UnifiedApplicationContext.cs`：在 `OnAgentServicesInitialized` 中紧随 `RunFirstRunAutomationIfNeeded` 之后调用 `ShortcutHelper.HealShortcutsOnStartup(appConfig, exePath, AgentLog.Info, AgentLog.Warn)`。

### 7.2 追加测试与 Clean Release 复测结果
- **新增测试（只增不减）**：
  - `src/SlideKeeper.Core.Tests/Program.cs` 新增第 20 组 `Test20_V16AddendumShortcutSelfHeal`（`+32` 断言）：覆盖旧路径自启开重写、自启关删除、桌面存在旧 `.lnk` 重写、桌面不存在不重建、`FirstRunCompleted=true` 仍自愈、同路径字节等价与零重复文件、自启开缺失补齐及失败仅记 Warn 不抛异常。
  - `src/SlideKeeper.Agent.Tests/Program.cs` 新增第 17 组 `Test17_V16AddendumAgentInitCallbackAndSingleLineWarn`（`+8` 断言）：验证换版重启 `AgentServiceHost` 就绪回调完整透传 `FirstRunCompleted=true` / `AutoStartEnabled` 配置，且 `AgentLog.Warn` 将异常日志折成单行落盘。
- **Clean Release 编译**：
  ```
  /home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental
  Build succeeded.
      0 Warning(s)
      0 Error(s)
  ```
- **三套单元测试全量复跑（Linux Mono 6.8.0.105）**：
  - `SlideKeeper.Core.Tests.exe`：**`PASS=492, FAIL=0`**（较主单 `460` +32）
  - `SlideKeeper.Agent.Tests.exe`：**`PASS=411, FAIL=0`**（较主单 `403` +8）
  - `SlideKeeper.Viewer.Tests.exe`：**`PASS=577, FAIL=0`**（保持 `577`）

### 7.3 重新打包清点（覆盖 `release/SlideKeeper-v1.6.0.zip`，9 文件清单不变，未部署未上传）
- **打包路径**：`release/SlideKeeper-v1.6.0.zip`
- **新压缩包大小**：`18,445,658` 字节
- **新压缩包 SHA256**：`b9390654ef78261298c1ab013e425e43ec85852a289aaff049891fe4ec3e7435`
- **完整性核验**：`zipfile.testzip()` 通过；零 `.pdb`；中文文件名含 UTF-8 `flag_bits=0x800`；9 文件逐项校验如下：

| 包内路径 | 大小 (Bytes) | SHA256 | 说明 |
|---|---:|---|---|
| `SlideKeeper/SlideKeeper.Core.dll` | 124,416 | `854aff2d1fe8d146935485e7abde25814054f3634bc3329ce0ac247e129bd9f0` | Release net46，`1.6.0.0`（含自愈逻辑） |
| `SlideKeeper/SlideKeeper.exe` | 378,880 | `1a41d26fb2a1766af3bc12d6c845e6d27300f5393521f1d8c5fce1cf6748558a` | Release net46，`1.6.0.0`（含启动接入） |
| `SlideKeeper/SlideKeeper.exe.config` | 169 | `c3ff3b7100f1a0d0580e3f95d0b7f628d0d5a22342b888d2c647cc2ec146f5bd` | net46 运行配置 |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-55-Regular.ttf` | 8,532,824 | `be33bc8d45ced30fa5c542f6f056565baf85003d4e079522110d76016f8a04e2` | 外置常规字体 |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-65-Medium.ttf` | 8,429,388 | `d92b378a2d08ac1e5c2b87d03b9939fdfae93d3c336b6a13ac4e00ce44f6db9e` | 外置中等字重 |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-85-Bold.ttf` | 8,371,268 | `d50f483fd8d9f95f9edbecdc199aee5fa9ddc5db8027f0d80334c3f502af61c8` | 外置粗体 |
| `SlideKeeper/version.txt` | 3,337 | `02deac746980c557e1440ecb1c46801c38cc06c6b2ece58a0ec387def2a0674f` | `1.6.0` 说明（UTF-8 BOM + CRLF，已更新用例数） |
| `SlideKeeper/安装说明.txt` | 8,612 | `0dca22b0375d164c8ce31bd032ff20587c7f01d3ddd36273c433767ea427777a` | 与 v1.5.3 逐字节一致 |
| `SlideKeeper/SlideKeeper-使用说明.pdf` | 1,538,371 | `429f974ab95bcc62b24c5b6cc60a12bf7d4311114fa260fe220c89eca07257f9` | 与 v1.5.3 逐字节一致 |

### 7.4 Windows 实机终验补充项
- 保留 `_Config/config.json` 删除旧版目录并将 `v1.6.0` 解压到新目录后启动 `SlideKeeper.exe`，核对桌面原有 `SlideKeeper.lnk` 与启动文件夹 `SlideKeeper.lnk` 均自动重写为新目录 exe 路径且图标恢复；若事先删除桌面 `SlideKeeper.lnk`，启动后应保持不重建；在设置中关闭自启后再启动，启动文件夹 `SlideKeeper.lnk` 应保持清除状态。

---

## 8. 追加二：使用说明按钮 + 快捷方式改名「课件管家」+ 换入新版说明 PDF（`docs/DISPATCH_V16_ADDENDUM2_MANUAL_RENAME.md`）

### 8.1 实现改动清单
1. **左侧边栏「使用说明」按钮（Viewer）**：
   - `src/SlideKeeper.Viewer/AppTheme.cs`、`CapsuleButton.cs`、`SidebarPanel.cs`：
     - 在左侧边栏底部按钮区（「设置」按钮下方、「字号」分组上方）新增「使用说明」按钮（`20F` 粗体与既有一致、`MinHeightLogical = 52`，配备 `CapsulePrefixIcon.ManualBook` 矢量说明图标）。
     - 完整适配 `Teal`（#E3FBF9 浅青底 + #B8EFEA 细边 + #0B8683 深青字，全药丸圆角 `26px`）与 `WarmPaper`（#FFFDF8 暖白底 + #A79E88 细边 + #1F1E1B 墨字，圆角矩形 `14px`）双皮肤；`SidebarLayoutHelper.ComputeLayoutMetrics` 保留 7 参重载并新增 8 参重载，确保 `840x600` + 大屏 `1.25x` 与 `200%` DPI 下全区段零重叠且导航可滚动。
   - `src/SlideKeeper.Viewer/SlideLauncher.cs`、`FontFamilyResolver.cs`、`MainForm.cs`：
     - 新增纯路径拼装函数 `SlideLauncher.ResolveManualPdfPath(string baseDirectory)` 与可注入委托 `SlideLauncher.OpenManualPdfCore(string baseDirectory, Func<string, bool> fileExists, ShellOpenHandler shellOpen)`，默认打开程序同级 `SlideKeeper-使用说明.pdf`（`UseShellExecute = true`）。
     - `MainForm` 订阅 `SidebarPanel.ManualClicked`，当说明 PDF 缺失时通过既有顶部横幅提示 `"使用说明文件不见了，请联系管理员"`（打开异常时同样走顶部横幅中文提示），不崩溃、不弹窗。
2. **快捷方式改名「课件管家」与旧名兼容清除（Core）**：
   - `src/SlideKeeper.Core/ShortcutHelper.cs`：
     - 将 `ShortcutHelper.ShortcutFileName` 更新为 `"课件管家.lnk"`，新增 `LegacyShortcutFileName = "SlideKeeper.lnk"`、`BuildLegacyDesktopShortcutPath` / `BuildLegacyStartupShortcutPath`（`SlideKeeper.exe` 本名、`--autostart` 参数及描述文案均不变）。
     - 在 `RunFirstRunAutomationIfNeeded`、`HealShortcutsOnStartup`（及 `TrySetAutoStart`）中自动清除桌面/启动文件夹遗留的旧名 `SlideKeeper.lnk`；换版自愈时若桌面原有旧名 `SlideKeeper.lnk` 则一并删除并生成新名 `课件管家.lnk`（若桌面原本既无旧名也无新名则尊重用户删除、绝不重建）；自启开启重写新名、关闭删除新旧两处 `.lnk`。
3. **随包文本与新版说明 PDF**：
   - `release/SlideKeeper/安装说明.txt`：将桌面与启动文件夹快捷方式名称同步更新为「课件管家」（保留 UTF-8 BOM + CRLF）。
   - `release/SlideKeeper/version.txt`：同步更新快捷方式改名/自愈与「使用说明」按钮说明及最新三套测试通过数（保留 UTF-8 BOM + CRLF）。
   - `release/SlideKeeper/SlideKeeper-使用说明.pdf`：检测到 `assets/manual/SlideKeeper-使用说明.pdf` 已更新，已换入新版说明 PDF（`514,882` 字节）。

### 8.2 追加测试、Clean Release 与 Xvfb 复验结果
- **新增与同步测试（只增不减）**：
  - `src/SlideKeeper.Core.Tests/Program.cs`：同步 `Test09`/`Test20` 文件名预期并新增 `Test21_V16Addendum2ShortcutRenameAndLegacyCleanup`（`+30` 断言，覆盖 `ShortcutFileName` / `LegacyShortcutFileName`、首运旧名清除与新名生成、换版自愈旧名迁移至新名、新名后续自愈、自启关清除及桌面无残留时不重建）。
  - `src/SlideKeeper.Agent.Tests/Program.cs`：在 `Test17` 同步新快捷方式名与旧名清理单行日志断言（`+2` 断言）。
  - `src/SlideKeeper.Viewer.Tests/Program.cs`：同步 `Test10` 快捷方式路径预期并新增 `Test21_V16Addendum2ManualButtonAndRenamedShortcut`（`+38` 断言，覆盖 `ResolveManualPdfPath` 多风格路径拼装、`OpenManualPdfCore` 缺文件/ShellOpen 成功/ShellOpen 失败与抛异常分支、真实临时目录缺文件、侧边栏布局 `1080p`/`600px+Large`/`2160px+200%+Large` 防重叠及 `Teal`/`WarmPaper` 双皮肤属性）。
- **Clean Release 编译**：
  ```
  /home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental
  Build succeeded.
      0 Warning(s)
      0 Error(s)
  ```
- **三套单元测试全量复跑（Linux Mono 6.8.0.105）**：
  - `SlideKeeper.Core.Tests.exe`：**`PASS=522, FAIL=0`**（较基线 `492` +30）
  - `SlideKeeper.Agent.Tests.exe`：**`PASS=413, FAIL=0`**（较基线 `411` +2）
  - `SlideKeeper.Viewer.Tests.exe`：**`PASS=615, FAIL=0`**（较基线 `577` +38）
- **Xvfb WinForms 冒烟实测（`xvfb-run -a mono`）**：
  - 在 `Teal`（`Standard`）与 `WarmPaper`（`Large`）双皮肤 `840x600` 下构造 `MainForm` 并完成 `SidebarPanel` 绘制，确认「使用说明」按钮正常创建布局，且在缺少 `SlideKeeper-使用说明.pdf` 时点击触发顶部错误横幅 `"使用说明文件不见了，请联系管理员"`（`BannerVisible=True`），返回 `XVFB_SMOKE_OK`。

### 8.3 重新打包清点（覆盖 `release/SlideKeeper-v1.6.0.zip`，9 文件清单不变，未部署未上传）
- **打包路径**：`release/SlideKeeper-v1.6.0.zip`
- **新压缩包大小**：`17,534,435` 字节
- **新压缩包 SHA256**：`edb1d879db86d2b99362a724cf0bdb804491632f1ccad41dbc9572f8a02bd055`
- **完整性核验**：`zipfile.testzip()` 通过；零 `.pdb`；中文文件名含 UTF-8 `flag_bits=0x800`；9 文件逐项校验如下：

| 包内路径 | 大小 (Bytes) | SHA256 | 说明 |
|---|---:|---|---|
| `SlideKeeper/SlideKeeper.Core.dll` | 125,440 | `6feb9ccd64f3f904c599876adcc2794740f269acf4c732ab8237bfc818e78013` | Release net46，`1.6.0.0`（含快捷方式改名与旧名清理） |
| `SlideKeeper/SlideKeeper.exe` | 384,000 | `4d9ed37e6449b7378f49392af7965e597f70660b35460e20b36fdd0b8a77f8ea` | Release net46，`1.6.0.0`（含「使用说明」按钮与逻辑） |
| `SlideKeeper/SlideKeeper.exe.config` | 169 | `c3ff3b7100f1a0d0580e3f95d0b7f628d0d5a22342b888d2c647cc2ec146f5bd` | net46 运行配置 |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-55-Regular.ttf` | 8,532,824 | `be33bc8d45ced30fa5c542f6f056565baf85003d4e079522110d76016f8a04e2` | 外置常规字体 |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-65-Medium.ttf` | 8,429,388 | `d92b378a2d08ac1e5c2b87d03b9939fdfae93d3c336b6a13ac4e00ce44f6db9e` | 外置中等字重 |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-85-Bold.ttf` | 8,371,268 | `d50f483fd8d9f95f9edbecdc199aee5fa9ddc5db8027f0d80334c3f502af61c8` | 外置粗体 |
| `SlideKeeper/version.txt` | 3,644 | `0953d885c5964332bc0fbae640f9ac06fb13fc0cc939775508b367a17326b860` | `1.6.0` 说明（UTF-8 BOM + CRLF，已更新用例数） |
| `SlideKeeper/安装说明.txt` | 8,653 | `dac91d7f0e0ed1b62e08959e2d8a99041eefc04b0b54ec2a5b939e46d191650e` | 已将快捷方式/桌面图标名称同步为「课件管家」 |
| `SlideKeeper/SlideKeeper-使用说明.pdf` | 514,882 | `f172f7a7e2851678d359116dd3f95eb331afe4c9e1447bd11b70d1a9afe7ff24` | 换入新版说明 PDF（来自 `assets/manual/SlideKeeper-使用说明.pdf`） |

### 8.4 Windows 实机终验补充项
- 首次运行或保留旧版 `_Config/config.json` 升级启动 `SlideKeeper.exe`，确认桌面与启动文件夹中原有的旧 `SlideKeeper.lnk` 被自动删除，且在原快捷方式在场位置生成新名 `课件管家.lnk`（指向新版 `SlideKeeper.exe`）；确认侧边栏底部「使用说明」按钮在「蓝绿 / 暖纸课堂」双皮肤下均可正常点击打开同级 `SlideKeeper-使用说明.pdf`，临时移走 PDF 后点击应在主区顶部出现红底横幅提示且不崩溃不弹窗。


---

## 9. v1.6.1 小修交付说明（`docs/DISPATCH_V161_FIXES.md`）

### 9.1 修复清单与实现要点
1. **修复 1（P0）桌面文件防补扫秒收**：
   - `src/SlideKeeper.Agent/DesktopSweeper.cs`：抽出 `IsDailyCloseoutDue(DateTime lastWrite, DateTime now, TimeSpan sweepTime)` 与 `ShouldSweep` 共用 24h / 每日收口判定，消除重复条件逻辑。
   - `src/SlideKeeper.Agent/SweepPathHelper.cs`、`src/SlideKeeper.Agent/UserFolderSweeper.cs`：在 `ScanRootEntry` 标记 `IsDesktopRoot`（桌面 / 公共桌面），`TraversalOptions` 与 `TryEnqueueCandidateFile` 新增可选入队前谓词 `preEnqueuePredicate`；`UserFolderSweeper` 仅对 `Desktop` / `CommonDesktopDirectory`（含显式 `"桌面"` / `"公共桌面"` 根）传入 `DesktopSweeper.ShouldSweep` 判定，未到期且未达每日收口条件则跳过（不报错）；下载 / 文档 / QQ / 微信等其余根与 `DriveSweeper` 不受影响。
2. **修复 2（P0）QQ / 微信接收目录改复制留底与安静指纹跳过**：
   - `src/SlideKeeper.Agent/AgentServiceHost.cs`、`src/SlideKeeper.Agent/UserFolderSweeper.cs`、`src/SlideKeeper.Agent/SweepPathHelper.cs`：`QqFolderWatcher` 入队委托由 `MoveToLibrary` 改为 `SerialMoveQueue.Instance.CopyToLibrary`；`UserFolderSweeper` 新增聊天根专用入队委托 `enqueueChatCopyFunc`，来自 `chatRootsProvider`（`BuildChatScanRootsFromWatcher`）的根标记 `IsChatRoot` 并走 `CopyToLibrary`，其余普通根仍走 `MoveToLibrary`，同时非聊天根（如「文档」）自动排除已挂载的聊天根子树以防从父目录二次扫入误删源文件。
   - `src/SlideKeeper.Agent/SerialMoveQueue.cs`、`src/SlideKeeper.Core/LibraryIndexManager.cs`：`CopyToLibrary` 在 `Enqueue` 阶段即先执行 `FileFingerprintHelper.FindDuplicateInLibrary`（`LibraryIndexManager.FindCandidatePathsBySize` 新增按索引时间戳+长度缓存的 O(1) 尺寸分桶查询），内容已在库中则直接返回 `true`（「已处理」语义），不入队等待 `WaitStable`、不拷贝、不刷日志；`HandleDuplicateDestination` 的 `Copy` 分支同样保持安静跳过。
3. **修复 3（P0）撤销归档防回吸**：
   - `src/SlideKeeper.Core/Models/UndoExemption.cs`、`src/SlideKeeper.Core/UndoExemptionManager.cs`：新增 `<LibraryRoot>/_Config/undo-exemptions.json` 持久化模型（`DataContractJsonSerializer` + `List<UndoExemptionEntry>`，含 `SourcePath`、`Size`、`LastWriteTimeUtc`，滚动上限 `50` 条，读写/解析异常静默降级不崩），并以文件时间戳 + 长度缓存避免每次入队读盘。
   - `src/SlideKeeper.Core/OperationLogManager.cs`：`UndoLatestArchive` 还原移回 `srcPath` 成功后写入对应豁免记录。
   - `src/SlideKeeper.Agent/SerialMoveQueue.cs`：在 `MoveToLibrary` / `CopyToLibrary` 统一入口 `Enqueue` 校验 `UndoExemptionManager.ShouldExemptAndPruneIfChanged`；路径、大小与 `LastWriteTimeUtc` 未变时静默返回 `false`（不写错误日志）；文件修改后自动移除该条豁免并照常收集。
4. **修复 4（P1）只读文件跨盘搬运与删源**：
   - `src/SlideKeeper.Core/FileSafetyHelper.cs`：新增 `DeleteFileClearingReadOnly`（及可注入属性提供器 `DeleteFileClearingReadOnlyCore` / `SafeMoveCrossVolumeCore`），在 `SafeMoveCrossVolume`、`CleanupStaleParts`、`TryDeleteQuietly` 删源前若存在 `FileAttributes.ReadOnly` 则先 `SetAttributes(path, attrs & ~FileAttributes.ReadOnly)` 再删，失败仍按既有 `catch` 返回 `false`；同步覆盖 `SerialMoveQueue.HandleDuplicateDestination`、`DriveSweepPreviewManager` 与 `ReclassifyHelper` 中的删源去重删除路径。
5. **修复 5（P1）「确认搬运」后台异步化**：
   - `src/SlideKeeper.Viewer/DriveSweepConfirmationRunner.cs`、`DriveSweepBannerPanel.cs`、`DriveSweepPreviewDialog.cs`、`MainForm.cs`：点击「确认搬运」后通过 `DriveSweepConfirmationRunner` 将 `DriveSweepPreviewManager.ExecuteConfirmedPreview` 放入 `ThreadPool` 后台线程执行（保留 `ExecuteConfirmedPreview` 本体与 `DriveSweepConfirmResult` 语义不变），执行期间禁用横幅/对话框按钮并显示「正在整理…」，完成或异常后通过 `BeginInvoke` 封送回 UI 线程刷新列表、横幅、计数与状态提示，并带防重入与窗口销毁保护。
6. **修复 6（文档）重写 `安装说明.txt` 并升版至 `1.6.1`**：
   - `release/SlideKeeper/安装说明.txt`：按 v1.6.1 事实重写（标题 v1.6.1、U 盘上限 200MB、左侧边栏+底部搜索+今日新增+多选批量+设置换皮肤/撤销归档+「使用说明」按钮+桌面图标「课件管家」+ 桌面 24h / QQ 微信复制留底 / 首次全盘确认），**彻底删去还原卡相关表述**，保持 UTF-8 BOM + CRLF。
   - 版本号统一由 `1.6.0.0` 升至 `1.6.1.0`（7 处 `AssemblyInfo.cs` + 2 处 `app.manifest`），同步更新 `release/SlideKeeper/version.txt`（UTF-8 BOM + CRLF），`SlideKeeper-使用说明.pdf` 保持原样不变。

### 9.2 既有用例调整说明（透明度记录，未删减断言）
1. `Agent.Tests` `Test08` 8d：原测试使用 `Label = "桌面"` 验证扩展名/前缀/大小过滤并断言「不受 24 小时延迟限制」；因修复 1 已为 `UserFolderSweeper` 桌面路径启用 24h 门槛，将该过滤验证根改为 `Label = "下载"` 保持无 24h 门槛过滤断言语义。
2. `Agent.Tests` `Test08` 8f、`Test11`（第 4/5 节）、`Test12`（第 5 节）：为测试中直接放置在模拟桌面根下的样本文件显式设置 `LastWriteTime = DateTime.Now.AddHours(-25)`，以符合桌面 24h 入队门槛的同时继续验证入队上限、防重入、挂载日志与未分类不设防护栏断言；新增 `Test18` 专测桌面 1h 不入队、超 24h 与每日收口入队及下载照常入队。

### 9.3 编译、测试与 Xvfb 实测结果
- **Clean Release 编译**：
  ```
  /home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental
  Build succeeded.
      0 Warning(s)
      0 Error(s)
  ```
  全 6 份编译产物二进制检索确认均已嵌入 `1.6.1.0`（无 `1.6.0.0` 残留）。
- **三套单元测试全量通过（Linux Mono 6.8.0.105，基线 Core 522 / Agent 413 / Viewer 615）**：
  - `SlideKeeper.Core.Tests.exe`：**`PASS=555, FAIL=0`**（新增 `Test22`，较基线 +33）
  - `SlideKeeper.Agent.Tests.exe`：**`PASS=465, FAIL=0`**（新增 `Test18`，较基线 +52）
  - `SlideKeeper.Viewer.Tests.exe`：**`PASS=646, FAIL=0`**（新增 `Test22`，较基线 +31）
- **Xvfb WinForms 冒烟实测（`xvfb-run -a mono .../SlideKeeper.Viewer.Tests.exe --xvfb-smoke`）**：
  - 构造 `MainForm` 与 `DriveSweepPreviewDialog`，验证禁用态切换并通过 `StartDriveSweepConfirmationAsync` 后台执行 `ExecuteConfirmedPreview` 后 `BeginInvoke` 回 UI 线程刷新状态，返回 `XVFB_SMOKE_OK banner=已归档 1 份课件（重复清理 0，失效/变更跳过 0，失败 0）。 callbacks=1 confirmed=True`（退出码 `0`）。

### 9.4 交付包清点（`release/SlideKeeper-v1.6.1.zip`，仅本地交付，未部署未上传）
- **打包路径**：`release/SlideKeeper-v1.6.1.zip`
- **压缩包大小**：`17,541,911` 字节
- **压缩包 SHA256**：`eac104a12415036a3be261106d406511c5e640df6554e0bd1850c43e569b45da`
- **完整性核验**：`zipfile.testzip()` 无损坏；零 `.pdb`；中文路径含 UTF-8 `flag_bits=0x800`；精确 9 文件如下：

| 包内路径 | 大小 (Bytes) | SHA256 | 说明 |
|---|---:|---|---|
| `SlideKeeper/SlideKeeper.Core.dll` | 133,120 | `1bc630f1c170af725b8c91e23ca93a6945e00e2caeccd599fabcddc944700cd2` | Release net46，`1.6.1.0` |
| `SlideKeeper/SlideKeeper.exe` | 390,656 | `32baccac4edc08e13b4f94e23c1622637cc02becc6a741aaf7dd9a315ab82796` | Release net46，`1.6.1.0` |
| `SlideKeeper/SlideKeeper.exe.config` | 169 | `c3ff3b7100f1a0d0580e3f95d0b7f628d0d5a22342b888d2c647cc2ec146f5bd` | net46 运行配置 |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-55-Regular.ttf` | 8,532,824 | `be33bc8d45ced30fa5c542f6f056565baf85003d4e079522110d76016f8a04e2` | 外置常规字体 |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-65-Medium.ttf` | 8,429,388 | `d92b378a2d08ac1e5c2b87d03b9939fdfae93d3c336b6a13ac4e00ce44f6db9e` | 外置中等字重 |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-85-Bold.ttf` | 8,371,268 | `d50f483fd8d9f95f9edbecdc199aee5fa9ddc5db8027f0d80334c3f502af61c8` | 外置粗体 |
| `SlideKeeper/version.txt` | 4,313 | `b9633f93dab82328b3d3794d4dd5aea0f9ffc59a2907089eaa21288698444966` | `1.6.1` 说明（UTF-8 BOM + CRLF） |
| `SlideKeeper/安装说明.txt` | 10,215 | `6418187245888d9b41db807ea5725ee01aff656237361f7119307674705d6fa2` | 按 v1.6.1 事实重写，已删还原卡 |
| `SlideKeeper/SlideKeeper-使用说明.pdf` | 514,882 | `f172f7a7e2851678d359116dd3f95eb331afe4c9e1447bd11b70d1a9afe7ff24` | 原样保留，未改动 |


---

## 10. v1.6.2 单点小修交付说明（`docs/DISPATCH_V162_DRIVESWEEP_CHAT_EXCLUDE.md`）

### 10.1 修复内容与两层排除机制
针对教室机将微信/QQ 存储放在 D 盘等非系统固定盘时，`DriveSweeper` 全盘扫描会进入聊天文件夹并列入首次预览/搬运列表、从而绕过 v1.6.1「聊天目录复制留底」的问题，按派工单落地两层排除且严格保持预览/确认/搬运语义与 `UserFolderSweeper` / 各 Watcher 收集行为不变：

1. **按路径排除（整棵子树）**：
   - `src/SlideKeeper.Core/QqPathDiscovery.cs`：抽出 `DiscoverQqStorageRoots`（含无显式覆盖与带 `userDataInfoIniPath`/`fixedDriveRoots` 覆盖两个重载）与 `DiscoverQqStorageRootsCore`，复用同一候选收集逻辑返回实际存在的 `Tencent Files` 存储根目录；`DiscoverQqWatchPathsCore` 直接消费该结果，消除重复代码。
   - `src/SlideKeeper.Core/WeChatPathDiscovery.cs`：抽出 `DiscoverWeChatStorageRoots` 与 `DiscoverWeChatStorageRootsByVersion`，复用 `3ebffe94.ini`（含 `MyDocument:` / 绝对路径）与 `Documents` 解析出实际存在的 `WeChat Files`（微信 3.x）与 `xwechat_files`（微信 4.0）存储根目录（不扩大到父级普通目录）；`DiscoverWeChatWatchPaths` 共享同一存储根枚举逻辑。
   - `src/SlideKeeper.Agent/DriveSweeper.cs`：为 `internal DriveSweeper(...)` 构造函数增加可选参数 `Func<IEnumerable<string>> extraExcludedDirsProvider = null`，抽出统一 `BuildExcludedSubtrees()`（供 `GetEffectiveScanRoots`、`GetExcludedSubtrees`、`ExecuteSweepCore` 共用），将 `LibraryRoot`、程序目录与 `extraExcludedDirsProvider` 返回的路径合并规范化去重；提供器为 `null` 或抛异常时静默降级保留基础排除名单，不报错、不阻断全盘扫描。
   - `src/SlideKeeper.Agent/AgentServiceHost.cs`：构造 `_driveSweeper` 时接入 `BuildDriveSweepExcludedChatRoots(_qqWatcher, _testOverrides)`（合并 `QqPathDiscovery.DiscoverQqStorageRoots`、`WeChatPathDiscovery.DiscoverWeChatStorageRoots` 以及 `_qqWatcher.GetActiveWatchTargetsSnapshot()` 中未被存储根覆盖的自定义聊天监听目录，同时在 `HostTestOverrides` 新增可选 `DriveSweepChatExcludedRootsOverride` 供测试注入）。

2. **按目录名兜底（`IsBlacklistedDirectoryName`）**：
   - `src/SlideKeeper.Agent/DriveSweeper.cs`：将 `BlacklistedDirectoryNameList` / `BlacklistedDirectoryNames`（`StringComparer.OrdinalIgnoreCase`，整名匹配）追加精确专有目录名 `"WeChat Files"`、`"xwechat_files"`、`"Tencent Files"`，并同步在 `ResolveEffectiveRoots` 对直接传入的 `_rootsOverride` 过滤黑名单目录名；严格不匹配 `msg`、`FileRecv`、`FileStorage` 等通用名及相似前缀兄弟目录。
   - 绕开的聊天目录仅在 `SweepPathHelper.SweepSingleRoot` 静默跳过，不计入 `TotalSkippedUnclassifiedFiles`「跳过未分类」统计，也不逐条刷屏 `agent.log`；`AgentServiceHost.BuildStartupMountLogLines` 的 `[全盘扫描-黑名单]` 行通过 `DriveSweeper.GetBlacklistedDirectoryNamesSummary()` 同步输出三大聊天目录名。

3. **版本与随包文本同步**：
   - 7 处 `AssemblyInfo.cs`（`Core` / `Agent` / `Viewer` / `App` / `Core.Tests` / `Agent.Tests` / `Viewer.Tests`）与 2 处 `app.manifest`（`App` / `Viewer`）版本统一升至 `1.6.2.0`。
   - `release/SlideKeeper/version.txt` 升至 `1.6.2` 并补充 v1.6.2 修复说明与最新测试通过数（UTF-8 BOM + CRLF）。
   - `release/SlideKeeper/安装说明.txt` 标题行同步为 `SlideKeeper 课件管家 (v1.6.2 合并版) - 安装与使用说明`（UTF-8 BOM + CRLF）。

### 10.2 新增测试、Clean Release 编译与三套测试结果
- **新增测试（只增不减，既有测试零改动）**：
  - `src/SlideKeeper.Agent.Tests/Program.cs` 新增第 19 组 `Test19_V162DriveSweeperChatExclusions`（`+65` 断言）：覆盖 `IsBlacklistedDirectoryName` 精确整名/大小写不敏感与不误伤 `msg`/`FileRecv`/相似前缀；未注入发现根时绕开 `WeChat Files`/`xwechat_files`/`Tencent Files` 且 `msg`/`FileRecv`/普通文件夹照常收录、不计未分类跳过与不刷日志；独立按路径排除非专有命名的自定义聊天根及兄弟目录保留；发现提供器抛异常静默降级不阻断；以及 `AgentServiceHost` 首次预览态（`DriveSweepConfirmed=false`）与确认搬运态（`DriveSweepConfirmed=true`）端到端验证。
- **Clean Release 编译**：
  ```
  /home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental
  Build succeeded.
      0 Warning(s)
      0 Error(s)
  ```
  全 6 份 Release 编译产物二进制检索确认均已嵌入 `1.6.2.0`（无 `1.6.1.0` 残留）。
- **三套单元测试全量通过（Linux Mono，基线 Core 555 / Agent 465 / Viewer 646）**：
  - `SlideKeeper.Core.Tests.exe`：**`PASS=555, FAIL=0`**（保持 `555`）
  - `SlideKeeper.Agent.Tests.exe`：**`PASS=530, FAIL=0`**（新增 `Test19`，较基线 `+65`）
  - `SlideKeeper.Viewer.Tests.exe`：**`PASS=646, FAIL=0`**（保持 `646`）
- **Xvfb WinForms 冒烟实测（`xvfb-run -a mono .../SlideKeeper.Viewer.Tests.exe --xvfb-smoke`）**：
  - 返回 `XVFB_SMOKE_OK banner=已归档 1 份课件（重复清理 0，失效/变更跳过 0，失败 0）。 callbacks=1 confirmed=True`（退出码 `0`）。

### 10.3 交付包清点（`release/SlideKeeper-v1.6.2.zip`，仅本地交付，未部署未上传）
- **打包路径**：`release/SlideKeeper-v1.6.2.zip`
- **压缩包大小**：`17,517,815` 字节
- **压缩包 SHA256**：`648c6af66fd96cc9d38062e6de755695877cfa2553b253b8c643b2e230f9ae48`
- **完整性核验**：`zipfile.testzip()` 无损坏；零 `.pdb`；中文路径含 UTF-8 `flag_bits=0x800`；精确 9 文件如下：

| 包内路径 | 大小 (Bytes) | SHA256 | 说明 |
|---|---:|---|---|
| `SlideKeeper/SlideKeeper.Core.dll` | 134,144 | `80744e56d7ebd5e99a09b9510d914344a13a33f4e4b468ee0fb102061754e8e7` | Release net46，`1.6.2.0` |
| `SlideKeeper/SlideKeeper.exe` | 392,192 | `77594daaadc1b472943b32a3bc344fa58342e784357876950c5f97c4199dbee8` | Release net46，`1.6.2.0` |
| `SlideKeeper/SlideKeeper.exe.config` | 169 | `c3ff3b7100f1a0d0580e3f95d0b7f628d0d5a22342b888d2c647cc2ec146f5bd` | net46 运行配置 |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-55-Regular.ttf` | 8,532,824 | `be33bc8d45ced30fa5c542f6f056565baf85003d4e079522110d76016f8a04e2` | 外置常规字体 |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-65-Medium.ttf` | 8,429,388 | `d92b378a2d08ac1e5c2b87d03b9939fdfae93d3c336b6a13ac4e00ce44f6db9e` | 外置中等字重 |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-85-Bold.ttf` | 8,371,268 | `d50f483fd8d9f95f9edbecdc199aee5fa9ddc5db8027f0d80334c3f502af61c8` | 外置粗体 |
| `SlideKeeper/version.txt` | 4,965 | `7031fa276c1d8f003d47c9ef2b752a8b8bd4fd4dea8e59afe15d6b0316995dd6` | `1.6.2` 说明（UTF-8 BOM + CRLF） |
| `SlideKeeper/安装说明.txt` | 10,215 | `48b4c50bc680d7fac4188c4dd9c1496119b16b6b245e1a347a9fc4c415e4f015` | 标题行同步为 `v1.6.2`，UTF-8 BOM + CRLF |
| `SlideKeeper/SlideKeeper-使用说明.pdf` | 514,882 | `f172f7a7e2851678d359116dd3f95eb331afe4c9e1447bd11b70d1a9afe7ff24` | 原样保留，未改动 |
