# SlideKeeper 阶段 3 交付说明 (STAGE3_NOTES)

## 1. 交付文件清单

### 解决方案更新
- `src/SlideKeeper.sln` — 加入 `SlideKeeper.Viewer`（`{E4A7C1D8-6F32-4B9E-8C41-3A9D5E7B2C55}`）与 `SlideKeeper.Viewer.Tests`（`{9D3B5F21-8E14-4C7A-A629-5C8E1B4D7F66}`）工程；`SlideKeeper.Core` 与 `SlideKeeper.Agent` 代码保持原样未改动。

### 晚修大屏触控查看器 `SlideKeeper.Viewer`
- `src/SlideKeeper.Viewer/SlideKeeper.Viewer.csproj` — SDK 风格 `WinExe`（`net48` + `LangVersion 7.3` + `Microsoft.NETFramework.ReferenceAssemblies` `PrivateAssets="All"`），仅引用 `SlideKeeper.Core` 与 BCL `System.Windows.Forms` / `System.Drawing`，不引用 `SlideKeeper.Agent`，零第三方依赖，并挂载 `app.manifest`。
- `src/SlideKeeper.Viewer/app.manifest` — 声明 `<dpiAware>true</dpiAware>` 与 `<dpiAwareness>PerMonitorV2</dpiAwareness>` 及 Windows 7~11 兼容性声明。
- `src/SlideKeeper.Viewer/App.config` — `.NET Framework 4.8` 运行时配置。
- `src/SlideKeeper.Viewer/Properties/AssemblyInfo.cs` — 程序集元数据与 `[assembly: InternalsVisibleTo("SlideKeeper.Viewer.Tests")]`。
- `src/SlideKeeper.Viewer/Program.cs` — 入口 `Main`：在创建任何窗体前调用 `user32!SetProcessDpiAwarenessContext((IntPtr)(-4))`（老系统静默回落），注册 `Application.ThreadException` 与 `AppDomain.CurrentDomain.UnhandledException` 全局兜底，启动 `MainForm`，关闭主窗体后进程彻底退出不留后台。
- `src/SlideKeeper.Viewer/ViewerConfigLoader.cs` — 复用 `ConfigManager.LoadOrCreateDefaults(LibraryRoot\_Config)` 加载 `AppConfig` 与 `RulesConfig`（兼容 `D:\课件库` 与预存的 `D:\班级课件库`，无盘符时静默回落内存默认配置不写 C 盘）。
- `src/SlideKeeper.Viewer/LibraryScanner.cs` — 独立无 UI 的只读扫描类 `LibraryScanner.Scan`：仅枚举 `LibraryRoot\学科\{yyyy-MM}` 两层目录（包含 `待分类`，跳过 `_Config`），校验忽略前缀与白名单扩展名，复用 `ClassifierEngine.IsAnswerFile` 判定 `IsAnswer`，以 `LastWriteTime` 为 `FileTime` 并按时间倒序排列。
- `src/SlideKeeper.Viewer/SlideQueryHelper.cs` — 枚举 `TimeRangeFilter`（`Last3Days`/`Last7Days`/`ThisMonth`/`All`）与纯函数 `SlideQueryHelper.Filter(items, subject, range, answerOnly, now)`。
- `src/SlideKeeper.Viewer/SlideDisplayHelper.cs` — 纯函数 `FormatDisplayName`（去除 `MMdd_`、`yyyyMMdd` 前缀，防年份误删及纯日期主名变空）与 `FormatRelativeTime`（`今天 HH:mm` / `昨天 HH:mm` / `MM-dd HH:mm`）。
- `src/SlideKeeper.Viewer/SlideLauncher.cs` — 静态启动类：提供纯决策函数 `DecideLaunch(path, powerPointExists, wpsExists)`（返回 `LaunchMethod`：`PowerPointSlideshow` / `WpsSlideshow` / `ShellOpen`），实际 `OpenSlideshow` 按 `HKLM\...\App Paths\POWERPNT.EXE` → WPS（`App Paths\wpp.exe` 或 `Program Files\Kingsoft\WPS Office\*\office6\wpp.exe` 一层版本目录）→ `ShellOpen` 逐级降级；`OpenEdit` 走系统默认关联打开；全路径 `try/catch` 兜底返回 `"打开失败..."` 结果不崩溃。
- `src/SlideKeeper.Viewer/ReclassifyHelper.cs` — 改科纯路径计算 `ExtractMonthFolderName` / `ComputeTargetDirectory`（保留原 `yyyy-MM` 月份目录名，无则回落 `FileTime` 的 `yyyy-MM`），以及 `MoveSlideToSubject`（调用 `FileSafetyHelper.ResolveUniqueDestination` 与 `FileSafetyHelper.SafeMove`，同名同大小删源并提示已合并，同名不同大小自动编号，异常安全返回状态文字）。
- `src/SlideKeeper.Viewer/DpiHelper.cs` — `DeviceDpi` 比例查询与 `Microsoft YaHei UI` 字体构建辅助。
- `src/SlideKeeper.Viewer/ColorHelper.cs` — 规格 3.4 浅灰底 `#F2F2F2`、纯白卡片、深黑字配色常量、安全 Hex 色值解析及圆角路径构造。
- `src/SlideKeeper.Viewer/CapsuleButton.cs` — 触控友好圆角胶囊按钮控件（禁用双击样式以防快点吞点击，支持左侧学科色点、选中实色填充白字及高 DPI 下按测量文本高度自撑开）。
- `src/SlideKeeper.Viewer/SlideRow.cs` — 行高 `≥68px`（逻辑 `84px` 起）的 `UserControl` 卡片行：自绘白色圆角卡片、左侧学科彩色圆角徽章、中间 `16pt` 相对时间（含 `答案/讲评` 标记）+ `19pt` 加粗去前缀文件名、右侧 `[编辑]` 与 `[改科]` 两个大按钮（逻辑高 `50px`、`14px` 间距）；主区域单击直接放映，拖拽超过阈值触发滚动并抑制误触打开。
- `src/SlideKeeper.Viewer/ReclassifyDialog.cs` — 改科弹窗：3 列大按钮网格（每科 `≥64px` 高带色点 + `[待分类]` + `[取消]`），点击后直接落盘移动；失败时窗内一行红字状态提示（绝无 `MessageBox` 轰炸），成功关闭后由主窗体刷新并展示顶部提示条。
- `src/SlideKeeper.Viewer/MainForm.cs` — 主窗体（启动最大化、标题「课件库」、`AutoScaleMode.Dpi`）：顶部两行固定过滤栏（行1 `[全部]` + 各学科色点胶囊 + `[待分类]`；行2 `[近3天]` 默认选中 `[近7天]` `[本月]` `[全部]` + 右侧 `18pt` `[仅看答案/讲评]` 开关）+ 顶部短暂提示条 + 可滚动卡片列表区（上限渲染 300 条并底部提示、空状态居中大字 `"这个范围里还没有课件"`）。

### 测试工程 `SlideKeeper.Viewer.Tests`
- `src/SlideKeeper.Viewer.Tests/SlideKeeper.Viewer.Tests.csproj` — SDK 风格 `net48` + `LangVersion 7.3` 控制台工程，不引用 `System.Windows.Forms`。
- `src/SlideKeeper.Viewer.Tests/App.config`、`src/SlideKeeper.Viewer.Tests/Properties/AssemblyInfo.cs`、`src/SlideKeeper.Viewer.Tests/TestAssert.cs`、`src/SlideKeeper.Viewer.Tests/Program.cs` — 覆盖 `LibraryScanner`、过滤纯函数（近 3 天 72h 边界/仅看答案/学科/组合/本月/近 7 天）、显示名去前缀、相对时间格式、`DecideLaunch` 与缺失文件兜底、改科目标路径计算及磁盘移动/合并/编号去重全部 6 组测试。

---

## 2. 列表实现方案的选择与理由

采用 **可滚动双缓冲 `Panel` (`AutoScroll=true`) + 轻量自绘 `SlideRow` (`UserControl`) 卡片行**，而非 `ListView (Details)`：

1. **行内大按钮触控与点击可靠性**：教室大屏最核心的操作是直接点行尾 `[编辑]` 与 `[改科]`（高 `≥48px`、间距 `≥12px`）。`ListView` 原生不支持可靠的行内子按钮点击与独立按压态反馈，强行用 `DrawSubItem` + 命中坐标计算不仅在 150%/200% DPI 下易错位，还容易与行选中/焦点抢占冲突。`SlideRow` 内仅放置两个真实 `CapsuleButton` 子控件，按钮点击响应稳定且焦点边界清晰。
2. **控制 Win32 句柄与渲染性能**：`SlideRow` 左侧学科徽章、中间相对时间与大字加粗文件名全部在 `OnPaint` 内一次自绘完成，每行仅包含 2 个子控件（`300` 行上限共 `600` 个子句柄，远低于 Win32 句柄上限），同时每次筛选刷新前显式 `Dispose()` 释放旧行控件和字体资源，避免长期切换筛选产生 GDI/USER 句柄泄漏。
3. **触摸滚动体验与防误触**：可滚动 `Panel` 原生接入 Windows 触摸平移消息（`WS_VSCROLL` / `WM_GESTURE`），未自造任何惯性物理引擎；同时 `SlideRow` 内增加基于屏幕坐标位移阈值（`10px` 逻辑像素）的拖拽识别——当部分教学白板驱动将触摸滑动模拟为鼠标拖拽时，超过阈值即驱动 `AutoScrollPosition` 1:1 跟随滚动并自动取消行点击，避免滑列表时误打开 PPT 放映。

---

## 3. 本机编译与单元测试情况

- 本机 Linux 环境（.NET SDK `8.0.428` + `Mono`）：
  - 执行 `dotnet restore src/SlideKeeper.sln --source ~/.nuget/packages` 与 `dotnet build src/SlideKeeper.sln -c Release --no-restore`：全部 6 个工程编译通过（`0 Warning(s), 0 Error(s)`）。
  - 执行 `mono src/SlideKeeper.Core.Tests/bin/Release/net48/SlideKeeper.Core.Tests.exe`：`PASS=78, FAIL=0`。
  - 执行 `mono src/SlideKeeper.Agent.Tests/bin/Release/net48/SlideKeeper.Agent.Tests.exe`：`PASS=71, FAIL=0`。
  - 执行 `mono src/SlideKeeper.Viewer.Tests/bin/Release/net48/SlideKeeper.Viewer.Tests.exe`：`PASS=55, FAIL=0`。
- **说明**：受限于本机 Linux 环境，**未运行** `SlideKeeper.Viewer.exe` WinForms 界面；界面布局、高 DPI 缩放、真实触屏拖拽及 PowerPoint/WPS 拉起需在 Windows 实机验证。

---

## 4. Windows 实机手测清单

### 4.1 150% / 200% DPI 缩放检查
1. 分别在 Windows 显示设置 **100%**、**150%**、**200%** 缩放下启动 `SlideKeeper.Viewer.exe`（可拖入高分屏 / 副屏测试 PerMonitorV2 动态切换）。
2. 核对窗口默认最大化、标题为「课件库」、浅灰底 `#F2F2F2`、白底卡片、黑字，正文和相对时间清晰易读且无文字截断或按钮文字溢出。
3. 核对顶部行 1 学科胶囊（含 `[全部]`、各科彩色圆点、`[待分类]`）与行 2（`[近3天]` 默认高亮、`[近7天]`、`[本月]`、`[全部]`、右侧 `[仅看答案/讲评]`）在 150%/200% 下不重叠、不裁剪；各行高度 `≥68px`、`[编辑]` / `[改科]` 间距充足不粘连。
4. 在高 DPI 屏上点击 `[改科]` 打开 `ReclassifyDialog`，确认学科网格按钮、色点、底部状态文字与 `[取消]` 均完整显示。

### 4.2 列表交互、筛选组合与 300 条上限/空状态
1. 在 `D:\课件库` 造不同学科、不同月份（含今天/昨天/更早、`1128_` 与 `20261128` 前缀、含「答案/解析」与非答案文件）测试数据。
2. 分别切换「学科 × 时间范围 × 仅看答案/讲评」，核对列表立即刷新且三条件叠加结果准确。
3. 在触控大屏上用手指直接在课件行主区域上下滑动滚动列表：确认流畅滚动且不会在松手时误触发打开课件。
4. 选择无结果的组合（或空库状态），确认列表区中央显示大字 **「这个范围里还没有课件」**。
5. （可选压力测试）生成超过 300 个白名单测试文件，确认仅渲染前 300 条并在底部显示超出提示文字，滚动不卡顿。

### 4.3 改科与磁盘核对
1. 对 `待分类\2026-10\1015_测试课件.pptx` 点击 `[改科]` → 选择「物理」：确认弹窗关闭后列表立即刷新，顶部提示条显示已移至「物理」，并在磁盘核对文件已从 `D:\课件库\待分类\2026-10\` 移动到 `D:\课件库\物理\2026-10\`（月份保留 `2026-10`）。
2. 在「数学」和「物理」的同月份目录放同名同大小课件后执行 `[改科]` 合并：确认无 `MessageBox` 弹窗，顶部提示条提示已合并，磁盘源目录文件已删、目标目录保留唯一文件。
3. 准备同名不同大小文件执行 `[改科]`：确认目标目录自动生成 `_2` 后缀文件不覆盖。
4. 用 PowerPoint 打开占用某课件后再尝试改科：确认弹窗内一行红字提示移动失败而不崩溃，原文件完好。

### 4.4 放映启动与编辑打开
1. 在装有 Microsoft PowerPoint 的电脑上单击 `.pptx` 行主区域：确认直接以全屏幻灯片放映模式（`/s`）打开；在仅装 WPS Office 的电脑上确认尝试以 `wpp.exe /s` 打开或正常降级打开。
2. 单击 `.pdf` / `.docx` / `.hhtx` 行主区域：确认调用系统默认关联程序打开。
3. 单击 `[编辑]` 按钮：确认以编辑模式（默认程序打开）启动，且不会同时触发放映。
4. 手工删掉磁盘某文件后在未刷新列表中单击该行：确认界面顶部状态条显示一行 **「打开失败...」**，Viewer 保持运行不崩溃。

### 4.5 关窗进程完全退出
1. 点击右上角关闭按钮（`X`）关闭「课件库」窗口。
2. 打开 **任务管理器 → 详细信息**，核对列表中不存在 `SlideKeeper.Viewer.exe` 残留进程，且系统托盘仅保留 `SlideKeeper.Agent.exe`（若已启动）。

---

## 5. UI 修订（明亮配色与对齐重构）

依据 `docs/DISPATCH_STAGE3_UI.md`（含 21:34/21:38 更新条款）与定稿明亮配色设计图，仅调整 `SlideKeeper.Viewer` 外观与布局及补充 `SlideKeeper.Viewer.Tests` 断言，**功能逻辑（扫描/过滤/放映/改科）与 `Core`/`Agent`/`docs/`/`.github/` 均未改动**。

### 5.1 改动与新增文件清单
- **新增** `src/SlideKeeper.Viewer/SubjectColorPalette.cs` — 独立无 UI 依赖的学科显示色纯映射表（语文 `#EF6461`、数学 `#3D8BFD`、英语 `#51C878`、物理 `#FFB020`、化学 `#B07FE8`、地理 `#2BB3A3`、待分类 `#A7B6C4`），未命中学科自动回退至 `rules.json` 的 `ColorHex`（无效/缺省时回落 `#A7B6C4`）。
- **新增** `src/SlideKeeper.Viewer/HeaderBarPanel.cs` — 顶部纯白（`#FFFFFF`）标题栏，底部 3px 浅蓝分隔线 `#A8D4F5`；左侧为 `#2F9BE8` 圆角图标块 + 垂直居中的「课件库」（`22pt` Bold `#1A6FC4`，无副标题）；右侧为「M月d日 星期X」（中文星期 `一`~`日`）+ 随时间范围筛选动态更新的「近N天共 X 个课件」。
- **新增** `src/SlideKeeper.Viewer/TimeSegmentedControl.cs` — 圆角分段控件（容器底 `#E2EFFC`，选中项纯白 `#FFFFFF` 底 + 亮蓝 `#1A6FC4` 字，支持 `近3天`/`近7天`/`本月`/`全部` 切换与左右键切换，最小逻辑高度 `56px`）。
- **修改** `src/SlideKeeper.Viewer/ColorHelper.cs` — 切换为明亮配色表（窗体底 `#F7FBFF`、正文 `#24313F`、次要文字 `#7FA8C9`/`#8BA1B5`、卡片描边 `#E2EEF8`、开关橙 `#FFB020`、编辑按钮 `#E8F3FE`/`#1A6FC4`、改科按钮 `#FFF3E0`/`#C77400`、格式方块 `#FF7A45`/`#EF6461`/`#8BA1B5`），新增颜色插值 `Blend` 与白底学科文字可读性调整 `GetSubjectTextOnWhiteColor`，并委托 `SubjectColorPalette` 解析学科显示色。
- **修改** `src/SlideKeeper.Viewer/SlideDisplayHelper.cs` — 在保留原有 `FormatDisplayName` 与 `FormatRelativeTime` 逻辑不变的前提下，新增 `FormatFileSize`、`FormatHeaderDate`、`FormatRangeSummary`、`ResolveFileTypeLabel` 及 `ResolveFileTypeColorHex`。
- **修改** `src/SlideKeeper.Viewer/CapsuleButton.cs` — 显式设置 `TextAlign = ContentAlignment.MiddleCenter`、支持全圆角胶囊（`IsPill`），并在带色点绘制分支改为按同一水平中线 `centerY` 手动计算色点与文本的 `Y` 坐标且将 `[色点 + 文本]` 组合水平居中，新增 `ApplyUnifiedSize` 以保证同排胶囊及行内操作按钮严格等高/等宽。
- **修改** `src/SlideKeeper.Viewer/SlideRow.cs` — 重构行内卡片布局：保留左侧 8px 贯穿行高的学科色条 + 固定尺寸（`68x46` 逻辑像素）格式标签小方块（PPT `#FF7A45`、PDF `#EF6461`、DOC/XLS/HHT/ENB 等其他格式 `#8BA1B5`，白字垂直居中、左边缘对齐）+ 统一左边缘的 `19pt` 加粗文件名与 `16pt` 第二行「学科名 · 相对时间 · 文件大小」+ 右侧等宽等高垂直居中的 `[编辑]` 与 `[改科]`；统一使用固定样本测量行高（卡片主体 `≥88px` + 行间距 `12px` 逻辑像素）。
- **修改** `src/SlideKeeper.Viewer/MainForm.cs` — 集成 `HeaderBarPanel`、`TimeSegmentedControl`、全圆角开关 `[仅看答案/讲评]`（开启态 `#FFB020` 白字、关闭态白底橙字描边），统一各区域左右外边距（`24px` 逻辑像素）并强制学科胶囊行内全部按钮等高。
- **修改** `src/SlideKeeper.Viewer/ReclassifyDialog.cs` — 同步套用明亮主题配色与 `ColorHelper.ResolveSubjectColor` 显示色映射。
- **修改** `src/SlideKeeper.Viewer.Tests/Program.cs` — 新增第 7 组单元测试，覆盖学科显示色映射（命中已知学科、未知学科回退 `ColorHex`、非法值回落 `#A7B6C4`）、文件大小格式化、标题栏日期/计数格式化及行内文件格式标签/颜色判定。

### 5.2 圆角与对齐实现说明
- **圆角实现方式**：全部自绘控件（`SlideRow`、`CapsuleButton`、`TimeSegmentedControl`、`HeaderBarPanel` 图标块）均在双缓冲 `OnPaint` 中通过 `SmoothingMode.AntiAlias` + `ColorHelper.CreateRoundedRectPath` 构造圆角 `GraphicsPath` 完成填充与描边（`SlideRow` 卡片圆角半径 `12px` 逻辑像素、描边 `#E2EEF8`、行间距 `12px` 逻辑像素）；其中 `SlideRow` 左侧 `8px` 学科色条使用 `g.SetClip(cardPath)` 裁剪至卡片圆角边界内，避免直角色条溢出圆角轮廓，同时不使用有锯齿的硬裁剪 `Control.Region`。
- **对齐实现方式（布局容器与坐标网格）**：
  - 顶部标题栏 `HeaderBarPanel`（`Panel` 子类）按统一水平外边距 `OuterPaddingXLogical = 24` 与内容区高度 `contentH` 在 `LayoutChildren()` 中精确计算左右两栏 `Label` 坐标，使「课件库」与左侧 `#2F9BE8` 图标块共线垂直居中、右侧日期与课件计数靠右对齐。
  - 学科胶囊栏沿用 `FlowLayoutPanel`（`WrapContents = true`）并在 `MainForm.ApplyTopMetrics()` 中取最大测量高度统一调用 `CapsuleButton.ApplyUnifiedSize` 确保同排等高；`CapsuleButton` 内部色点与文字采用 `TextFormatFlags.NoPadding` 测量并围绕 `rect.Y + rect.Height / 2` 共用同一水平中线 `Y`。
  - 时间切换由自绘 `TimeSegmentedControl` 在单个 `#E2EFFC` 圆角容器内按均分等宽等高矩形绘制 4 个分段，并与右侧 `[仅看答案/讲评]` 在 `_timeAndAnswerBar`（`Panel`）中统一高度且左右贴齐内容区边界。
  - 课件列表在 `ScrollableListPanel`（`AutoScroll = true`）中为每行 `SlideRow` 分配一致的 `X`/`Width`/`Height`；行内按固定网格定位 `8px` 色条、`68x46` 格式标签、`textLeft` 文本左边缘、`ApplyUnifiedSize` 等宽等高的 `[编辑]`/`[改科]` 按钮及固定右边缘。

### 5.3 UI 修订后本机编译与测试结果
- 本机 Linux 环境（`/home/hatch/workspace/tools/dotnet/dotnet` SDK `8.0.428` + `Mono`）：
  - `dotnet build src/SlideKeeper.sln -c Release --no-restore`：全部 6 个工程编译通过（`0 Warning(s), 0 Error(s)`）。
  - `mono src/SlideKeeper.Core.Tests/bin/Release/net48/SlideKeeper.Core.Tests.exe`：`PASS=78, FAIL=0`。
  - `mono src/SlideKeeper.Agent.Tests/bin/Release/net48/SlideKeeper.Agent.Tests.exe`：`PASS=71, FAIL=0`。
  - `mono src/SlideKeeper.Viewer.Tests/bin/Release/net48/SlideKeeper.Viewer.Tests.exe`：`PASS=87, FAIL=0`。
- **说明**：受限于本机 Linux 环境，**未运行** `SlideKeeper.Viewer.exe` 图形界面；上述所有界面配色、标题栏、圆角卡片及高 DPI 对齐效果仍需在 Windows 实机按第 4 节手测清单验收。
- **字号微调补充**：调整 `SlideRow.cs`（`_titleFont` `19F → 20F`、`_actionButtonFont` `18F → 20F`、行内 `[编辑]`/`[改科]` 最小逻辑高度 `52 → 56`、`MinCardHeightLogical` `88 → 96`）与 `MainForm.cs`（学科胶囊 `unifiedPillHeight` 及 `MinHeightLogical` `56 → 64`）；复编 `src/SlideKeeper.sln`（0 警告 0 错误）并通过三套 `mono` 单元测试（Core 78 / Agent 71 / Viewer 87），图形界面仍未在本机运行。
- **按钮字号补漏（REV3）**：按 `docs/DISPATCH_STAGE3_UI_REV3.md` 将剩余 4 处按钮字体由 `18F` 补齐至 `20F`——`MainForm.cs` 第 71 行 `_buttonFont`（`18F → 20F`，学科胶囊按钮）与第 72 行 `_answerButtonFont`（`18F → 20F`，`[仅看答案/讲评]` 开关）、`CapsuleButton.cs` 第 44 行构造函数默认 `Font`（`18F → 20F`）、`ReclassifyDialog.cs` 第 46 行 `_buttonFont`（`18F → 20F`，改科网格按钮与 `[取消]` 按钮）；其余字体与行高/按钮高下限（卡片行高下限 `96`、行内按钮高下限 `56`、顶部学科胶囊行高下限 `64`）保持不变。全量 grep `SlideKeeper.Viewer` 核对后，仅 `HeaderBarPanel._dateFont`、`ReclassifyDialog._titleFont` 两处非按钮文字仍为 `18F`（另有 `TimeSegmentedControl` 颜色混合比例 `0.18f`），已无任何 `18F` 按钮字体。复编 `/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release` 全部 6 个工程通过（`0 Warning(s), 0 Error(s)`），三套 `mono` 单元测试全部通过（Core `PASS=78, FAIL=0` / Agent `PASS=71, FAIL=0` / Viewer `PASS=87, FAIL=0`）；受限于 Linux 环境，本机未运行 `SlideKeeper.Viewer.exe` 图形界面，实际高 DPI 与测量行高表现仍待 Windows 实机验收。

---

## 6. 字体与学科修订

依据 `docs/DISPATCH_STAGE3_FONT.md`，完成 Viewer 内嵌阿里巴巴普惠体 3.0、`✓` 自绘替代及 Core 默认学科删减「信息技术」两项互不相关的修订；**`SlideKeeper.Agent` 及界面配色/布局/字号数值均未改动**。

### 6.1 Viewer 内嵌阿里巴巴普惠体 3.0 与族名映射
- **内嵌资源与内存加载**：
  - `src/SlideKeeper.Viewer/SlideKeeper.Viewer.csproj` 将 `assets/fonts/` 下的三份字体（`AlibabaPuHuiTi-3-55-Regular.ttf` 校验 SHA256 `be33bc8d45ced30fa5c542f6f056565baf85003d4e079522110d76016f8a04e2`、`AlibabaPuHuiTi-3-65-Medium.ttf`、`AlibabaPuHuiTi-3-85-Bold.ttf`）以 `<EmbeddedResource>` 逻辑名 `SlideKeeper.Viewer.Fonts.*` 嵌入 `SlideKeeper.Viewer.exe`（输出目录无任何散装 `.ttf` 文件）。
  - 新增 `src/SlideKeeper.Viewer/FontManager.cs` 与无 `System.Drawing` 依赖的纯映射类 `src/SlideKeeper.Viewer/FontFamilyResolver.cs`，并在 `Program.Main` 创建窗体前调用 `FontManager.Initialize(overrideRoot)`：通过 `Marshal.AllocHGlobal` 拷贝资源字节并保持指针存活至进程结束，调用 `PrivateFontCollection.AddMemoryFont` 加载，同时在 Windows 平台调用 `gdi32.dll!AddFontMemResourceEx` 确保 GDI（`TextRenderer` / `Label`）与 GDI+ 均可命中私有字体。
  - `MainForm`、`HeaderBarPanel`、`TimeSegmentedControl`、`CapsuleButton`、`SlideRow`、`ReclassifyDialog` 全部现有 `CreateFont` 调用已改走 `FontManager.CreateFont`（`DpiHelper.CreateFont` 同步转发至 `FontManager.CreateFont`），原 `Regular` 走普惠 `55 Regular`、原 `Bold` 走普惠 `85 Bold`，全部字号数值保持不变。
- **族名映射实测结果**：
  - 在本机通过 `fc-query` 与 TTF `name` / `OS/2` 表解析实测三份字体元数据：
    - `AlibabaPuHuiTi-3-55-Regular.ttf`：Windows 族名（NameID 1）为 `"Alibaba PuHuiTi 3.0 55 Regular"`（en-US）/ `"阿里巴巴普惠体 3.0 55 Regular"`（zh-CN），子族（NameID 2）为 `"Regular"`，`usWeightClass=400`。
    - `AlibabaPuHuiTi-3-65-Medium.ttf`：Windows 族名（NameID 1）为 `"Alibaba PuHuiTi 3.0 65 Medium"`（en-US）/ `"阿里巴巴普惠体 3.0 65 Medium"`（zh-CN），子族（NameID 2）为 `"Regular"`，`usWeightClass=500`。
    - `AlibabaPuHuiTi-3-85-Bold.ttf`：Windows 族名（NameID 1）与 55 Regular 同族（`"Alibaba PuHuiTi 3.0 55 Regular"` / `"阿里巴巴普惠体 3.0 55 Regular"`），子族（NameID 2）为 `"Bold"`，`usWeightClass=700`（Typographic NameID 16 为 `"Alibaba PuHuiTi 3.0"` / `"阿里巴巴普惠体 3.0"`）。
  - 因此 `FontFamilyResolver.ResolveFamilyMapping` 同时支持「三档独立族名」与「Windows GDI+ 下 `85 Bold` 并入 `55 Regular` 族名且 `IsStyleAvailable(FontStyle.Bold) == true`」两种映射路径。因 Linux 环境不运行 Windows GDI+ `PrivateFontCollection`，**实际 `collection.Families` 返回名称与渲染质感留待 Windows 实机复核**。
- **失败兜底**：任一嵌入资源缺失、加载异常或任一字重未命中时整体回退 `Microsoft YaHei UI`，绝不崩溃或弹窗；仅当 `agent.log` 所在的 `LibraryRoot\_Config` 目录已存在时向同目录 `viewer.log` 追加一行告警，无该目录时不写盘。

### 6.2 「仅看答案/讲评」`✓` 符号处理方式
- 实测三份 TTF 的 `cmap` 表均不含 `U+2713` (`✓`)（`·`、`—`、`→` 均覆盖正常）。
- **选择方案：Graphics 自绘白色对勾折线**。移除了 `MainForm.cs` 中开启态拼接 `"✓ "` 的文本逻辑，在 `CapsuleButton` 新增 `ShowCheckmarkWhenSelected` 属性并在 `DrawCenteredPrefixAndText` / `DrawCheckmarkGlyph` 中以 `SmoothingMode.AntiAlias` + 圆角线帽白色折线在文字左侧自绘对勾，开启态与文字共用水平中线居中。全工程 `src/` 检索已无任何 `✓` / `\u2713` 字符。

### 6.3 默认学科删除「信息技术」与 Core 测试变化
- 删除 `src/SlideKeeper.Core/ConfigManager.cs` 中 `CreateDefaultRulesConfig()` 末尾的「信息技术」整条规则（含 `信息技术`、`编程`、`python`、`算法`、`数据结构`、`流程图`、`二进制`、`数据库` 关键词），其余 9 科名称、颜色、关键词与顺序保持不变；未对已有 `rules.json` 做迁移代码。
- 更新 `src/SlideKeeper.Core.Tests/Program.cs`：原 `PYTHON算法导论.pptx -> 信息技术` 改为断言落入 `待分类`，同时保留英文关键词大小写不敏感断言（新增 `MATH函数专题.pptx -> 数学`）并增加默认学科不包含「信息技术」的校验。`Core.Tests` 总用例数由 `78` 增至 `80`。

### 6.4 修订后本机编译与单元测试结果
- 本机 Linux 环境（`/home/hatch/workspace/tools/dotnet/dotnet` SDK `8.0.428` + `Mono 6.8.0.105`）：
  - `dotnet build src/SlideKeeper.sln -c Release --no-restore`：全部 6 个工程编译通过（`0 Warning(s), 0 Error(s)`）。
  - `mono src/SlideKeeper.Core.Tests/bin/Release/net48/SlideKeeper.Core.Tests.exe`：`PASS=80, FAIL=0`（原 `78`，按 6.3 调整后增至 `80`）。
  - `mono src/SlideKeeper.Agent.Tests/bin/Release/net48/SlideKeeper.Agent.Tests.exe`：`PASS=71, FAIL=0`（未改动）。
  - `mono src/SlideKeeper.Viewer.Tests/bin/Release/net48/SlideKeeper.Viewer.Tests.exe`：`PASS=125, FAIL=0`（原 `87`，新增第 8 组 `38` 项断言覆盖中英文/合并族名映射、缺字重/加载失败回退判定、嵌入资源存在性及 `viewer.log` 条件写入；按派工单要求未在测试中真加载 `PrivateFontCollection`）。
- **说明**：受限于本机 Linux 环境，**未运行** `SlideKeeper.Viewer.exe` 图形界面；阿里巴巴普惠体 3.0 实机加载族名、字重呈现及自绘白色对勾效果需在 Windows 实机验收。
