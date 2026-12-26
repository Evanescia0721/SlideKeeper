# SlideKeeper v2.0 交付说明（V2_NOTES）

## 单1：Core 分页提取（`docs/DISPATCH_V2_STAGE1_PAGES.md`）

### 1. 实现要点与页序/切分口径
- **数据模型（`src/SlideKeeper.Core/Models/CoursePage.cs`）**：纯数据类，包含 `PageNumber`（1 起）、`Text`、`FirstLine`、`ImageEntryNames`（非 null 空列表初始化）与 `LargestImageEntryName`（无图为 null），无业务逻辑与外部依赖。
- **核心提取器（`src/SlideKeeper.Core/CoursewarePageExtractor.cs`）**：静态类，仅依赖框架内 `System.IO.Compression` 与 `System.Xml`（禁止 DTD `DtdProcessing.Prohibit` + `XmlResolver = null`，不引用 `System.Drawing`，不做图片解码/缩放）：
  - `ExtractPages(string filePath)`：全入口 `try/catch` 静默保护，任何路径缺失、压缩包损坏或不支持扩展名（`.ppt`/`.pdf`/`.dps`/`.wps`/`.enb`/`.hht`/`.txt` 等）一律返回空 `List<CoursePage>()`，绝不抛异常。
  - **`.pptx` 页序与提取**：优先读取 `ppt/presentation.xml` 的 `sldId/@r:id` 并结合 `ppt/_rels/presentation.xml.rels` 按关系顺序定位幻灯片条目；若缺失、损坏或未能解析出页序，则兜底枚举 `ppt/slides/slideN.xml` 按 `N` 数值升序排列。单页按 `a:p` 段落拼接全部 `a:t`、段落间以 `\n` 连接；图片解析对应 `ppt/slides/_rels/slideN.xml.rels` 中非 `External` 且 `Type` 为 `image` 的 `Target`，相对 `ppt/slides/` 归一化为包内路径（如 `../media/image3.png` → `ppt/media/image3.png`），并按 `ZipArchiveEntry.Length` 选最大条目填入 `LargestImageEntryName`。
  - **`.docx` 切分与提取**：流式解析 `word/document.xml` 中 `w:p` 段落的 `w:t` 文本；遇 `w:pStyle/@w:val` 包含 `Heading`（忽略大小写）或 `标题` 时在之前段组非空前提下开启新页；遇 `w:br/@w:type="page"` 或 `w:lastRenderedPageBreak` 时在当前段落结束后切分；无切分点则整篇合并为 1 页，图片列表为空、最大图为 null。
  - **统一上限与首行**：单课件最多 `300` 页、每页 `Text` 最多 `8000` 字符、`FirstLine` 取 `Text` 第一条非空行并 `Trim` 后截断至 `60` 字符。
  - `ExtractEntryBytes(string filePath, string entryName, int maxBytes)`：支持路径归一化与大小写不敏感查找，通过 `entry.Length > maxBytes` 预检及流式读入 `totalRead + read > maxBytes` 双重上限校验；缺失、超限或异常一律返回 `null`。

### 2. 核对发现并修正的问题
- **修正 `ExtractDocxPages` 跨 `Heading` 新页标题被前页字数截断/丢失的问题**：原实现在读取 `w:t` 文本节点时直接使用 `MaxPageTextLength - currentGroupChars` 限制 `paraBuilder` 写入预算，而 `Heading` 段落对前一组（上一页）的 `FlushDocxPageGroup` 与 `currentGroupChars = 0` 重置发生在 `</w:p>` 闭合阶段；当上一页已接近或达到 `8000` 字时，下一页开头的 `Heading` 段落标题会被前页剩余预算截断甚至整行丢失。已最小修改 `src/SlideKeeper.Core/CoursewarePageExtractor.cs`：读入 `w:t` 时先按单页上限 `MaxPageTextLength`（8000）缓冲当前段落，在 `</w:p>` 完成 `Heading` 切页与 `currentGroupChars` 归零后，再按目标页实际剩余额度 `MaxPageTextLength - currentGroupChars` 截断并写入 `currentGroup`。
- **其余逐条核对结论**：`CoursePage.cs` 与 `CoursewarePageExtractor.cs` 其余口径（`presentation.xml + rels` 页序及 `slideN` 数值兜底、`a:p`/`a:t` 提取、`slide rels` 路径归一化与最大图判定、300 页/8000 字/60 字上限、全路径不抛异常、`ExtractEntryBytes` 超限/缺失返回 `null`、零 `System.Drawing` 引用）均与派工单一致，未做多余重写。
- **测试环境补充记录**：容器重启后原系统盘中的 Mono 运行时被重置，利用 `/var/cache/apt/archives/` 本地离线包缓存重新安装了 `Mono 6.8.0.105` 运行时以执行 `net46` 测试程序集。

### 3. 新增测试、编译与回归结果
- **新增测试**：创建 `src/SlideKeeper.Core.Tests/CoursewarePageExtractorTests.cs` 并在 `src/SlideKeeper.Core.Tests/Program.cs` 注册为第 23 组测试（`+56` 项断言），覆盖：`presentation.xml + rels` 与文件名/rId 顺序不一致的 PPTX 排序与 `a:t`/多图最大图提取、缺/坏 `presentation.xml` 按 `slideN` 数值升序兜底、DOCX `Heading`/`标题` 样式与 `w:br w:type="page"`/`w:lastRenderedPageBreak`/单页切分、300 页/8000 字/60 字上限及前页满 8000 字后 `Heading` 新页标题完整保留、不支持格式（`.ppt`/`.pdf`）/随机字节损坏包/缺失/空路径不抛异常，以及 `ExtractEntryBytes` 精确等于/超出 `maxBytes`、缺失条目与路径归一化。
- **Clean Release 编译**：`/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental` 全工程 **0 Warning(s), 0 Error(s)**。
- **Core 测试全量通过**：`mono src/SlideKeeper.Core.Tests/bin/Release/net46/SlideKeeper.Core.Tests.exe` 输出 **`=== 测试汇总: PASS=611, FAIL=0 ===`**（较既有基线 `555` 新增 **`+56`**，总计 **`611`**，退出码 `0`）；`Agent` 与 `Viewer` 代码零改动。

---

## 单2：Core AI 缓存 + 每日计数 + 设备 ID（`docs/DISPATCH_V2_STAGE2_AICACHE.md`）

### 1. 实现要点
- **缓存记录模型（`src/SlideKeeper.Core/Models/AiAnswerRecord.cs`）**：使用 `[DataContract]` / `[DataMember(Order = 1..7)]` 定义纯数据字段 `FileFingerprint`、`PageNumber`（1 起，0 表示整份）、`Action`、`Variant`（普通问归一化为 `""`）、`ResponseJson`、`CreatedAt`（`yyyy-MM-dd HH:mm:ss`）与可空 `ModelUsed`；零 `Dictionary`，兼容 `List<AiAnswerRecord>` 直接序列化。
- **AI 解答缓存管理（`src/SlideKeeper.Core/AiAnswerCacheManager.cs`）**：静态线程安全类，直接落盘 `{configDir}/ai-answer-cache.json`（复用了 `JsonFileHelper.TryReadJson<List<AiAnswerRecord>>` 与 `TrySaveJsonAtomic` 的 `.tmp` 原子替换）：
  - `TryGet(configDir, fingerprint, pageNumber, action, variant)`：按 `FileFingerprint`（忽略大小写）+ `PageNumber` + `Action` + `Variant`（`null` 视同 `""`）精确匹配；缺失、空文件、损坏或异常一律返回 `null`。
  - `Put(configDir, record)`：先移除同键旧记录再追加新记录副本（替换不增条数）；总数超过 `MaxEntries = 300` 时按 `CreatedAt` 解析升序（`yyyy-MM-dd HH:mm:ss` 优先，非法值作 `DateTime.MinValue`、同时间按插入先后兜底）淘汰最旧条目至 `300` 条；写入异常静默吞掉。
  - `HasAnyForFile(configDir, fingerprint)`：遍历有效记录判断该指纹是否存在任意缓存。
- **每日计数模型与计数器（`src/SlideKeeper.Core/Models/AiUsageDay.cs`、`src/SlideKeeper.Core/AiUsageCounter.cs`）**：单对象存储 `{configDir}/ai-usage.json`（`Date` + `Count`），`DailyLimit = 60`，全部基于传入 `DateTime now` 的 `yyyy-MM-dd` 判定（不调用 `DateTime.Now`）：
  - `GetTodayCount(configDir, now)`：文件缺失/损坏/非当天日期一律视为 `0`。
  - `TryConsume(configDir, now)`：当天已用 `< 60` 时递增并原子落盘返回 `true`（跨日自动从 `0` 重新计数为 `1`）；达 `60` 返回 `false` 且不再写入；读失败按 `0` 处理、写失败仍宽松放行返回 `true`。
  - `GetRemaining(configDir, now)`：返回 `DailyLimit - GetTodayCount`，最小夹紧至 `0`。
- **设备 ID 提供器（`src/SlideKeeper.Core/DeviceIdProvider.cs`）**：读写 `{configDir}/device-id.txt`（UTF-8 无 BOM + `.tmp` 原子写入）；存在非空/非纯空白文本则原样返回，否则生成 `Guid.NewGuid().ToString("N")` 落盘并返回；读取或写入失败时直接返回本次生成的内存 GUID，绝不抛异常。

### 2. 测试新增数与总数
- **新增测试**：创建 `src/SlideKeeper.Core.Tests/AiFoundationTests.cs` 并在 `src/SlideKeeper.Core.Tests/Program.cs` 注册为第 24 组测试（**`+64`** 项断言），使用独立临时目录覆盖：
  - 缓存：`Put`/`TryGet` 全字段往返与 `ModelUsed=null`、同键替换不增条数、不同 `Variant` 与 `PageNumber=0` 互不串、`HasAnyForFile` 真/假、顺序 305 条裁剪至 300 且淘汰最旧 5 条、后插更旧 `CreatedAt` 乱序淘汰、损坏/非数组/非法目录静默返回 `null` 不抛异常。
  - 计数：`DailyLimit == 60`、同日连续 60 次放行与第 61 次拒绝不落盘增数、跨日自动归零、`GetRemaining` 夹紧与超限最小为 0、损坏 JSON 及写失败宽松放行。
  - 设备 ID：首次生成 32 位 `N` 格式 GUID、二次调用一致且与磁盘文件内容一致、已有非空内容原样返回、纯空白重建、写失败返回内存值不抛异常。
- **Clean Release 编译**：`/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental` 全工程 **0 Warning(s), 0 Error(s)**。
- **三套单元测试全量验证**：
  - `SlideKeeper.Core.Tests.exe`：**`PASS=675, FAIL=0`**（较单1 基线 `611` 新增 **`+64`**，退出码 `0`）
  - `SlideKeeper.Agent.Tests.exe`：**`PASS=530, FAIL=0`**（保持 `530`，退出码 `0`）
  - `SlideKeeper.Viewer.Tests.exe`：**`PASS=646, FAIL=0`**（保持 `646`，退出码 `0`）
- **现有代码零改动说明**：Core 既有代码及所有 `.csproj`、Agent、Viewer、App 均零改动；仅参照单1 先例在 `src/SlideKeeper.Core.Tests/Program.cs` 追加第 24 组 `RunGroup` 注册行以使控制台测试入口执行新测试。

### 3. 踩坑与注意点
- **`StreamWriter` 关闭底层流问题**：`DeviceIdProvider` 原子写临时文件时需使用 `new StreamWriter(fs, Utf8NoBom, 1024, true)`（`leaveOpen: true`），否则 `writer.Dispose()` 会提前关闭 `fs` 导致随后的 `fs.Flush(true)` 抛出 `ObjectDisposedException`。
- **乱序 `CreatedAt` 裁剪口径**：`AiAnswerCacheManager` 超过 300 条时不能简单移除列表第 0 项（若调用方写入较早时间戳的补录会误删较新条目），需按 `CreatedAt` 解析时间升序确定淘汰对象，再在保留列表中维持原相对顺序。
- **手动测试注册机制**：`SlideKeeper.Core.Tests` 为无反射扫描的控制台程序（`.csproj` 虽通过 SDK glob 自动编译新增 `.cs` 文件，但 `Program.cs` 需显式 `RunGroup` 才会被执行并计入总通过数）。

---

## 单3：Viewer AI 面板骨架（入口 + 选页 + 动作页）（`docs/DISPATCH_V2_STAGE3_PANEL.md`）

### 1. 新增与改动文件清单
- **新增（`src/SlideKeeper.Viewer/`）**：
  - `src/SlideKeeper.Viewer/AiPanelLogic.cs`：纯 C# 状态机与规则逻辑（`AiPanelLogic`、`AiPanelState`、`AiScopeEntryMode`、`AiActionKind`、`AiActionButtonSpec`、`AiPageRowDisplay`、`AiPanelViewSnapshot`）及纯几何计算辅助 `AiPanelLayoutHelper`，零 `System.Drawing` / WinForms 控件依赖。
  - `src/SlideKeeper.Viewer/AiPageLoadRunner.cs`：后台线程分页提取协调器（`ThreadPool.QueueUserWorkItem` + `BeginInvoke` 回 UI 线程 + `generation` 令牌防过期覆盖）。
  - `src/SlideKeeper.Viewer/AiSelectionBarPanel.cs`：底部常驻条控件与 `AiSelectionBarLayoutHelper`（高 `>= 72px` 等比，左「已选：《文件名》」，右「AI 解答」大钮高 `>= 56px`、字号 `22pt` 加粗、主题强调色实心）。
  - `src/SlideKeeper.Viewer/AiAnswerPanel.cs`：底部半屏 AI 面板（高约 `52%`），内置只读态度条、文件名+大触控「收起」行、范围行、虚拟化选页列表 `AiPageListControl`（行高 `>= 72px`、页码 `22pt` 加粗、首行 `20pt` 单行省略、无文字页灰字、支持滚轮与触控拖拽）、2×2 动作网格 `AiActionCardControl`（高 `>= 88px` 等比、纯色圆角块单字占位 `讲/拨/题/重`、标题 `22pt` 加粗、副说明 `17pt`、角标 `14pt`）、占位结果卡 `ResultPlaceholderControl`（含「‹ 返回」）及结果态才显示的预留追问栏 `FollowUpReserveBar`。
- **改动（`src/SlideKeeper.Viewer/`）**：
  - `src/SlideKeeper.Viewer/AppTheme.cs`：在 `CreateTealTheme()` 与 `CreateWarmPaperTheme()` 补充 `AiRowButton*`、`AiSelectionBar*`、`AiPrimaryButton*`、`AiPanel*`、`AiAttitudeBar*`、`AiScopeRow*`、`AiDividerColor`、`AiBodyText`、`AiCard*`、`AiIconTile*`、`AiBadge*`、`AiActionDisabled*`、`AiPage*`、`AiPillButton*`、`AiCollapseButton*` 语义色板，原有双皮肤色值 1:1 保持不变。
  - `src/SlideKeeper.Viewer/SlideRow.cs`：在「编辑」「改科」「放映」后新增第 4 个描边按钮「AI 解答」（`AiAnswerClicked` 事件），保持原有三按钮位置/顺序/功能不变，新增单行选中态高亮与 `RefreshTheme()`。
  - `src/SlideKeeper.Viewer/VirtualSlideListPanel.cs`：透传 `AiAnswerClicked`，维护单选激活路径 `_activeSinglePath` 与 `RefreshTheme()`，原有虚拟化与多选语义 1:1 不变。
  - `src/SlideKeeper.Viewer/MainFormViewState.cs`：新增 `ActiveSlidePath` 与 `AiPanelSnapshot`，支持换肤重建 `MainForm` 时完整保留当前选中课件与已打开 AI 面板状态。
  - `src/SlideKeeper.Viewer/MainForm.cs`：接入 `_aiSelectionBar`（Dock 于 `_bottomActionBar` 上方、占列表区底部空间，不移动底部搜索栏内部控件）、`_aiAnswerPanel`（覆盖窗体下半部 `52%`）、`AiOutsideClickFilter`（`IMessageFilter` 拦截面板外 `WM_LBUTTONDOWN` 收起面板且不误触底层行全屏放映）、字体缩放与 `WM_DPICHANGED` 同步重排。
- **测试（`src/SlideKeeper.Viewer.Tests/`）**：
  - `src/SlideKeeper.Viewer.Tests/AiPanelTests.cs`（并在 `src/SlideKeeper.Viewer.Tests/Program.cs` 注册第 23 组测试与 `--xvfb-ai-smoke` 实时渲染冒烟入口）。
- **Core / Agent 零改动**：`SlideKeeper.Core`、`SlideKeeper.Agent` 及所有 `.csproj` 均未修改。

### 2. 状态机与核心实现要点
- **入口与异步加载**：点击任一「AI 解答」入口 → 调用 `AiPanelLogic.BeginOpen(filePath)`；首次或换课件进入 `Loading` 态（展示动态圆环与「正在看这份课件，马上说给你听……」），由 `AiPageLoadRunner` 在后台线程调用 `CoursewarePageExtractor.ExtractPages(filePath)` 并通过 `BeginInvoke` 回到 UI 线程执行 `CompletePageLoad`。
- **三条进入路径与按钮规则（`AiPanelLogic.ComputeActionButtons`）**：
  1. **选页路径**（分页非空 → `PickPage` 选第 `N` 页 → `Actions`）：范围行显示「正在问第 `N` 页」+「换一页」胶囊按钮；`讲讲这份课件`/`划重点` 启用且角标「整份」，`题目点拨`/`出题考考我` 启用且角标「第 `N` 页」。
  2. **整份路径**（分页非空 → `PickPage` 点「整份 →」→ `Actions`）：范围行显示「正在问整份」+「换一页」；`讲讲这份课件`/`划重点` 启用且角标「整份」，`题目点拨`/`出题考考我` **禁用灰态** 且角标「先选一页」（点击禁用卡片不跳转）。
  3. **不可分页路径**（`ExtractPages` 返回空 → 直接 `Actions`）：范围行显示「正在问整份」且**隐藏「换一页」**；四动作全部启用且角标全「整份」。
- **往返与收起记忆**：
  - `Actions` 点可用动作 → `Result` 态（展示「（占位）已点：{动作名} · {第 N 页/整份}」，同时显示顶部「‹ 返回」与底部预留追问条）；点「‹ 返回」回到 `Actions` 并隐藏追问条。
  - `Actions` 点「换一页」→ 回到 `PickPage` 且保留上次选中页高亮（浅底 + 强调色页码块 + GDI+ 矢量 `✓`）。
  - 点文件名行右侧大触控收起区、面板外列表/侧边栏区或空搜按 `Esc` → `Collapse()` 转为 `Closed` 并保留该课件状态；再次打开同一课件直接恢复至 `Actions` 态与原范围（`Loading` 中途收起则作废过期回调，下次重开重提）；换课件重新走打开加载流程。
- **老功能 1:1 保持**：点击行体全屏放映、逐行三按钮、时间四档、仅看答案、结果计数、多选/批量条、设置、字号切换（标准 `1.0×` / 大屏 `1.25×`）、底部提示条、横幅、使用说明及今日新增入口全部保持原行为。

### 3. 测试新增数、编译与实测结果
- **Clean Release 编译**：`/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental` 全工程 **0 Warning(s), 0 Error(s)**。
- **三套单元测试全量通过（Linux Mono 6.8.0.105）**：
  - `SlideKeeper.Viewer.Tests.exe`：**`PASS=789, FAIL=0`**（较既有基线 `646` 新增 **`+143`** 项断言，覆盖纯逻辑三条路径角标与禁用组合、状态转移、收起同/异课件记忆、无文字页文案、布局与字号下限、双皮肤色板、`AiPageLoadRunner` 线程与过期取消、`MainFormViewState` 快照及控件接线反射校验；退出码 `0`）。
  - `SlideKeeper.Core.Tests.exe`：**`PASS=675, FAIL=0`**（保持不下降，退出码 `0`）。
  - `SlideKeeper.Agent.Tests.exe`：**`PASS=530, FAIL=0`**（保持不下降，退出码 `0`）。
- **Xvfb 实时窗体冒烟（`xvfb-run -a mono ...`）**：
  - 原 `--xvfb-smoke`：**`XVFB_SMOKE_OK`**（退出码 `0`）。
  - 新增 `--xvfb-ai-smoke`：**`XVFB_AI_SMOKE_OK`**（退出码 `0`）。

### 4. 人工核对点结论（基于 Xvfb 实测与双皮肤截图自查）
1. **常驻条出现时底部栏不跳**：实测 `MainForm(1440×820)` 初始 `BottomActionBarPanel` 坐标与尺寸在选中行弹出 `AiSelectionBarPanel`（「已选：《三角函数复习》」+ 高 `>= 56px` 实心「AI 解答」）前后完全一致（0px 位移），底部搜索框与「今日新增 2 份」及列表区 `HintBarPanel` 位置均零跳动。
2. **三条进入路径角标/禁用与样机一致**：实测 `.pptx` 16 页课件选第 14 页后 4 卡片角标依次为「整份 / 第 14 页 / 第 14 页 / 整份」且全开；「整份 →」路径下「题目点拨 / 出题考考我」灰态禁用且角标「先选一页」；`.pdf` 不可分页课件直达 `Actions` 态、隐藏「换一页」且四卡全开角标全「整份」；第 16 页空正文显示灰字「（这页没有文字，点进去只能讲个大概）」，换一页返回后第 14 页保留浅底+实心页码+`✓` 高亮。
3. **双皮肤各开一次面板截图自查**：已在 Xvfb 下分别采集 `WarmPaper`（`warm_bar` / `warm_pickpage` / `warm_pickpage_highlighted` / `warm_pickpage_empty` / `warm_actions_page` / `warm_actions_whole` / `warm_result`）与 `Teal`（`teal_bar` / `teal_actions_page` / `teal_actions_unpaginatable`）整窗渲染图并逐张核对：
   - `Teal` 皮肤下呈青绿 `#0EA5A3` 全药丸描边行内钮与实心常驻钮、极浅青 `#F4FBFB`/`#DCEEEE`/`#EAF6F6` 面板层级；
   - `WarmPaper` 皮肤下呈陶土橙 `#C96442` 圆角矩形描边行内钮与实心常驻钮、暖纸 `#FAF1E3`/`#F0E2CC`/`#F3E8D8` 面板层级；
   - 经首次自查将 2×2 动作网格上下内边距及顶区行高微调紧凑后，820px 窗高下第二行动作卡底部留白充足，无裁剪或重叠，且通过 `MainFormViewState` 切换皮肤时已打开的 AI 面板可同步换肤并保留当前页范围。

### 5. 与设计稿的偏差及原因
1. **行内第 4 按钮「AI 解答」常驻每行右侧**：样机 `shot-1.png` 仅在选中行展示「AI 解答」，但因现有列表点击行体直接全屏放映且红线要求「老功能 1:1 不删改」，故在每行「编辑」「改科」「放映」后常驻第 4 个「AI 解答」按钮，使不愿触发放映的用户可直接点击打开面板，同时任一行点击（行体或按钮）均更新当前单选行以展示底部常驻条。
2. **双皮肤强调色延用既有 `AppTheme` 体系**：样机 CSS 单独使用了 `#2E8B9E`（蓝绿）与 `#C97A3D`（暖纸橙），本单为严格遵循「颜色走现有双皮肤主题系统、禁硬编码」，分别采用现有 `AppTheme.Teal` 主强调色 `#0EA5A3` / `#0B8683` 与 `AppTheme.WarmPaper` 主强调色 `#C96442` / `#B2553A`，保证新面板与既有侧边栏、放映按钮、搜索框视觉完全一致。
3. **占位图标、动效与无文字页文案**：按 Muse 审查调整点与派工单，四动作按钮左侧使用纯色圆角块+单字（`讲/拨/题/重`）、勾选 `✓` 与收起 `▾` 使用 GDI+ 矢量绘制（零 emoji 防老系统方框），无文字页采用「（这页没有文字，点进去只能讲个大概）」，面板采用即时显隐切换（未加 200ms 滑动动画以保障低配教室机流畅度），追问标签条本单仅作结果态显隐预留，正式结果卡与真接口留待单4/单5 接入。

---

## 清理小单：删除每日计数（`docs/DISPATCH_V2_CLEANUP_NOCOUNT.md`）

### 1. 清理背景与删除清单
- **背景**：2026-12-02 用户决定撤掉「AI 解答」的每日计数限制（一间教室试点、不需要本机次数限制）；单2 的缓存（`AiAnswerCacheManager`）与设备 ID（`DeviceIdProvider`）完整保留。
- **删除文件**：
  - `src/SlideKeeper.Core/AiUsageCounter.cs`
  - `src/SlideKeeper.Core/Models/AiUsageDay.cs`
- **测试清理与零改动边界**：
  - `src/SlideKeeper.Core.Tests/AiFoundationTests.cs`：移除计数测试方法 `TestUsageCounterDailyLimitRolloverAndResilience` 及其调用与类注释中的 `AiUsageCounter` 提及（净减 `21` 项断言），缓存（`AiAnswerCacheManager`）与设备 ID（`DeviceIdProvider`）测试原样保留。
  - `src/SlideKeeper.Core.Tests/Program.cs` 中计数测试非独立注册组（与缓存、设备 ID 共用第 24 组 `AiFoundationTests.RunAll`），故 `Program.cs`、Core 其余代码、Agent、Viewer 与 App 均零改动。
- **全仓 grep 核验**：对 `AiUsageCounter`、`AiUsageDay`、`TryConsume`、`GetRemaining`、`ai-usage` 进行全仓检索，除 `docs/` 与本文件说明外，全部源码与测试代码中零残留引用。

### 2. 编译与回归验证结果
- **Clean Release 编译**：`/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental` 全工程 **0 Warning(s), 0 Error(s)**。
- **三套单元测试全量通过（Linux Mono 6.8.0.105）**：
  - `SlideKeeper.Core.Tests.exe`：**`PASS=654, FAIL=0`**（较删除前 `675` 净减 `21` 项，退出码 `0`）
  - `SlideKeeper.Agent.Tests.exe`：**`PASS=530, FAIL=0`**（保持 `530`，退出码 `0`）
  - `SlideKeeper.Viewer.Tests.exe`：**`PASS=789, FAIL=0`**（保持 `789`，退出码 `0`）

---

## 单4：Viewer 四种结果卡 + 追问标签 + 五状态（`docs/DISPATCH_V2_STAGE4_CARDS.md`）

### 1. 实现清单
- **新增（`src/SlideKeeper.Viewer/`）**：
  - `src/SlideKeeper.Viewer/AiAnswerDataContract.cs`：定义结果种类枚举 `AiAnswerOutcomeKind`（`Ok` / `Offline` / `Quota` / `Failed`）、追问变体定义 `AiFollowUpVariants`（`followup-rephrase` / `followup-example` / `followup-detail`）、请求/响应契约模型 `AiAnswerRequest` / `AiAnswerProviderResult`、提供者接口 `IAiAnswerProvider`、纯逻辑组装器 `AiAnswerRequestBuilder` 以及按单5 契约 JSON 供数的《三角函数》假数据提供者 `FakeAiAnswerProvider`（讲解 3 段、点拨三层、出题 2 题各 4 选项/答案/解析、划重点 3 条 + 易错 2 条，均含三种追问变体文案）。
  - `src/SlideKeeper.Viewer/AiAnswerResultParser.cs`：纯逻辑解析类 `AiAnswerResultParser` 与强类型结果 `AiAnswerParsedResult` / `AiQuizQuestion` / `AiParsedResultKind`（`Explain` / `Hint` / `Quiz` / `KeyPoints` / `Failed`）；内置零依赖 RFC 8259 严格 JSON 解析器与递归深度保护，含 `BuildFollowUpContextSummary`（截断上限 `2000` 字符）。
  - `src/SlideKeeper.Viewer/AiAnswerLoadRunner.cs`：后台线程询问协调器（`ThreadPool.QueueUserWorkItem` + `BeginInvoke` 回 UI 线程 + `generation` 令牌防过期覆盖/取消等待）。
  - `src/SlideKeeper.Viewer/AiResultControls.cs`：新增 `BackLinkControl`（提取为独立顶层内部控件）、追问标签条 `AiFollowUpBarControl`（三枚空心胶囊 `换个说法再讲` / `举个例子` / `讲得再细一点`，高 `>= 48px` 等比、字号 `20pt`）、结果视图容器 `AiResultViewControl` 与可滚动画布 `ResultBodyCanvas`（实现讲解卡、点拨三层折叠卡、出题作答卡、划重点与易错暖黄区、五状态视图与 GDI+ 矢量状态图标、中文按宽折行测量与滚轮/触控拖拽滚动）。
- **改动（`src/SlideKeeper.Viewer/`）**：
  - `src/SlideKeeper.Viewer/AppTheme.cs`：在 `CreateTealTheme()` 与 `CreateWarmPaperTheme()` 补充点拨三层渐变底色/色条/弱化文本、出题对错/禁用/解析底色（无红色）、划重点徽标与易错暖黄区、缓存角标及状态图标等语义色板。
  - `src/SlideKeeper.Viewer/AiPanelLogic.cs`：新增 `AiResultPhase`（`None` / `Loading` / `Slow` / `Ready` / `Offline` / `Quota` / `Failed`）、`AiPanelViewSnapshot` 结果态与作答/折叠状态快照、结果头部小标 `ResultHeaderTitle`（`{动作名} · {第 N 页/整份}`）、独立缓存标记 `IsResultFromCache`、网慢/完成/追问/重试/折叠/作答/下一题纯逻辑状态转移及 `AiPanelLayoutHelper` 追问条与选项布局参数。
  - `src/SlideKeeper.Viewer/AiAnswerPanel.cs`：移除单3 占位控件 `ResultPlaceholderControl` 与 `FollowUpReserveBar`，接入 `IAiAnswerProvider`（默认 `FakeAiAnswerProvider`）、`AiAnswerLoadRunner`、7 秒网慢定时器 `_slowTimer`（`SlowNetworkThresholdMs = 7000`）、外部注入缓存标记与缓存角标控制接口、`AiResultViewControl` 与 `AiFollowUpBarControl`。
- **测试（`src/SlideKeeper.Viewer.Tests/`）**：
  - 新增 `src/SlideKeeper.Viewer.Tests/AiResultTests.cs` 并在 `src/SlideKeeper.Viewer.Tests/Program.cs` 注册为第 24 组测试；更新 `src/SlideKeeper.Viewer.Tests/AiPanelTests.cs` 中单3 占位断言并扩展 `--xvfb-ai-smoke` 覆盖双皮肤单4 全流程渲染验证。
- **Core / Agent / 全部 `.csproj` 零改动**：`SlideKeeper.Core`、`SlideKeeper.Agent`、所有 `.csproj` 及原有入口/选页/动作页/老功能均保持 1:1 不变。

### 2. 解析层与状态机要点
- **解析层降级原则（`AiAnswerResultParser.Parse`）**：全路径不抛异常。校验根对象、必填 `type` 及各型字段类型/非空约束：`explain` 需非空 `paragraphs` 字符串数组；`hint` 需 `step1` / `step2` / `conclusion` 全非空；`quiz` 需非空 `questions` 且每题含非空 `stem`、`options`（`2..26` 个非空串）、严格整数且不越界的 `answerIndex` 与非空 `explain`；`keypoints` 需非空 `points` 字符串数组，`pitfalls` 可省略/为空/数组（非数组或含非字符串元素判失败）。坏 JSON、尾随垃圾、深度超限（`> 64`）、缺字段或未知 `type` 一律返回 `AiParsedResultKind.Failed`。
- **Result 子状态机与防过期**：`SelectAction` 进入 `AiPanelState.Result` 时重置为 `AiResultPhase.Loading` 并隐藏追问条，启动 `7s` `_slowTimer` 与后台 `AiAnswerLoadRunner`。
  - 超过 `7s` 仍在同一 `generation` 的 `Loading` 时转 `AiResultPhase.Slow`，追加「有点慢，再等等」与「换个方式再试」（点击后 `CancelPending` 递增令牌并退回 `Actions`）。
  - 异步返回后按 `AiAnswerOutcomeKind` 路由：`Ok` 经 `AiAnswerResultParser` 成功则进入 `Ready`（显示追问条及由独立参数控制的右上缓存角标「之前问过，离线也能看」），解析失败或 `Failed` 进入兜底「这次没答好，再试一次」+「重新试试」；`Offline` 显示「网络好像断了，连不上」+「重新试试」；`Quota` 显示「今天的额度用完啦，明天再来问」；`Offline` / `Quota` 在外部注入「该课件有缓存」标记（默认 `false`）为真时另显示「看看以前的回答」（本单点击回动作页，**单5 接入真缓存记录查询与展示**）。
  - 追问点击携同动作类型、`variant` 与上轮纯文本摘要重新进入 `Loading` → `Ready` 替换当前卡，可连续多轮追问；`Offline` / `Failed` 点「重新试试」原样重发当前动作与 `variant`；「‹ 返回」始终取消挂起请求并退回 `Actions`。

### 3. 测试新增数、编译与实测结果
- **Clean Release 编译**：`/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental` 全工程 **0 Warning(s), 0 Error(s)**。
- **三套单元测试全量通过（Linux Mono 6.8.0.105）**：
  - `SlideKeeper.Viewer.Tests.exe`：**`PASS=1042, FAIL=0`**（较单3 基线 `789` 净增 **`+253`** 项断言，覆盖四型正常解析、31 种坏输入降级、Fake 提供者 4 动作 × 4 变体、Result 子状态机、点拨三层折叠、出题作答/锁定/小结、多轮追问与重试、后台线程与令牌取消、字号/选项 ≥64px/胶囊 ≥48px/840px 大字号不重叠、双皮肤色板与请求上下文 2000 字截断；退出码 `0`）。
  - `SlideKeeper.Core.Tests.exe`：**`PASS=654, FAIL=0`**（与基线 `654` 持平，退出码 `0`）。
  - `SlideKeeper.Agent.Tests.exe`：**`PASS=530, FAIL=0`**（与基线 `530` 持平，退出码 `0`）。

### 4. Xvfb 冒烟结论（`xvfb-run -a mono ...`）
- 原 `--xvfb-smoke`：**`XVFB_SMOKE_OK`**（退出码 `0`）。
- 扩展 `--xvfb-ai-smoke`：**`XVFB_AI_SMOKE_OK`**（退出码 `0`），在 `WarmPaper` 与 `Teal` 双皮肤 `1440×820` 窗体下完成实时渲染并逐张核查截屏：
  - **四种结果卡**：讲解 3 段、点拨默认第 1 层展开与第 2/3 层折叠及展开后三层由深到浅视觉退隐、出题第 1 题答错（橙底「你选的」无红色 + 绿框 ✓「正确答案」+ 原文解析 +「下一题」按钮）与第 2 题答对（绿框 ✓「答对了」+「这一组 2 题，答对 1 题」）、划重点 1/2/3 圆片徽标 + 暖黄「容易踩的坑」+ 右上「之前问过，离线也能看」角标均渲染清晰、无裁剪与重叠。
  - **追问与五状态**：底部「还可以」+ 三枚 `>= 48px` 空心胶囊排列不重叠，追问替换当前卡正常；`Slow`（50ms 测试阈值触发真实 WinForms `Timer` 显示「有点慢，再等等」+「换个方式再试」）、`Offline`、`Quota`（含默认隐藏与注入显示「看看以前的回答」切换）、`Failed` 居中排版与矢量图标无方框/无裁剪。

### 5. 与设计稿的偏差及说明
1. **顶部小标合并在结果返回行（窄屏自动双行）**：为在 `820px` 窗高（面板 `52%` 高约 `426px`）下给结果卡正文留足纵向空间，在宽屏（如 `1440px`）下将「‹ 返回」、小标「{动作名} · {第 N 页/整份}」、题序「第 X 题 / 共 Y 题」与缓存角标排入单行顶栏；窄窗或大字号排不下时自动折成两行，避免重叠。
2. **「看看以前的回答」入口本单先回动作页**：按派工单要求，外部「该课件有缓存」标记默认 `false`，为 `true` 时在 `Offline` / `Quota` 视图显示「看看以前的回答」并置为回动作页（同时暴露 `ViewCachedHistoryRequested` 事件，留待单5 接入 `AiAnswerCacheManager` 真实历史回答调阅）。
3. **无 emoji 全自绘矢量与局部文本折行**：出题对错（`✓`/`×`）、折叠箭头（`▾`/`▴`）、断网信号、月牙限额与重试提示均采用 GDI+ 矢量绘制，并采用按宽二分测宽折行以兼容 Linux Mono 与 Windows 教室老系统。

---

## 单5b：客户端接真接口 + 缓存联动（`docs/DISPATCH_V2_STAGE5B_CLIENT.md`）

### 1. 新增与改动文件清单
- **新增（`src/SlideKeeper.Viewer/`）**：
  - `src/SlideKeeper.Viewer/HttpAiAnswerProvider.cs`：
    - `IAiHttpTransport` / `AiHttpTransportResponse` 与 `WebRequestAiHttpTransport`（`HttpWebRequest` POST JSON，`ContentType = "application/json"`，`Timeout = 60000`，强制开启 `SecurityProtocolType.Tls12` 并按 `WebExceptionStatus` / `SocketException` 区分断网与超时）。
    - `AiTutorRequestPayload` / `AiTutorScopePayload`（`[DataContract]` / `[DataMember]` 契约模型，零 `Dictionary`）与纯逻辑组装器 `AiTutorPayloadBuilder`：支持选页（`CoursePage.Text`）、整份（各页 `FirstLine` 拼接「第N页：……」大纲）、不可分页（空 `pageText`）三种范围及 `9000` 字符截断、`2000` 字符上下文截断；选页且 `LargestImageEntryName` 非空时通过 `CoursewarePageExtractor.ExtractEntryBytes(..., 4MB)` + `System.Drawing` 缩放并转 JPEG（质量 `80`）+ base64（超 `950000` 字符依次降宽 `1280 → 960 → 720`，任一步失败静默无图发送；整份不带图）。
    - `HttpAiAnswerProvider : IAiAnswerProvider`：端点常量 `DefaultEndpoint = "https://azhe-proxy.netlify.app/api/tutor"`，集成 `DeviceIdProvider.GetOrCreate(configDir)`、可注入传输层，并完成四路响应映射（HTTP 200 且合法 JSON 响应 → `Ok(响应原文)`；HTTP 429 或含 `"error":"quota"` → `Quota()`；网络/DNS/Socket 失败 → `Offline()`；其余 400/5xx/超时/坏响应 → `Failed()`），全路径不抛异常、不含任何 API 密钥。
  - `src/SlideKeeper.Viewer/CachingAiAnswerProvider.cs`：
    - `CachingAiAnswerProvider : IAiAnswerProvider`：按「`FileFingerprintHelper` 文件指纹 + 页码（选页=`PageNumber`，整份=`0`）+ `ActionKey` + 归一化 `Variant`」查写 Core `AiAnswerCacheManager`；命中直接返回 `Ok(ResponseJson, fromCache: true)`；未命中调 inner，仅 `Ok` 时写入缓存（`CreatedAt` 为 `yyyy-MM-dd HH:mm:ss`，`ModelUsed = null`）；指纹计算或缓存读写异常一律静默降级直调 inner。
    - `AiHistoryCacheHelper`：封装 `HasAnyForFile`（真实查询 `AiAnswerCacheManager.HasAnyForFile(指纹)`）与 `TryLoadRecordForHistory`（优先匹配当前键，未中则回退加载同文件可用历史缓存记录）。
- **改动（`src/SlideKeeper.Viewer/`）**：
  - `src/SlideKeeper.Viewer/AiAnswerDataContract.cs`：`AiAnswerProviderResult` 新增向后兼容 `FromCache` 属性与 `Ok(string, bool)` 重载；`AiAnswerRequestBuilder.Build` 转发 `logic.CurrentSubject`。
  - `src/SlideKeeper.Viewer/AiPanelLogic.cs`：新增 `CurrentSubject`（及 `BeginOpen(filePath, subject)`、`AiPanelViewSnapshot` 换肤保持）、`TryParseActionKey` 与 `LoadCachedRecord(AiAnswerRecord)`（按历史记录自身 `Action` 与页范围切换头部并置 `IsResultFromCache = true`）；`CompleteAnswerLoad` 联动 `result.FromCache`。
  - `src/SlideKeeper.Viewer/AiAnswerPanel.cs`：默认提供者由 `FakeAiAnswerProvider` 切换为 `CachingAiAnswerProvider(new HttpAiAnswerProvider(...))`；注入真实 `AiHistoryCacheHelper.HasAnyForFile`；`ViewCachedHistoryFromUi()` 优先加载当前键缓存记录渲染，未命中则加载同文件任意一条有效缓存并按其自身动作显示头部；`OpenForSlide` 透传 `SlideItem.Subject`。
  - `src/SlideKeeper.Viewer/ViewerConfigLoader.cs` & `src/SlideKeeper.Viewer/MainForm.cs`：新增 `ViewerConfigLoader.ResolveConfigDir` 与 `MainForm.ResolveAiConfigDir()`，使 `MainForm` 构造与运行期均与课件库 `_Config` 目录保持一致，并将真实链接入 `AiAnswerPanel`（`FakeAiAnswerProvider` 仅保留给单元测试与冒烟）。
- **测试（`src/SlideKeeper.Viewer.Tests/`）**：
  - 新增 `src/SlideKeeper.Viewer.Tests/AiClientStage5bTests.cs` 并在 `src/SlideKeeper.Viewer.Tests/Program.cs` 注册第 25 组测试；在 `src/SlideKeeper.Viewer.Tests/AiPanelTests.cs` 的 `--xvfb-ai-smoke` 补充默认提供者链校验与真实落盘缓存后的「看看以前的回答」冒烟步骤。
- **Core / Agent / 全部 `.csproj` 零改动**：`SlideKeeper.Core`、`SlideKeeper.Agent` 及所有 `.csproj` 均未修改。

### 2. 验证结果（Linux Mono 6.8.0.105 + .NET 8 SDK Release 编译）
- **Clean Release 编译**：`/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental` 全工程 **0 Warning(s), 0 Error(s)**。
- **三套单元测试全量通过**：
  - `SlideKeeper.Viewer.Tests.exe`：**`PASS=1166, FAIL=0`**（较单4 基线 `1042` 净增 **`+124`** 项断言，覆盖三种范围 payload 组装与 9000/2000 字截断、`1280 → 960 → 720 → null` 图片降级纯逻辑与真实 PPTX 缩放 JPEG 提取/坏图无图降级、HTTP 四路映射（200/429/error:quota/网络异常/超时/400/5xx/坏响应，全部注入假传输不打真网）、`CachingAiAnswerProvider` 命中/未命中/页&动作&变体&指纹分键/非 Ok 不写/异常降级，以及「看看以前的回答」优先当前键与跨页跨动作历史加载；退出码 `0`）。
  - `SlideKeeper.Core.Tests.exe`：**`PASS=654, FAIL=0`**（与基线 `654` 持平，退出码 `0`）。
  - `SlideKeeper.Agent.Tests.exe`：**`PASS=530, FAIL=0`**（与基线 `530` 持平，退出码 `0`）。
- **Xvfb 实时窗体冒烟（`xvfb-run -a mono ...`）**：
  - `--xvfb-smoke`：**`XVFB_SMOKE_OK`**（退出码 `0`）。
  - `--xvfb-ai-smoke`：**`XVFB_AI_SMOKE_OK`**（退出码 `0`；验证 `MainForm` 默认 `CachingAiAnswerProvider(HttpAiAnswerProvider)` 构造不报错、面板正常打开及真实缓存记录在断网态通过「看看以前的回答」按自身 `Hint` 与第 5 页正确渲染头部与缓存角标）。
- **线上端点说明**：按派工单说明，服务端 `/api/tutor` 尚未部署上线，本单未调用线上端点，端到端联调待服务端部署后另行验收。

---

## 收尾单：端点切换 Vercel + 版本号 2.0 + 打包文案（`docs/DISPATCH_V2_FINAL.md`）

### 1. 服务端部署与联调事实
- **生产端点**：`https://slidekeeper-tutor.vercel.app/api/tutor`（Vercel 部署，域名 `slidekeeper-tutor.vercel.app`）
- **服务端仓库与环境变量**：GitHub 仓库 `Evanescia0721/slidekeeper-tutor`，环境变量 `TUTOR_GEMINI_KEY` 已配置。
- **Muse 端到端实测通过五项**：四动作（讲讲这份课件 / 题目点拨 / 出题考考我 / 划重点）+ 带图请求 + 坏 `action` 返回 `400` 均经 Muse curl 实测通过。

### 2. 客户端与随包文件改动清单
- **端点常量切换**：
  - `src/SlideKeeper.Viewer/HttpAiAnswerProvider.cs`：`DefaultEndpoint` 改为 `https://slidekeeper-tutor.vercel.app/api/tutor`。
  - `src/SlideKeeper.Viewer.Tests/AiClientStage5bTests.cs`：同步更新 `DefaultEndpoint` 断言期望值为 `https://slidekeeper-tutor.vercel.app/api/tutor`。
  - 其余客户端代码与逻辑未改动。
- **程序集版本号升至 `2.0.0.0`**：
  - 全部 7 个项目的 `Properties/AssemblyInfo.cs`（`SlideKeeper.Core` / `SlideKeeper.Core.Tests` / `SlideKeeper.Agent` / `SlideKeeper.Agent.Tests` / `SlideKeeper.App` / `SlideKeeper.Viewer` / `SlideKeeper.Viewer.Tests`）中 `AssemblyVersion` 与 `AssemblyFileVersion` 统一由 `1.6.2.0` 改为 `2.0.0.0`。
- **打包文案更新（UTF-8 BOM + CRLF 保持）**：
  - `release/SlideKeeper/version.txt`：`版本号` 改为 `2.0`、`构建日期` 改为 `2026-12-02`；在「v1.6.2 专项修复」段前新增「v2.0 新增：AI 解答」大白话说明（选中课件点底部「AI 解答」→ 四动作 / PPT 先选页 / 本机缓存离线看 / 经互联网向谷歌模型提问且仅发文字与该页图片、不发个人信息 / 断网与当日额度用完提示），并同步更新末尾测试通过数。
  - `release/SlideKeeper/安装说明.txt`：标题行 `v1.6.2` 改为 `v2.0`；在「五、日常怎么用」新增「3. 用 AI 解答看课件和讲题」小节（怎么打开、四个按钮各干什么、需联网与本机缓存说明，原第 3 项顺延为第 4 项）。

### 3. 编译、测试与残留核查结果
- **Clean Release 编译**：`/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental` 全工程 **0 Warning(s), 0 Error(s)**。
- **三套单元测试全量通过（Linux Mono 6.8.0.105）**：
  - `SlideKeeper.Core.Tests.exe`：`=== 测试汇总: PASS=654, FAIL=0 ===`（退出码 `0`）
  - `SlideKeeper.Agent.Tests.exe`：`=== 测试汇总: PASS=530, FAIL=0 ===`（退出码 `0`）
  - `SlideKeeper.Viewer.Tests.exe`：`=== 测试汇总: PASS=1166, FAIL=0 ===`（退出码 `0`）
- **Xvfb 实时窗体冒烟（`xvfb-run -a mono ...`）**：
  - `--xvfb-smoke`：**`XVFB_SMOKE_OK`**（退出码 `0`）
  - `--xvfb-ai-smoke`：**`XVFB_AI_SMOKE_OK`**（退出码 `0`）
- **残留 grep 核查**：`src/`（全部源码与测试代码）及 `release/` 中原 tutor 端点地址已清零（仅 `docs/` 历史派工单与本文件「单5b」历史记录节保留原记录；笔友相关的 `azhe-proxy` 其他路径未动）。

---

## v2.1 客户端单A：底部输入条 + 契约扩展 + 会话保留（`docs/DISPATCH_V21_CLIENT_A.md`）

### 1. 新增与改动文件清单（仅 `src/SlideKeeper.Viewer/` 与 `src/SlideKeeper.Viewer.Tests/`）
- **新增（`src/SlideKeeper.Viewer/`）**：
  - `src/SlideKeeper.Viewer/AiInputBarControl.cs`：
    - 参照 `SearchBoxControl` 实现 `AiInputBarControl`（自绘圆角容器 + 内嵌无边框单行 `CueTextBox`）及纯逻辑布局辅助 `AiInputBarLayoutHelper`。
    - 规格：`MaxLength = 300`、输入区 20pt 基准字号与逻辑高度 `>= 60px`、右侧主色「提问」按钮 `>= 124×56px`（20pt Bold）、输入非空时文本右端 `40×40` 清空 `×` 热区；双皮肤全部走 `AppTheme` AI 面板语义色板，字号与间距走 `FontManager`。
    - 交互契约：提供 `SubmitRequested(string)`、`DraftTextChanged` 事件，读写 `DraftText`、只读 `InputHasFocus`、`SetPlaceholder(string)`、`SetEnabled(bool)` 与 `DefocusInput()`；在 `CueTextBox.ProcessCmdKey` 拦截并吞掉 `Enter`（触发 `SubmitRequested`）与 `Esc`（有字先清空、无字则失焦），不穿透至 `MainForm` 的 `KeyPreview`/Esc 收起逻辑。
- **改动（`src/SlideKeeper.Viewer/`）**：
  - `src/SlideKeeper.Viewer/AiAnswerDataContract.cs`：新增 `AiHistoryTurn { Q, A }`；`AiAnswerRequest` 新增 `Question`、`FollowUpSource`、`TurnIndex`（缺省 1）、`History`、`WantSuggestions`（缺省 true），`ActionKey` 对 `FreeAsk` 返回 `"freeask"`；`FakeAiAnswerProvider` 支持 `FreeAsk`（返回含 `paragraphs` + `takeaway` + 3 条 `suggestedFollowUps` 的合法 JSON）；`AiAnswerRequestBuilder.Build` 组装 `FreeAsk` 请求（`FollowUpSource="typed"`、`TurnIndex`、`History` 传空列表占位并注明由单B 组装）。
  - `src/SlideKeeper.Viewer/AiAnswerResultParser.cs`：`AiParsedResultKind` 新增 `FreeAsk = 5`；`AiAnswerParsedResult` 新增 `Takeaway` 与 `SuggestedFollowUps`；`Parse` 支持 `type:"freeask"`（校验 `paragraphs` ≥ 1 条非空并解析可选 `takeaway`），同时全类型顶层容错解析 `suggestedFollowUps`（缺失/null/非数组/坏元素/超长均安全降级截断，绝不连带判主结果失败）；`BuildFollowUpContextSummary` 补充 `FreeAsk` 摘要。
  - `src/SlideKeeper.Viewer/HttpAiAnswerProvider.cs`：新增 `AiTutorHistoryTurnPayload`；`AiTutorRequestPayload` 追加 Order 11~15（`question`、`followUpSource`、`turnIndex`、`history`、`wantSuggestions`），老动作保持空串 / `null` / `1` / `true`；`AiTutorPayloadBuilder.BuildPayload` 实现 `question` 截 300 字、`history` 最多取最近 3 条（`q` 截 150 字、`a` 截 400 字、总长超 1800 字从最旧丢弃）。
  - `src/SlideKeeper.Viewer/CachingAiAnswerProvider.cs`：对 `AiActionKind.FreeAsk` 直接透传至 `inner`，不读不写本地缓存。
  - `src/SlideKeeper.Viewer/AiPanelLogic.cs`：`AiActionKind` 新增 `FreeAsk = 4`，`TryParseActionKey` 支持 `"freeask"`，`ResolveActionEffectiveScopeLabel` 让选页 `FreeAsk` 头部显示页码；新增 `DraftText`、`CurrentFreeAskQuestion`、`TurnIndex`、`InputValidationMessage`、`ShowInputBar`、`IsInputBarEnabled`、`InputPlaceholderText`、`TryBeginFreeAsk(string)`；`Collapse()` 在 Result 非加载态时挂起当前会话（保留文件、范围、动作、结果、轮次与草稿），`BeginOpen` 打开同一文件有挂起会话时直接恢复至 Result 态并回填草稿，打开不同文件或显式点「‹ 返回」「换一页」按现有逻辑重置；同步更新 `AiPanelViewSnapshot` 支持换肤保持。
  - `src/SlideKeeper.Viewer/AiResultControls.cs`：`LayoutPass` 将 `AiParsedResultKind.FreeAsk` 路由至 `LayoutExplainCard` 渲染路径，并在 `Takeaway` 非空时于段落下方渲染主题化结论条（老动作无变化）。
  - `src/SlideKeeper.Viewer/AiAnswerPanel.cs`：输入条停靠面板最底部（仅 `Actions` 与 `Result` 态可见，`PickPage`/初载 `Loading` 隐藏，`Result Loading/Slow` 可见但禁用），同步三态占位文案；新增错误风格行内提示条 `AiInputNoticeBarControl`，Trim 不足 2 字符时拦截并提示「再多写两个字让我看明白哦」。
  - `src/SlideKeeper.Viewer/MainForm.cs`：更新 `AiOutsideClickFilter` 与新增 `ResolveOutsideMouseDownAction` / `DecideOutsideClickOutcome`：输入条有焦点时第一下外部点击仅调用 `DefocusInput()` 失焦不收面板，无焦点时按现有逻辑收起并挂起会话；`OnKeyDown` 同步防 `Esc` 穿透。
- **测试（`src/SlideKeeper.Viewer.Tests/`）**：
  - 新增 `src/SlideKeeper.Viewer.Tests/AiV21ClientATests.cs` 并在 `src/SlideKeeper.Viewer.Tests/Program.cs` 注册第 26 组测试；在 `src/SlideKeeper.Viewer.Tests/AiPanelTests.cs` 的 `--xvfb-ai-smoke` 增加双皮肤输入条几何、不足 2 字提示、Loading 禁用、FreeAsk 渲染、Enter/Esc、外部点击失焦不收面板、挂起恢复与底部栏不动校验。
- **零改动核查**：`SlideKeeper.Core`、`SlideKeeper.Agent`、全部 `.csproj` 与服务端文件均未改动。

### 2. 验证结果（Linux Mono 6.8.0.105 + .NET 8 SDK Release 编译）
- **Clean Release 编译**：`/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental` 全工程 **0 Warning(s), 0 Error(s)**。
- **三套单元测试全量通过**：
  - `SlideKeeper.Core.Tests.exe`：`=== 测试汇总: PASS=654, FAIL=0 ===`（与基线 `654` 持平，退出码 `0`）
  - `SlideKeeper.Agent.Tests.exe`：`=== 测试汇总: PASS=530, FAIL=0 ===`（与基线 `530` 持平，退出码 `0`）
  - `SlideKeeper.Viewer.Tests.exe`：`=== 测试汇总: PASS=1317, FAIL=0 ===`（较基线 `1166` 净增 **`+151`** 项断言，退出码 `0`）
- **Xvfb 实时窗体冒烟（`xvfb-run -a mono ...`）**：
  - `--xvfb-smoke`：**`XVFB_SMOKE_OK`**（退出码 `0`）
  - `--xvfb-ai-smoke`：**`XVFB_AI_SMOKE_OK`**（退出码 `0`）

---

## v2.1 客户端单B：多轮卡片流 + 问条 + 猜你想问 + 历史组装（`docs/DISPATCH_V21_CLIENT_B.md`）

### 1. 新增与改动文件清单（仅 `src/SlideKeeper.Viewer/` 与 `src/SlideKeeper.Viewer.Tests/`）
- **改动（`src/SlideKeeper.Viewer/`）**：
  - `src/SlideKeeper.Viewer/AppTheme.cs`：`AppTheme.Teal` 与 `AppTheme.WarmPaper` 双皮肤补充问条与次色徽标语义色板（`AiAskStripBackground`、`AiAskStripBorder`、`AiAskBadgeBackground`、`AiAskBadgeText`）。
  - `src/SlideKeeper.Viewer/AiAnswerDataContract.cs`：`AiFollowUpVariants` 新增 `"猜你想问"`（`SuggestedPrefixLabel`）与 `GetLabel`；新增纯函数组装器 `AiHistoryAssembler`（截取最近 3 轮已完成问答，按卡型限制 `a` 在 400 字内并保留 `takeaway`；`Hint` 严格只拼已展开层且带层名、零未展开泄题；`Quiz` 严格只拼当前题且未作答仅带题干、作答后才带学生选择+正确答案+解析）；接入 `AiAnswerRequestBuilder.Build` 按真实已完成轮次输出 `History` 与 `TurnIndex`。
  - `src/SlideKeeper.Viewer/AiPanelLogic.cs`：新增 `AiTurnKind`、`AiFollowUpRowMode`、`AiFollowUpBarOption`、`AiFollowUpRowSpec`、`AiCardInteractionState`、`AiSessionTurn`；会话状态机由单结果扩展为最多 6 轮列表（`MaxSessionTurns = 6`），保留第 1 轮四动作无问条规则与每轮独立 `CardState`（非复制）；追问胶囊点击全部追加新一轮（猜测走 `suggested`，罐头走 `preset`）；达 6 轮上限后禁用输入框、隐藏追问胶囊排并显示 `TurnLimitReachedMessage`；挂起恢复同课件保留原 6 轮与禁用态，切换文件或显式「‹ 返回」「换一页」重置；同步更新 `AiPanelViewSnapshot` 与 `AiPanelLayoutHelper`（16px 块间距、26×26 问字徽标、20pt 两行省略问条、48px/20pt 追问胶囊与窄宽度等比钳制）。
  - `src/SlideKeeper.Viewer/AiResultControls.cs`：`AiFollowUpBarControl` 复用 3 个池化胶囊并支持 `BindSpec(AiFollowUpRowSpec)`、`SuggestedFollowUpRequested` 与 `FollowUpRequested` 双路分发（胶囊超宽钳制时重置 `MinimumSize` 避免顶破父容器宽，交由 `EndEllipsis` 省略）；`ResultBodyCanvas` 改为全宽单列多轮卡片流，按块缓存排版与增量刷新、`OnPaint` 严格 0 次文本/布局测算、视口 ± 一屏缓冲裁剪、第 2+ 轮结果到达后滚动定位至新问条顶部、加载中末尾追加占位卡且不清前文、每卡独立缓存角标与带滚动偏移换算的跨轮点击命中分发。
  - `src/SlideKeeper.Viewer/AiAnswerPanel.cs`：接入 `SuggestedFollowUpRequested`、按轮次索引分发的 Hint/Quiz 交互事件、多模式滚动指令（`AiResultScrollMode`）、`AiFollowUpBarControl.BindSpec` 与 6 轮上限底部 `WordBreak` 提示条（`AiInputNoticeBarControl.SetNotice`）。
- **测试（`src/SlideKeeper.Viewer.Tests/`）**：
  - 新增 `src/SlideKeeper.Viewer.Tests/AiV21ClientBTests.cs` 并在 `src/SlideKeeper.Viewer.Tests/Program.cs` 注册第 27 组无头单元测试（多轮追加与 6 轮上限/挂起恢复、`AiHistoryAssembler` 全卡型摘要与防泄题/防剧透红线、猜测追问与罐头回退、`AppTheme` 双皮肤色板与布局常量/控件反射契约）；控件流缓存裁剪与带滚动偏移多轮命中测试收口于 `AiV21ClientBTests.RunXvfbControlChecks()` 并在 `--xvfb-ai-smoke` 执行。
  - 在 `src/SlideKeeper.Viewer.Tests/AiPanelTests.cs` 的 `--xvfb-ai-smoke` 补充 `VerifyV21ClientBInSmoke` 与 `AiV21ClientBTests.RunXvfbControlChecks()`，在 `WarmPaper` 与 `Teal` 双皮肤及 `1.25x` 大字号下实测多轮卡片流、问条、猜你想问、回退罐头、第 1 轮独立折叠防泄题、6 轮上限与挂起恢复、块缓存 0 绘制测算与视口裁剪。
- **零改动核查**：`SlideKeeper.Core`、`SlideKeeper.Agent`、全部 `.csproj` 与服务端文件均未改动。

### 2. 验证结果（Linux Mono 6.8.0.105 + .NET 8 SDK Release 编译）
- **Clean Release 编译**：`/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental` 全工程 **0 Warning(s), 0 Error(s)**。
- **三套单元测试全量通过**：
  - `SlideKeeper.Core.Tests.exe`：`=== 测试汇总: PASS=654, FAIL=0 ===`（与基线 `654` 持平，退出码 `0`）
  - `SlideKeeper.Agent.Tests.exe`：`=== 测试汇总: PASS=530, FAIL=0 ===`（与基线 `530` 持平，退出码 `0`）
  - `SlideKeeper.Viewer.Tests.exe`：`=== 测试汇总: PASS=1449, FAIL=0 ===`（较基线 `1317` 净增 **`+132`** 项断言，退出码 `0`）
- **Xvfb 实时窗体冒烟（`xvfb-run -a mono ...`）**：
  - `--xvfb-smoke`：**`XVFB_SMOKE_OK`**（退出码 `0`）
  - `--xvfb-ai-smoke`：**`XVFB_AI_SMOKE_OK`**（退出码 `0`）

---

## v2.1 客户端单C：缓存双池 + FreeAsk 入缓存（GPT 产出代码，Muse 落盘与验收）

- **来源**：按用户 2026-12-02「冲gpt」指示，设计由 Muse 定稿（双池 250/150、问题哈希进 Variant 槽、仅首轮无历史可缓存），代码经 AWS Quick Smart 产出，Muse 逐行审后落盘；其测试代码按工程现有基建（TestAssert / JsonFileHelper / DelegateProvider）改写后合入。
- **改动**：
  - `SlideKeeper.Core/AiAnswerCacheManager.cs`：新增 `CoreMaxEntries=250` / `FreeMaxEntries=150`（`MaxEntries=300` 保留兼容）；`Put` 改走 `TrimPoolsOldest` 按 Action 分池各自裁剪、原相对顺序合并，两池互不影响。
  - `SlideKeeper.Viewer/CachingAiAnswerProvider.cs`：FreeAsk 不再一律透传——`TryComputeFreeAskVariant` 把关（TurnIndex<=1、History 为空、规范化问题非空），缓存键 Action 保持纯 "freeask"，Variant = "q:" + SHA-256（问题规范化：Trim + 空白折叠 + ToLowerInvariant）；不满足条件（带历史追问等）仍透传不读不写。
  - 测试：Core `TestCacheEvictionAt300ByCreatedAt` 按新规改写为 `TestCacheEvictionDualPoolByCreatedAt`（260 核心→250、乱序最旧自裁、160 freeask→150 且核心池不受影响、合计 400）；Viewer 改写单A 的透传断言为首轮命中断言，新增 `TestFreeAskCacheNormalizationHistoryAndTurnBypass`（大小写/空白规范化命中、不同问题不命中、带 History 与 TurnIndex>1 透传）。
- **验证（Muse 亲跑）**：Release 编译 0 警告 0 错误；Core 661（654→+7）/ Agent 530 / Viewer 1461（1449→+12），全 FAIL=0。

## v2.1 收尾：版本号 2.1 + 打包

- 7 个项目 AssemblyVersion / AssemblyFileVersion 2.0.0.0 → 2.1.0.0；`release/SlideKeeper/version.txt` 新增 v2.1 一节（自由提问 / 猜你想问 / 多轮 / 误触保留 / 缓存双池，大白话）并去掉旧的「最多 300 条」表述；`安装说明.txt` 标题改 v2.1 并补打字提问说明（两文件保持 UTF-8 BOM + CRLF）。
- 版本号变更后复跑三套测试仍全过（661 / 530 / 1461）。
- 安装包 `release/SlideKeeper-v2.1.0.zip`：17,637,348 B，SHA256 `3bfab4468d458aae33dc72d0ae3336de1e78d5ac611449879da56291fe19923e`（含用户手册 PDF、fonts/，与 v2.0 同构）。

## v2.1.1 修复包（2026-12-03 打包，待分发）
起因：用户对 v2.1.0 安装包做静态审查提出 7 项问题并在真机复现，另新增 2 项（整份模式只带首行、放映回退静默），共 9 修一次出包。两项高危均为误删课件：(1) 自动归档去重用抽样指纹（大小+头尾各 64KiB），中间不同也判重复删源——改抽样只作预筛、删源/合并前全量 SHA-256 确认（FileFingerprintHelper.TryAreContentsIdentical 流式实现）；(2)「改科」用三参 ResolveUniqueDestination（仅名+大小）判合并删源——改走四参指纹感知重载（经修复1升级为全量确认），不同内容自动 _2 改名保留。配套：(3) 改科成功后 OperationLogManager.UpdateDestPath 同步撤销日志 DestPath，撤销时跳过并清除失效条目不再卡死；(4) 规则升级备份失败即中止升级、保留旧规则不覆盖；(5) AI 自由问缓存键去掉 ToLowerInvariant（大小写不同视为不同问题）；(6) 问满 6 轮的会话收起再打开不再恢复锁死态，直接开新一轮（未满轮次恢复不变）；(7) 安装说明.txt/version.txt 如实列明 AI 解答实际发送项（课件文字、当前页图片、文件名、问题、追问历史、随机设备编号），并勘误随包 PDF「全程离线」仅指收集整理；(8) AI「整份」范围改为逐页全文拼装（「第N页：」标记+全文，空页只留标记，9000 字符上限不变，服务端零改动）；(9) 放映走 ShellExecute 回退时横幅明示「已用系统默认方式打开，未能全屏放映」，批量结果计 ShellFallbackCount，SlideLauncher 回退时 Trace 记录五宿主探测路径供真机定位。AssemblyVersion 全项目 2.1.1.0。验证（Muse 亲跑）：编译 0 警告 0 错误；Core 728 / Agent 530 / Viewer 1525，FAIL=0（基线 v2.1.0 为 661/530/1461）；注：当晚 VM 三度被替换、系统 mono 损坏，测试系用 deb 缓存解出的私有 mono 前缀（~/workspace/tools/mono-local）跑完；独立 exe 冒烟在该环境下有 X11 BadMatch 伪影，v2.1.0 旧包同环境同现象，对照证明非本次回归。包：release/SlideKeeper-v2.1.1.zip，17,639,230 B，SHA256 1966859d67c482412e5fb0fd7fbd9774466b0910aab8e71b428960ebeb1aa3d3。

--- v2.1.2 文档勘误（2026-12-03 20:40）: 安装说明与 version.txt 顶部的 AI 通道描述已按实际上线通道更正（腾讯云广州中转 + 硅基流动 DeepSeek；删除已不存在的「谷歌模型/当天免费额度」说法）；程序本体未动，重新打包 SHA256 见发布记录。

--- v2.1.3（2026-12-03 21:00）: 按用户指令删除 AI 面板态度条（AttitudeBarControl + AttitudeText/AttitudeFontSizePt 全删，标题行上移补位；主题色 AiAttitudeBarBackground 因 AiResultControls 复用而保留）。用户指出该删除在 v2.1 定版时已下令、实现漏删——属执行疏漏，已认错。编译 0/0，测试 728/530/1525 全绿。

--- 反重力审查 v2.1.2（2026-12-03 20:41 交卷，Muse 22:37 逐条亲验属实）: 中转 index.js 四问题——①sanitizeResponse 只校验 freeask，四动作坏结构以 200 放行、不触发备选模型，客户端解析失败；②上游 400 在 main_handler 直接返回、不试备选；③callModel 的 400 去JSON模式重试不扣已耗预算，最坏可破 50s 预算撞客户端 60s/SCF 超时；④JSON 解析只剥首尾代码围栏，<think>/说明文字包裹会 SyntaxError（当前两模型 JSON 模式实测干净，属防御性）。客户端一问题——⑤WebRequestAiHttpTransport 未设 AllowAutoRedirect=false（默认 true），校园网认证 302 会把 POST 降级 GET/把登录页 HTML 当响应，误报 Failed 而非 Offline；附带 Expect100Continue 未关。低：countHit 在 200 返回前 await 最多 +800ms；Timeout/ReadWriteTimeout 分段计时极端可达 ~120s。测试缺口：Stage5b 全 Fake 传输、端点断言是字面量自比。已核实无问题：端点根路径匹配、UTF-8 编码、错误四向映射不崩、SCF 事件形状、缓存键隔离。修复待用户点头（服务端 ①②③④ 不用重打包；⑤ 需客户端新版）。

--- v2.1.4（2026-12-03 22:50）: 落实反重力审查修复。客户端：WebRequestAiHttpTransport 关 AllowAutoRedirect + Expect100Continue，MapTransportResponse 新增 3xx→Offline；新增生产构造器端点断言 + HttpListener 环回实测（Viewer 1525→1532，全绿）。服务端 index.js：sanitizeResponse 四动作结构校验（与客户端解析契约对齐，坏结构抛 502 换备选；answerIndex 数字字符串可修复）、JSON 提取加固（剥 think 标签/抠首尾大括号）、callModel 400/422 去 JSON 模式重试按剩余预算、main_handler 400 不再直返（全模型皆 400 才回 400）；本地 mock 10 场景全过。服务端部署待用户微信登录腾讯云控制台（登录态过期）。包 SlideKeeper-v2.1.4.zip 17,640,196 B SHA256 82ca1b05…，文叔叔 https://c.wss.ink/f/ngaqlml51ns（≈2026-12-04 22:43 过期）。countHit 保留返回前 await（SCF 返回后实例冻结，改异步计数会丢；800ms 上限可接受）——审查低优先项有意不改，特此记明。

--- 服务端修复已部署（2026-12-03 22:49:42，用户本人登录腾讯云后由浏览器任务上传 tutor-scf.zip 部署；只换代码，环境变量/内存/超时/触发器未动）。部署后 Muse 对新代码跑真实五动作实测全过：explain 200/12.0s、hint 200/7.9s（step1 不漏答案）、quiz 200/13.9s（恰 2 题、答案位置 0/1 不同）、keypoints 200/8.9s（3 要点 3 易错）、freeask 200/10.2s（curl 实测；期间 python urllib 两次 RemoteDisconnected 系本机测试客户端出口问题，curl 复测即通，非函数故障）。至此反重力审查修复全部落地：服务端已上线、客户端 v2.1.4 已交付。

## v1.6.3 不带 AI 正式版（2026-12-04，用户拍板双线分版）

- 背景：用户问 v1.6.2 有没有 bug——有，v2.1.1 修的四条归档引擎问题（判重抽样误删、改科合并误删、撤销对旧路径卡死、规则升级备份失败覆盖）它都带着。用户拍板：修掉，且以后分「带 AI / 不带 AI」两版。
- 实现：一套代码，编译开关分版。`SlideKeeper.App.csproj` 新增 `SlideKeeperNoAi=true` 属性：定义 `SLIDEKEEPER_NOAI` 并整段 Compile Remove 11 个 AI 文件（AiAnswerPanel/AiPanelLogic/AiResultControls/AiInputBarControl/AiSelectionBarPanel/AiAnswerDataContract/AiAnswerResultParser/AiAnswerLoadRunner/AiPageLoadRunner/CachingAiAnswerProvider/HttpAiAnswerProvider）。混合文件用 `#if !SLIDEKEEPER_NOAI` 守卫：AppTheme（3 段 Ai* 色板声明/赋值）、SlideRow（AI 按钮全生命周期；放映按钮在无 AI 时改锚卡片右缘；行高 Max 链去掉 AI 项）、VirtualSlideListPanel（AiAnswerClicked 事件与接线）、MainFormViewState（AiPanelSnapshot 属性与 Clone）、MainForm（字段/构造/快照/布局/字体/Dispose/行点击三处收起守卫/Handlers 整段/外部点击过滤器嵌套类段；SyncActiveSelectionUi 在无 AI 时以 false 调 ResolveActiveSlideItem）。
- 版本号：打包时 7 个 AssemblyInfo 临时置 1.6.3.0 构建后立即还原 2.1.4.0（脚本化 sed 往返，各 14 处核对）。
- 验证：带 AI 常规构建 0 错误，全测试 Core 728 / Agent 530 / Viewer 1532 FAIL=0（与 v2.1.4 一致，守卫零影响）；不带 AI 构建 0 错误；成品 exe 二进制检查：tencentscf.com / siliconflow / DeepSeek /「AI 解答」/ AiAnswerPanel / HttpAiAnswerProvider 全部 0 命中；exe 内版本号确为 1.6.3.0。
- 包：`release/SlideKeeper-v1.6.3.zip`（17,554,594 B，SHA256 b2bdf7cd…），staging 在 `release-noai/SlideKeeper/`；专属 安装说明.txt（删 AI 整节与勘误、条目重编号、标题标「不带 AI 版」）与 version.txt（只留 v1.6.3 新节 + v1.6.2 及更早历史，顶部明说本版无 AI、全程不联网）。
- 注意：不带 AI 版未经 Windows 真机点击验证（与历版同一限制）；其非 AI 代码路径与已测版本同源（仅编译期排除 AI 段）。

## v1.6.4 自定义 AI 版（2026-12-04 晚，用户拍板：1 系列加自定义 AI、准备开源）

- 需求：用户在教室真机确认 AI 正常、放映可用（不满屏但「能正常用反正」，放映线关闭）后下令：1 系列最新版加自定义 AI（自己接 API），设置里加个入口，预设 DeepSeek 官方 / MiniMax / MiMo / GLM，并要求检查遗漏项。随后追加：搞完发反重力复查一遍，再看开源平台。
- 预设（2026-12-04 联网核准）：DeepSeek `https://api.deepseek.com/v1` · `deepseek-chat`；MiniMax（国内站）`https://api.minimaxi.com/v1` · `MiniMax-M2`；小米 MiMo（按量付费）`https://api.xiaomimimo.com/v1` · `mimo-v2.6-flash`；智谱 GLM `https://open.bigmodel.cn/api/paas/v4` · `glm-4.6`。四家均为 OpenAI 兼容 chat/completions，一套直连代码覆盖，另有「自定义」预设可填任意兼容地址。
- 实现：
  - 文件拆分：`HttpAiAnswerProvider.cs`（1132 行）拆为 `AiHttpTransport.cs`（IAiHttpTransport + WebRequestAiHttpTransport + AiProviderErrorMapping 共享错误映射）、`AiTutorPayloadBuilder.cs`（payload 与 BuildPageText）、`HttpAiAnswerProvider.cs`（仅中转提供者）。IAiHttpTransport 新增带 headers 的重载（Bearer 头），测试 Fake 同步实现。
  - `DirectAiAnswerProvider`：客户端拼提示词（COMMON_RULES/任务说明/变体/追问来源/历史/全文/JSON 形状与中转服务端 buildPrompt 逐项对齐），temperature 0.6、max_tokens 4096、首发带 response_format，400/422 去掉 JSON 模式重试一次；回复经 ExtractJson（剥 <think>/围栏/取首尾括号）后用 AiAnswerResultParser 把关；状态映射与中转版一致（429→Quota、3xx/网络失败→Offline、超时/401/其他→Failed）；未配置 Key 直接 Failed 不发请求。图片不发（与现行 VISION=off 一致），设备编号不发。
  - `AiCustomSettings` + `AiCustomSettingsStore`：存 _Config/ai-settings.json（明文，文档已写清）；`AiProviderFactory` 装配：BYOK 版恒直连；中转版默认中转、设置切自定义且已配置才直连。
  - 缓存来源隔离：AiAnswerRecord 新增 ProviderTag（Order 8）；TryGet 增加 tag 参数（null=不过滤，历史浏览不受影响；旧记录无标签视为 relay）；Put 去重同步按 tag；CachingAiAnswerProvider 增加 tag 构造参数并在读写两条路径（固定动作 + freeask）传递/落盘。
  - 设置入口：SettingsDialog 新增「AI 模型」行（#if !SLIDEKEEPER_NOAI 守卫），点开独立 `AiSettingsDialog`：中转版顶部有「使用我自己的 API」开关，BYOK 版无开关；预设下拉切换时只覆盖仍是上一个预设默认值的地址/模型；Key 密码框；「测试连接」走 DirectAiAnswerProvider.TestConnection，401→Key 无效、404→查模型、429→限流/余额、网络失败→查网络，成人话显示。MainForm 以 ResolveAiConfigDir 注入存取委托（NoAI 守卫）。
  - 编译开关三味：`SlideKeeperByok=true` 定义 SLIDEKEEPER_BYOK 并只排除 HttpAiAnswerProvider.cs；NoAI 排除清单同步新增 AiHttpTransport/AiTutorPayloadBuilder/AiCustomSettings/DirectAiAnswerProvider/AiProviderFactory/AiSettingsDialog 六个文件。
- 验证：三味构建均 0 错误；全测试 Core 728 / Agent 530 / Viewer 1609 FAIL=0（新增 AiByokV164Tests 77 项：预设、设置往返、协议序列化、抽取器、提示词拼装、直连 Ask 全映射、测试连接映射、缓存 tag 隔离、工厂选择）。BYOK 成品 exe 二进制检查：tencentscf.com / siliconflow / HttpAiAnswerProvider / 函数 ID 全部 0 命中；四预设域名、DirectAiAnswerProvider、1.6.4.0 均在。
- 包：`release/SlideKeeper-v1.6.4.zip`（17,647,516 B，SHA256 86309814…），staging `release-byok/SlideKeeper/`，专属 安装说明.txt（AI 节按 BYOK 重写：配 Key 步骤、只发文字不发图不发设备号、费用走用户账户、Key 明文存放提醒）与 version.txt。
- 未验：Windows 真机点击（同历版限制）；四家服务商真实 Key 的端到端调用（无可用 Key，协议与解析靠单测 + 与已上线中转服务端的同构实现对照）。开源前置（待用户定平台）：源码树含中转端点常量，公开快照必须把 DefaultEndpoint 换成占位符或只发 BYOK 味源码，另做个人信息 scrub（邮箱/QQ/路径）。

## v1.6.4 复查与修复（2026-12-04 深夜）
- 审查路线：agy 两号撞资格墙（出口 IP 风控，见 MEMORY 号池条），经用户拍板改走 Gemini API 直调 Hydrogen（AI Studio 因主号 Pro 被取消、0755 无保存登录作罢；Quick 被用户否决；3.8 Flash 被用户点名禁用且接口 503）。审查全文：.dispatch/v164-api-review.md。结论：修完再发布，共 6 项（1 高 2 中 3 低）。
- 逐项亲验全部属实并已修复：
  1. 【高】缓存标签在工厂构造时冻结，运行期换服务商/模型后同实例仍按旧标签读写 → CachingAiAnswerProvider 新增 Func<string> 动态标签（每次 TryGet/Put 现算），工厂两分支注入；BYOK 分支完整修复，中转分支标签同步（内层提供者切换仍靠面板重建，存量行为）。
  2. 【中】短构造默认标签 null 造成 TryGet 通配、且 IsProviderTagMatch 对空白标签与 Put 归一化不对称 → 短构造默认 "relay"；IsProviderTagMatch 两侧都走 NormalizeTag。
  3. 【中】Direct 版漏了空 ActionKey 拦截（会发付费请求）、History 未清洗（空轮次崩、长历史撑爆）→ Ask 入口加拦截；新增 SanitizeHistory 对齐服务端 parseHistory（跳空、Q150/A400 截断、最近 3 轮、总量 1800）。
  4. 【低】TestConnection 对 StatusCode==0 落到「状态 0」误导文案 → 新增分支：地址格式/连接失败分别提示。
  5. 【低】ExtractJson 围栏后说明含 } 时截取失败 → 先截到闭合围栏。
  6. 【低】AiSettingsDialog 预设切换经过「自定义」后基准值被清空、再切预设不回填 → _lastPreset 只在非自定义分支更新。
- 新增回归测试 11 条（AiByokV164Tests.TestReviewFixes：动态标签、归一化对称、空 ActionKey 不发请求、历史清洗、围栏提取）。三口味编译 0 错；全量测试 Core 728 / Agent 530 / Viewer 1620，FAIL=0。
- 重新打包 v1.6.4（同版本号，未公开发布过）：release/SlideKeeper-v1.6.4.zip 17,649,386 B，SHA256 3f05272a…；二进制复查：中转端点/硅基流动/HttpAiAnswerProvider/函数 ID 均 0 命中（ASCII+UTF16 双查），四家预设域名与 1.6.4.0 在内。版本号已还原 2.1.4.0 并回归全绿。
- 审查盲区（如实记录）：给 Hydrogen 的服务端摘录不含 buildPrompt 函数体，重点 1 的提示词全文比对未由审查方完成（移植时由 Muse 逐行比对 + TestBuildPrompt 覆盖）。

## v1.6.4 Neon 复审修复战役（2026-12-05）

AI Studio Neon（Extra High，输出 1048576）复审修复后的代码：上轮 6 项 3 项确认修好
（标签归一、空 ActionKey+历史清洗、TestConnection 状态 0 分支），3 项不完整
（标签 TOCTOU、ExtractJson 围栏、预设基准），另新提 9 项，结论仍「修完再发布」。
Muse 逐项亲验：12 项全部属实（#10 后半「中转版保存未配置」只影响 2.x 中转版
设置页，一并修了）。2026-12-05 用户选 B（不重传旧版、下载先断、先修 v1.6.4）。

修复清单：
1. 新增 AiResponseSanitizer：与服务端 sanitizeResponse 逐项对齐——强制 type=请求
   动作、sanitizeText（去 **/反引号/#/$、\frac→(a)/(b)、LaTeX 符号表）、追问清洗
   （wantSuggestions=false 清空、剥首尾标点、15 字、去重、3 条）、quiz answerIndex
   字符串转整数、keypoints pitfalls/freeask 段落规则；MapResponse 带 request 时
   先清洗再过解析器，不合契约判 Failed 不入缓存。
2. CachingAiAnswerProvider 每次 Ask 入口抓一次 ProviderTag，读写共用（堵 TOCTOU）；
   工厂中转版 #else 直连分支的动态标签不再回退 "relay"。
3. TestConnection：200 也验响应体（须有 choices[0].message），测试 max_tokens 16→64。
4. AiCustomSettingsStore.Save 改 JsonFileHelper.TrySaveJsonAtomic 原子替换；
   Load 改 FileShare.ReadWrite。
5. AiSettingsDialog 按预设分开记 Key（切换时存/恢复），杜绝跨服务商错发 Key。
6. 测试连接回调：委托内先查 IsDisposed/Disposing；发起时抓设置快照，返回时
   设置已变则提示重新测试，不用旧结果盖新配置。
7. ProviderTag 追加规范化 BaseUrl 的 SHA-256 前 8 位哈希，PresetId 归一小写
   （旧标签缓存自然失效，缓存可弃）。
8. Direct Ask 加五动作白名单与 freeask 问题最短 2 字；BuildPrompt 对齐服务端
   上限：Context 截 2000、问题截 300（原 500）、TurnIndex 封顶 10。
9. ExtractJson 重写：围栏可在前导文字之后、闭合围栏可与 } 同行、说明里带第二个
   代码块时截在第一个闭合围栏；围栏晚于首个 { 时退回花括号截取。
10. 预设回填条件补「输入框为空也回填」；中转版勾选自定义却未填完整时保存被拦。
11. AiCustomSettings 补 [OnDeserializing] 默认值（与 AiAnswerRecord 同款）。
12. Direct Ask 兜底 catch 改走 AiProviderErrorMapping.MapException。

测试：新增 TestNeonReviewFixes 27 条断言（清洗/验体/围栏/标签/缺字段默认值）。
三口味构建 0 错误；套件 Core 728 / Agent 530 / Viewer 1647，FAIL=0。
重新打包 SlideKeeper-v1.6.4.zip：17,652,635 B，SHA256 c5995293…；
包内 exe 二进制复查（ASCII+UTF-16LE）：中转地址/函数 ID/SiliconFlow/
HttpAiAnswerProvider 均 0 命中，四预设域名、DirectAiAnswerProvider、
AiResponseSanitizer、1.6.4.0 均在。

## 开源发布（2026-12-05）
- 用户拍板「开源」：清洗快照发布到 GitHub 公开仓 Evanescia0721/SlideKeeper（MIT），本地副本 ~/workspace/slidekeeper-public（src/ + assets/ 布局与原工程一致——App csproj 以 ..\..\assets 引用图标/字体，必须保布局，曾因平铺导致 app.ico 6 条测试失败，改回布局后全绿）。
- 清洗：HttpAiAnswerProvider.DefaultEndpoint 与 AiClientStage5bTests 的端点断言替换为占位 https://example.com/slidekeeper-tutor；全树 grep 无邮箱/电话/Key 残留；STAGE*/V*_NOTES、.dispatch、bin/obj 不入库（155 文件，单提交 def49ef）。
- 快照独立验证：构建 0 错误，测试 Core 728 / Agent 530 / Viewer 1647 FAIL=0。
- Release v1.6.4 挂现行包（17,652,635 B，SHA256 c5995293…），永久下载链接见仓 Releases。
- 朋友圈临时链：文叔叔 https://c.wss.ink/f/fyzc7z5vpr0（2026-12-05 09:39 上传，无提取码，约 24h）。
- gh CLI 已在本机以 Evanescia0721 登录（设备流 + QQ 邮箱验证码，用户提供），后续可直接 gh 发版。

## v2.1.5 缩略图选页墙（2026-12-06）
- 起因：学生选页只能看页码+首行，看不到页面内容、经常选错。用户批准缩略图方案与交互样板（mockups/thumb-picker/interactive.html）；拍板：现有界面/文案一律不动，新按钮文案不用口语（确认键「选这一页」）。
- 施工：Hydrogen（agy，XHigh）四阶段分闸施工，Muse 逐阶段亲验（编译+全套测试）。阶段 4 收尾时 agy 撞 0755 号池 429（约 3.5h 恢复），代码已落盘，验收由 Muse 亲自补跑完成。
- 实现：AiThumbnailCacheManager（{configDir}\thumb-cache\{指纹}\p####.jpg，100MB/200 份 LRU→80MB，原子写，索引自愈）；ComAiThumbnailExporter（零 PIA 晚绑定 COM，KWPP→WPP→PowerPoint 穿透，ownedPid 红线绝不误杀老师进程，15s/8s 看门狗，320px JPG + 尺寸规整）；AiThumbnailExportCoordinator（STA 低优先级单串行，generation 防串台，>100 页窗口模式）；AiThumbnailGridControl/PreviewControl/AiPageThumbnailPickerForm（全屏三态：墙/大图预览/文字列表，控件全在底部栏）；AiAnswerPanel 接入（.pptx 预热+墙，.docx 直接文字列表，NoCom/全失败自动降级）。
- 验收：三口味（默认/BYOK/NoAI）编译 0 错误；Core 728 / Agent 530 / Viewer 2767 FAIL=0（第 33 组新增 148 assertions 至 2767）；NoAI 产物二进制新标识 0 命中；包内 exe 验 2.1.5.0、KWPP.Application、「选这一页」在内。
- 包：release/SlideKeeper-v2.1.5.zip，17,702,769 B，SHA256 0192c8d457556d9ea260fbfecdc78e10068a5b5238af364c54eda58f9c883341。
- 未验：Windows 真机 COM 导出实测（WPS/Office 各版本、老师放映中并发、加密文件）——待教室真机验收，清单见方案稿第 8.2 节。--xvfb-ai-smoke 的 VerifyV21ClientBInSmoke 失败为 v2.1.1 修复 6 后的既有过期断言，与本次无关，未动。

## v2.1.6 单1：缩略图超时回退文字选页，取消强杀 Office（2026-12-12，派工单 `docs/DISPATCH_V216_1_THUMBNAIL.md`）
- **改动（仅 `src/SlideKeeper.Viewer/` 与 `src/SlideKeeper.Viewer.Tests/`，未动 Core/Agent 与版本号，保持 2.1.5.0）**：
  - `src/SlideKeeper.Viewer/AiThumbnailComExporter.cs`：从 `IAiThumbnailSessionExporter`、`IComAutomationBridge`、`ComAiThumbnailExporter` 与 `RealComAutomationBridge` 彻底删除 `TryKillOwnedProcess` / `TryKillProcess`（含 `proc.Kill()`）及已无引用的 `_ownedProcessName` / `IsExpectedOfficeProcessName`；`SelectNewlySpawnedPid` 改为仅当差集恰好出现 1 个新增 PID 时返回该 PID，0 个或 ≥2 个一律返回 `null`（归属不明按共享实例对待）；`CloseSession` 与 `CleanupPartialOpen` 维持 `ShouldQuitComApplication` 双条件（确属自有进程且剩余演示文稿数为 0 才 `Quit`，否则仅逆序释放 RCW）。
  - `src/SlideKeeper.Viewer/AiThumbnailCacheModels.cs`：`AiThumbnailExportStatus` 新增 `IsTimedOut` 并同步 `Clone()`。
  - `src/SlideKeeper.Viewer/AiThumbnailExportCoordinator.cs`：`ExecuteWithWatchdog` 看门狗超时不再调用任何进程结束逻辑；`HandleWatchdogTimeout` 置 `IsTimedOut=true` 与 `ShouldFallbackToTextList=true`（即使此前已有就绪/缓存页亦触发回退），并记录 `_timedOutFingerprints`；`RunJob` 在 `OpenPresentation` / `ExportPage` 直接返回 `Timeout` 时同样接通 `HandleWatchdogTimeout`；`EnsureStarted` 对已超时指纹在本次会话内直接返回超时回退状态而不重启 COM 导出；`DispatchToUi` 对 `PageReady` / 进度 `StatusChanged` / `ExportCompleted` 强制校验 `IsJobActive(generation)`，且在 `TryCommitTempPageImage` / `TouchDeck` 前二次校验 `IsJobActive`，确保超时后迟到的 COM 完成或先行入队的进度回调不得更新 UI 或写缓存。
  - `src/SlideKeeper.Viewer/AiPageThumbnailPickerForm.cs` 与 `src/SlideKeeper.Viewer/AiAnswerPanel.cs`：`AiThumbnailPickerLayoutHelper.ShouldUseTextListOnly`、`ShouldApplyCoordinatorFailureStatus`、`AiPageThumbnailPickerForm`（构造判定与 `OnCoordinatorStatusChanged` / `OnCoordinatorExportFailed`）及 `AiAnswerPanelThumbnailSession` 全面接通 `IsTimedOut` 回退文字列表与 `_timedOutFingerprints` 会话内不重试守卫（含收起重开及切换文件再切回）；迟到完成到达后窗体保持文字列表态不回跳。
  - `src/SlideKeeper.Viewer.Tests/AiThumbnailPickerTests.cs`：清理对 `TryKillOwnedProcess` / `TryKillProcess` / `KillCalledCount` 的引用，修复 `FakeComAutomationBridge.VerifyReverseReleaseOrder` 以匹配重开穿透场景，并新增 `TestV216Task1TimeoutFallbackAndSharedInstance` 与活体窗体超时测试（无强杀契约、`SelectNewlySpawnedPid` 0/1/2 新增、`ShouldQuitComApplication` 矩阵、2 新增 PID 归属不明不 `Quit` 仅释放 RCW、Open/单页/同步 `Timeout` 回退、迟到完成不改状态不写缓存、队列旧 `PageReady` 拦截、会话跨文件不重试）。
- **验证（`/home/hatch/workspace/tools/dotnet/dotnet` + `/home/hatch/workspace/tools/mono-local` + `xvfb-run`）**：
  - Clean Release 编译：`src/SlideKeeper.sln` `Build succeeded. 0 Warning(s), 0 Error(s)`；BYOK（`-p:SlideKeeperByok=true`）0 Warning(s), 0 Error(s)；NoAI（`-p:SlideKeeperNoAi=true`）0 Error(s)（仅既有 `MainForm.cs` CS0169 警告）。
  - 三套测试汇总（均 `FAIL=0`）：
    - `SlideKeeper.Core.Tests.exe`：`=== 测试汇总: PASS=728, FAIL=0 ===`
    - `SlideKeeper.Agent.Tests.exe`：`=== 测试汇总: PASS=530, FAIL=0 ===`
    - `SlideKeeper.Viewer.Tests.exe`（Xvfb）：`=== 测试汇总: PASS=2838, FAIL=0 ===`（较基线 `2767` 净增 `+71`；无头直跑 `PASS=2757, FAIL=0`）
  - `--xvfb-smoke`：`XVFB_SMOKE_OK banner=已归档 1 份课件（重复清理 0，失效/变更跳过 0，失败 0）。 callbacks=1 confirmed=True`
- **未验**：Windows 真机 COM（WPS/Office）实测仍待真机验收；本单未改动版本号（维持 `2.1.5.0`）。

## v2.1.6 单2：全盘扫描仅预览、确认只覆盖当批、指定投递目录自动归档（2026-12-12，派工单 `docs/DISPATCH_V216_2_DRIVESWEEP.md`）
- **改动（遵循 C# 7.3、配置模型禁用 `Dictionary`、未动版本号 `2.1.5.0`、未动缩略图文件）**：
  - `src/SlideKeeper.Core/AutoArchiveExclusionHelper.cs`：新增共享排除判定工具，集中维护黑名单目录名（`$RECYCLE.BIN`、`System Volume Information`、`Windows`、`Program Files`、`Program Files (x86)`、`ProgramData`、`Recovery`、`WeChat Files`、`xwechat_files`、`Tencent Files` 及 `.` 开头隐藏目录）及 `BuildAutoArchiveExcludedSubtrees` / `IsExcludedAutoArchiveFolder` / `IsFilePathAllowedUnderAutoArchiveRoot` 等路径规整与子树排除逻辑。
  - `src/SlideKeeper.Core/Models/AppConfig.cs` 与 `src/SlideKeeper.Core/ConfigManager.cs`：新增 `[DataMember(Order = 18)] public List<string> AutoArchiveFolders`（默认空列表，`NormalizeAutoArchiveFolders` 去重规整）及 `MergeMissingAutoArchiveFoldersDefault` 缺省迁移；保留 `DriveSweepConfirmed`（`Order = 16`）作 JSON 兼容，并将 `MergeMissingDriveSweepConfirmedDefault` 改为加载时将历史遗留 `DriveSweepConfirmed=true` 自动清零并原子落盘。
  - `src/SlideKeeper.Core/DriveSweepPreviewManager.cs`：`ExecuteConfirmedPreview` 仅搬运当前预览清单对应条目，移除 `DriveSweepConfirmed = true` / `SaveConfirmedConfig` 写入及自动开启提示文案，空列表完成文案统一为 `"待确认列表为空，本次无需整理。"`。
  - `src/SlideKeeper.Agent/DriveSweeper.cs`、`SweepPathHelper.cs`、`UserFolderSweeper.cs`、`AutoArchiveFolderWatcher.cs`、`AgentServiceHost.cs` 与 `src/SlideKeeper.App/UnifiedApplicationContext.cs`：
    - `DriveSweeper` 删除确认直移分支、`SetDriveSweepConfirmed` / `IsDriveSweepConfirmed` 与 `_enqueueMoveFunc`，`ExecuteSweepCore` 始终只输出预览列表（`EnqueueMoveFunc = null`、`TotalEnqueuedFiles = 0`）。
    - **Agent 投递目录接入方案（复用定时/触发扫描 + `FileSystemWatcher` 双通路并接统一 `SerialMoveQueue`）**：`UserFolderSweeper` 增加 Pass 2（`ExecuteAutoArchivePass`）负责启动/F5/托盘/恢复暂停时的目录扫荡，复用 `SweepPathHelper.ExecuteSweep` 与 `ClassificationGuardrail`、黑名单目录过滤、排除子树、深度/条目/入队上限及暂停状态检查；新增 `AutoArchiveFolderWatcher`（`FileSystemWatcher` 含子目录监听、32KB 缓冲、5s 防抖、10s 异常重连）负责运行中即时投递，逐级校验暂停状态、排除目录、大小/扩展名过滤与学科分类门槛后入队。
    - `AgentServiceHost` 删除 `MarkDriveSweepConfirmed`，提供 `UpdateAutoArchiveFolders` 动态更新监视目录，在 `Paused` 设为 `false` 时补充扫描已配置的 `AutoArchiveFolders`，并在 `LogStartupMountedPaths` 打印 `[投递目录]`；`UnifiedApplicationContext` 断开 `DriveSweepConfirmedCallback -> MarkDriveSweepConfirmed`，改接 `_mainForm.AutoArchiveFoldersChangedCallback -> _agentHost.UpdateAutoArchiveFolders`。
  - `src/SlideKeeper.Viewer/DriveSweepBannerPanel.cs`、`SettingsDialog.cs`、`MainForm.cs`：`ShouldShowBanner` 不再读取 `DriveSweepConfirmed` 控制跳过提示；`SettingsDialog` 将原设置项迁入可滚动 `_contentPanel` 并在底部「完成」上方新增「投递目录」管理区（自绘 `_folderListBox` + `_folderEmptyLabel`、20pt 基础逻辑字号随字号档缩放的「添加」/「移除」`CapsuleButton`、`FolderBrowserDialog`、排除目录校验与 `Teal`/`WarmPaper` 双肤色适配），通过 `MainForm.AutoArchiveFoldersChangedCallback` 热同步至 Agent。
  - 测试增量（仅增不减）：
    - `src/SlideKeeper.Core.Tests/Program.cs`：对齐 `Test18`，新增第 27 组 `Test27_V216Task2DriveSweepMigrationAndAutoArchiveConfig`。
    - `src/SlideKeeper.Agent.Tests/Program.cs`：对齐 `Test11`/`Test12`/`Test19`，新增第 20 组 `Test20_V216Task2DriveSweepPreviewOnlyAndAutoArchiveFolders`。
    - `src/SlideKeeper.Viewer.Tests/Program.cs`：对齐 `Test19`/`Test22`，新增第 34 组 `Test34_V216Task2DriveSweepBatchConfirmAndAutoArchiveSettings`，并在 `RunXvfbSmoke` 补充 `SettingsDialog` 双肤色/字号档活体控件验收。
- **验证（`/home/hatch/workspace/tools/dotnet/dotnet` + `/home/hatch/workspace/tools/mono-local` + `xvfb-run`）**：
  - Clean Release 编译：
    - `src/SlideKeeper.sln`：`Build succeeded. 0 Warning(s), 0 Error(s)`
    - BYOK（`-p:SlideKeeperByok=true`）：`Build succeeded. 0 Warning(s), 0 Error(s)`
    - NoAI（`-p:SlideKeeperNoAi=true`）：`Build succeeded. 1 Warning(s), 0 Error(s)`（仅既有 `MainForm.cs(57,22) CS0169`）
  - 三套测试汇总（均 `FAIL=0`）：
    - `SlideKeeper.Core.Tests.exe`：`=== 测试汇总: PASS=801, FAIL=0 ===`（较基线 `728` 净增 `+73`）
    - `SlideKeeper.Agent.Tests.exe`：`=== 测试汇总: PASS=605, FAIL=0 ===`（较基线 `530` 净增 `+75`）
    - `SlideKeeper.Viewer.Tests.exe`（无头直跑）：`=== 测试汇总: PASS=2788, FAIL=0 ===`（较基线 `2757` 净增 `+31`）
    - `SlideKeeper.Viewer.Tests.exe`（Xvfb）：`=== 测试汇总: PASS=2869, FAIL=0 ===`（较单1 `2838` 净增 `+31`）
  - `--xvfb-smoke`：`XVFB_SMOKE_OK banner=已归档 1 份课件（重复清理 0，失效/变更跳过 0，失败 0）。 callbacks=1 confirmed=False`
- **未验**：Windows 真机 `FolderBrowserDialog` 交互及 `FileSystemWatcher` 真实文件事件链路仍待真机验收；本单未改动版本号（维持 `2.1.5.0`）。

## v2.1.6 单3：判重删源改回收区 + 可撤销记录 + 归档前复查 + 失败安全保留（2026-12-12，派工单 `docs/DISPATCH_V216_3_DEDUPE_RECYCLE.md`）
- **改动（遵循 C# 7.3、零数据库/JSON 走 `JsonFileHelper`、未动版本号 `2.1.5.0`、未动缩略图及单2 全盘预览/投递目录逻辑）**：
  - **新增 Core 回收区管理器（`src/SlideKeeper.Core/DedupeRecycleManager.cs`）**：
    - 回收根目录 `<LibraryRoot>/_Config/recycle/`（位于 `_Config` 内，天然避开课件库扫描与索引），原件按 `yyyy-MM-dd/<12位Guid>_<原文件名>` 落盘，移动复用 `FileSafetyHelper.SafeMove`（跨卷自动走 `.part` + `Flush(true)` + 长度校验 + 时间戳保全 + 清只读删源路线）。
    - 定义 `SourceFileSnapshot`（大小 + `LastWriteTimeUtc`）、`DedupeRecycleOutcome`、`DedupeRecycleResult` 与 `DedupeRecyclePurgeResult`；执行回收移动前复查源文件状态，大小或修改时间变化/消失立即中止判重、原件保留原地并记警告日志。
    - 回收移动失败或撤销日志写盘失败时保留原件（若已移动则通过 `FileSafetyHelper.SafeMove` 回滚回原路径并清理空日期夹），记警告日志并返回失败，不删除源文件。
    - 30 天过期清理 `PurgeExpired`：低配机友好，只扫描 `_Config/recycle/` 下一层 `yyyy-MM-dd` 日期夹；清理超过 30 天的文件（清 `ReadOnly`）与空日期夹，并调用 `OperationLogManager.MarkExpiredDedupeRecycleRecords` 标记对应日志记录过期。
  - **可撤销记录与撤销恢复（`src/SlideKeeper.Core/Models/OperationLog.cs`、`OperationLogManager.cs`、`SettingsDialog.cs`）**：
    - `OperationLogEntry` 新增 `ActionDedupeRecycle = "DedupeRecycle"` 及可选字段 `RecyclePath`、`DuplicateLibraryPath`、`IsExpired`、`ExpiredAt`；`UndoArchiveResult` 新增 `Action`、`RestoredWithRename`。
    - `OperationLogManager` 新增 `AppendDedupeRecycleRecord` 与 `MarkExpiredDedupeRecycleRecords`；`UndoLatestArchive` 支持 `DedupeRecycle`：回收件已过期清理（`IsExpired`）时明确返回失败（`ErrorCode = "RecycleExpired"`）；未过期时恢复回原路径，原路径已被占用时绝不覆盖，自动落同目录唯一名（`原名 (已恢复).ext` / `原名 (已恢复 2).ext` …）并在 `RestoredSourcePath` 与 `Message` 报实际落点，同时写入 `UndoExemptionManager` 防回吸豁免（若还原点位于课件库内且索引存在，同步 `LibraryIndexManager.UpsertFile`）。
    - `SettingsDialog.BuildUndoRowDescription` 针对 `DedupeRecycle` 展示原文件名与「判重回收」/「判重回收已过期」状态文案。
  - **判重哈希快照与全仓删源路径统一改走回收区（共 5 处判重删源路径全部改道）**：
    - `FileFingerprintHelper.FindDuplicateInLibrary` 新增返回 `out SourceFileSnapshot sourceSnapshotAtHash` 的 4 参重载；`FileSafetyHelper.ResolveUniqueDestination` 新增返回 `out string matchedDuplicatePath, out SourceFileSnapshot sourceSnapshotAtHash` 的 6 参重载。
    - 路径 1：`src/SlideKeeper.Agent/SerialMoveQueue.cs` `ProcessItem` → `HandleDuplicateDestination` 调用点 1（`FindDuplicateInLibrary` 指纹查重命中，仅 `QueueOperation.Move`；`Copy` 语义保持不删源）。
    - 路径 2：`src/SlideKeeper.Agent/SerialMoveQueue.cs` `ProcessItem` → `HandleDuplicateDestination` 调用点 2（`ResolveUniqueDestination == null` 目标同路径重复，仅 `QueueOperation.Move`；`Copy` 语义保持不删源），且判重前顺带执行 `PurgeExpired`，复查变更中止后队列释放路径锁以便下轮扫描重新判定。
    - 路径 3：`src/SlideKeeper.Core/DriveSweepPreviewManager.cs` `ExecuteConfirmedPreview` 调用点 1（`FindDuplicateInLibrary` 命中；仅改判重删源为回收区，`SourceMissing`/`SourceChanged` 分别计入跳过、`MoveFailed`/`LogWriteFailed` 计入 `FailedCount`，不计入 `DeduplicatedCount`）。
    - 路径 4：`src/SlideKeeper.Core/DriveSweepPreviewManager.cs` `ExecuteConfirmedPreview` 调用点 2（`ResolveUniqueDestination == null` 命中；同上，其余全盘预览/确认只搬当批逻辑未动）。
    - 路径 5：`src/SlideKeeper.Viewer/ReclassifyHelper.cs` `MoveSlideToSubject` 改科合并删源路径（`ResolveUniqueDestination == null` 同名同内容合并改走回收区，回收失败返回失败并保留原件与索引；合并成功不再改写早期 `Move` 日志 `DestPath`，确保先撤合并再撤归档的两步连环撤销不误伤目标科文件）。
    - `src/SlideKeeper.Agent/AgentServiceHost.cs`：启动初始化（`TryInitializeServices`）时调用 `CleanupExpiredDedupeRecycle` 执行 30 天过期清理并同步过期日志记录。
  - **测试增量（仅增不减）**：
    - `src/SlideKeeper.Core.Tests/DedupeRecycleTests.cs` + `Program.cs` 第 28 组：覆盖判重入回收区与逐字节撤销、原路径占用/双重占用唯一名恢复、跨卷 `.part` 回收与只读源、哈希后改大小/改时间/消失中止保留、回收目标被占/注入移动失败/日志 `.tmp` 阻塞回滚保留、31 天清理标记过期报 `RecycleExpired` 与 29 天保留可撤销、以及 `DriveSweepPreviewManager.ExecuteConfirmedPreview` 两处判重进回收区与失败保留。
    - `src/SlideKeeper.Agent.Tests/DedupeRecycleAgentTests.cs` + `Program.cs` 第 21 组：覆盖 `SerialMoveQueue` 两处 Move 判重进回收区与撤销、`CopyToLibrary` 不删源不进回收区、哈希后改大小/改时间中止与下轮重新判定归档、回收失败保留原件记警告日志，以及 `AgentServiceHost` 启动清理 31 天与保留 29 天回收项。
    - `src/SlideKeeper.Viewer.Tests/DedupeRecycleViewerTests.cs` + `Program.cs` 第 35 组：覆盖改科合并走回收区与两步连环撤销、回收失败保留原件与索引，以及 `SettingsDialog.BuildUndoRowDescription` / 占用重命名恢复 / 过期撤销反馈。
- **验证（`/home/hatch/workspace/tools/dotnet/dotnet` + `/home/hatch/workspace/tools/mono-local`）**：
  - Clean Release 编译：
    - `src/SlideKeeper.sln`：`Build succeeded. 0 Warning(s), 0 Error(s)`
    - BYOK（`-p:SlideKeeperByok=true`）：`Build succeeded. 0 Warning(s), 0 Error(s)`
    - NoAI（`-p:SlideKeeperNoAi=true`）：`Build succeeded. 1 Warning(s), 0 Error(s)`（仅既有 `MainForm.cs(57,22) CS0169`）
  - 三套测试汇总（均 `FAIL=0`）：
    - `SlideKeeper.Core.Tests.exe`：`=== 测试汇总: PASS=927, FAIL=0 ===`（较基线 `801` 净增 `+126`）
    - `SlideKeeper.Agent.Tests.exe`：`=== 测试汇总: PASS=663, FAIL=0 ===`（较基线 `605` 净增 `+58`）
    - `SlideKeeper.Viewer.Tests.exe`（无头）：`=== 测试汇总: PASS=2830, FAIL=0 ===`（较基线 `2788` 净增 `+42`）
  - `--xvfb-smoke`：`XVFB_SMOKE_OK banner=已归档 1 份课件（重复清理 0，失效/变更跳过 0，失败 0）。 callbacks=1 confirmed=False`
- **未验**：Windows 真机跨盘符真实卷间移动与只读 ACL 场景仍待真机验收；本单未改动版本号（维持 `2.1.5.0`）。

## v2.1.6 单4 DPAPI + 排障包 + 说明修订（2026-12-12）
- 自定义 AI Key 改 DPAPI CurrentUser（ISecretProtector 抽象，fake 可注入）；旧明文加载时迁移加密，ai-settings* 备份残留一并清除；加密失败报错且绝不落明文；Load 容忍 UTF-8 BOM。
- Core 新增 DiagnosticPackageExporter：白名单四条目（summary/operation-summary/脱敏 agent.log/viewer.log 尾部≤200 行），排除凭据、配置全文、AI 缓存、thumb-cache、规则与课件清单；设置加「导出排障包」按钮。
- 安装说明源文件入 assets/manual/安装说明.txt，删「整包发 _Config」改排障包指引；manual.html 无同类指引；使用说明 PDF 未含该指引，未重生成。
- 测试：Core 956 / Agent 663 / Viewer 2850，FAIL=0（Linux Mono 实测；DPAPI 真机与 WPS 实机未验）。
