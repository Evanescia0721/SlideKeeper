# SlideKeeper 阶段 9-C 交付说明 (STAGE9C_NOTES)

## 1. 任务执行概要

严格按 `docs/DISPATCH_STAGE9C.md` 完成阶段 9-C（打开方式路由改造 + 顶栏字号开关 + 学科胶囊自动换行），遵循既有工程红线：
- 目标框架维持 `net46`、语言版本 `C# 7.3`，零新增 NuGet 依赖；
- 配置模型禁用 `Dictionary`，全仓零 `SearchOption.AllDirectories`；
- 保持现行定稿视觉风格与尺寸下限（文件名 ≥20pt、按钮 ≥20pt、学科胶囊 ≥18pt、列表行高 ≥96px、顶栏无副标题、配色 `#0EA5A3` + `#FF6B4A` 不变）；
- 未升版本号（维持 `1.4.0.0`），未执行打包。

---

## 2. 改动文件清单

### 2.1 新增文件
- `src/SlideKeeper.Core/OfficeSuiteDetector.cs`：新增软件探测类 `OfficeSuiteDetector`、`OfficeSuiteApp`、`OfficeSuiteDetectionResult`、`UninstallAppEntry`、`OfficeProbeContext`。
- `src/STAGE9C_NOTES.md`：本交付说明文档。

### 2.2 修改文件
- `src/SlideKeeper.Core/Models/AppConfig.cs`：新增 `[DataMember(Order = 13)] public string ViewerFontScale`（取值 `Standard` / `Large`，默认 `Standard`）、存在性标记 `HasViewerFontScaleField` 及静态规范化/判定方法 `NormalizeViewerFontScale`、`IsLargeFontScale`。
- `src/SlideKeeper.Core/ConfigManager.cs`：新增 `MergeMissingViewerFontScaleDefault(AppConfig)`，在 `LoadOrCreateDefaults` 中对缺少 `ViewerFontScale` 的旧 `config.json` 自动补齐 `"Standard"` 并原子写回（已有配置不触发多余改写）。
- `src/SlideKeeper.Viewer/SlideLauncher.cs`：重写按扩展名路由逻辑与 `DecideLaunch`（扩展 `LaunchMethod` 与 `LaunchResult.MissingSoftwareName`），移除旧 3 参 `DecideLaunch` 重载并迁移全仓调用方，接入 `OfficeSuiteDetector` 探测与 `ShellOpen` 兜底，提供可注入启动器/兜底委托的核心执行函数，全失败时返回包含缺失软件中文名的明确失败信息。
- `src/SlideKeeper.Viewer/FontFamilyResolver.cs`：新增字号档位纯函数与集中缩放辅助（`StandardUiScaleFactor = 1.0f`、`LargeUiScaleFactor = 1.25f`、`ResolveUiScaleFactor`、`ToggleViewerFontScale`、`FormatFontScaleToggleText`、`ScalePointSize`、`ScaleLogicalPx`）。
- `src/SlideKeeper.Viewer/FontManager.cs`：新增集中 UI 缩放入口 `CurrentUiScaleName`、`UiScaleFactor`、`ResolveScaleFactor`、`SetUiScale`、`ScalePointSize`、`ScaleLogical`；`CreateFont` 统一按 `ScalePointSize` 取值（`Standard` 档保持原字号/原像素不变，`Large` 档统一乘 `1.25f`）。
- `src/SlideKeeper.Viewer/CapsuleButton.cs`：以 `GetEffectiveScale() = DpiHelper.GetScale(this) * FontManager.UiScaleFactor` 统一度量与前置图标尺寸（`Standard` 档 `1.0f` 零像素变化，`Large` 档同比例放大）。
- `src/SlideKeeper.Viewer/HeaderBarPanel.cs`：
  - 顶栏右上角时钟胶囊左侧新增轻量胶囊按钮「字号：标准」/「字号：大屏」（复用 `CapsuleButton` 胶囊画法、`20pt` 字体、蓝绿选中态/浅灰描边未选中态）与事件 `FontScaleToggleClicked`；
  - `HeaderBarLayoutHelper` 保留原有 8 参重载并新增支持字号按钮的 10 参重载，仍不含副标题区域；
  - 新增 `ApplyFontScale` / `SyncFontScaleButtonState` 支持运行时即时重建顶栏与搜索框字体。
- `src/SlideKeeper.Viewer/SearchBoxControl.cs`：新增 `RebuildFonts()`，高/图标尺寸按 `FontManager.ScaleLogical` 适配集中缩放。
- `src/SlideKeeper.Viewer/FilterCardPanel.cs`：
  - 新增纯布局计算辅助 `FilterFlowLayoutHelper`（`ChipGapLogical = 12`、`MinChipHeightLogical = 50`、`ChipFontSizePt = 18F`、`CreateSubjectFlowOptions()`、`ComputeWrappedFlowMetrics()`）；
  - 确认 `_subjectFlow` 与 `_timeFlow` 为 `FlowLayoutPanel`（`WrapContents = true`、`FlowDirection = LeftToRight`），胶囊间距统一调整为 `12px`；
  - 修复折行宽度未计入 `Margin.Right = gapX` 导致的尾项折行高度低估问题，并在 `LayoutChipFlow` 内以目标宽度调用 `flow.PerformLayout()` 后取 `Math.Max(metrics.TotalHeight, laidOutBottom)` 防止截断，同时在切换选中胶囊（字重变化）与 `RebuildFonts()` 时重算高度。
- `src/SlideKeeper.Viewer/ResultBarPanel.cs`、`src/SlideKeeper.Viewer/HintBarPanel.cs`、`src/SlideKeeper.Viewer/SlideRow.cs`、`src/SlideKeeper.Viewer/ToggleSwitchControl.cs`、`src/SlideKeeper.Viewer/SettingsDialog.cs`、`src/SlideKeeper.Viewer/ReclassifyDialog.cs`：支持 `RebuildFonts()` 即时重建字体，关键行高/按钮/图标/间距走 `FontManager.ScaleLogical`（`Standard` 档保持一像素不动，`Large` 档等比例 `×1.25`）。
- `src/SlideKeeper.Viewer/MainForm.cs`：
  - 启动加载配置后同步应用 `AppConfig.ViewerFontScale`；
  - 响应顶栏 `FontScaleToggleClicked` 切换并持久化 `ViewerFontScale`，即时重建全界面字体与列表行并重排（无需重启程序）；
  - 行点击与「编辑」点击失败时统一通过 `ExecuteLaunchWithBanner` 弹出顶部错误横幅明确提示，绝不静默。
- 测试工程增量更新：
  - `src/SlideKeeper.Core.Tests/Program.cs`：新增 `Test14_Stage9cOfficeSuiteDetectorAndFontScaleConfig`。
  - `src/SlideKeeper.Viewer.Tests/Program.cs`：更新 `Test05_DecideLaunch`（迁移 `DecideLaunch` 签名并改写 5 处路由预期），新增 `Test14_Stage9cLauncherFontScaleAndFlowWrap`。

---

## 3. 核心设计说明

### 3.1 `OfficeSuiteDetector` 探测源与解耦设计
- **探测顺序**：
  1. 注册表 `App Paths`（`HKLM` / `HKCU` × 64/32 位视图，读取默认值与 `Path` 值）；
  2. 注册表 `Uninstall` 键（`HKLM` / `HKCU` × 64/32 位视图，解析 `DisplayIcon`（剥离引号与 `,0` 图标索引）、`InstallLocation` 与 `UninstallString` 命令行提取路径）；
  3. 常见安装目录（`ProgramFiles` / `ProgramW6432` / `ProgramFiles(x86)` / `%LOCALAPPDATA%` / `%APPDATA%` 下的 `Microsoft Office`、`Kingsoft\WPS Office`（含版本号降序一层目录）、`Seewo\EasiNote5`/`EasiNote`/`EasiNote3`、`HiteVision\HiteTouchPro`/`HiteBoard` 等）。
- **覆盖目标**：Microsoft PowerPoint（`POWERPNT.EXE`）、WPS 演示（`wpp.exe`）、WPS 文字（`wps.exe`）、希沃白板 EasiNote（`EasiNote.exe` / `EasiNote5.exe` / `EasiNote3.exe` / `SeewoEasiNote.exe` / `swenlauncher.exe`）、鸿合白板（`HiteTouchPro.exe` / `HiteBoard.exe` / `HiteTouch.exe` / `HiteBoardPro.exe`）。
- **可测性解耦**：`DetectExecutable(app, context, fileExists)` 与 `DetectAll(context, fileExists)` 接受注入的 `OfficeProbeContext` 与 `Func<string, bool> fileExists` 候选路径存在性委托，单元测试无需依赖宿主机注册表或真实磁盘即可覆盖全部探测路径与命中优先级。

### 3.2 `SlideLauncher` 格式路由与失败提示
- `.ppt/.pptx/.pps/.ppsx`：优先 WPS 演示放映（`wpp.exe /s "..."`），无 WPS 或启动失败时回落 PowerPoint 放映（`POWERPNT.EXE /s "..."`），两者均失败才 `ShellOpen`。
- `.dps`：WPS 演示放映（`wpp.exe /s "..."`），无 WPS 才 `ShellOpen`（不借道 PowerPoint）。
- `.doc/.docx/.wps`：探测到 WPS 文字（`wps.exe`）直接传入带引号文件路径打开，否则 `ShellOpen`。
- `.enb/.enbx`：探测到希沃白板可执行文件直接带文件参数打开，否则 `ShellOpen`。
- `.hht/.hhtx`：探测到鸿合白板可执行文件直接带文件参数打开，否则 `ShellOpen`。
- `.pdf/.iwb/.notebook/.flipchart/.flp`：直接走 `ShellOpen`。
- **失败不静默**：当可执行文件未探测到且 `ShellOpen` 也失败（返回 `false` 或抛异常）时，返回 `Success = false`、`MissingSoftwareName` 及包含缺失软件中文名的错误文案（如「打不开这个课件，这台电脑上没找到希沃白板软件」），`MainForm` 在顶部横幅（`#FDE8E8` 底 / `#EB5757` 字，持续 8 秒或点击关闭）明确展示给用户。

### 3.3 字号切换与即时生效
- `AppConfig.ViewerFontScale` 支持 `"Standard"`（默认）与 `"Large"`，旧 `config.json` 加载时由 `ConfigManager` 自动补齐 `"Standard"`；
- 所有字号与比例尺寸统一通过 `FontManager` 集中缩放点（`Standard = 1.0f`，`Large = 1.25f`）：`Standard` 档保持原有逻辑尺寸与字号零改动；`Large` 档将字体与行高/按钮/胶囊等逻辑尺寸等比乘 `1.25`；
- 顶栏右上角点击「字号：标准」/「字号：大屏」后立即保存至 `config.json` 并重建主窗体、顶栏、搜索框、筛选卡片、结果栏、底部提示条及全部 `SlideRow` 字体与布局，**无需重启程序即可即时生效**。

### 3.4 学科胶囊 `FlowLayoutPanel` 自动换行
- `FilterCardPanel._subjectFlow` 使用 `FlowLayoutPanel`（`WrapContents = true`、`FlowDirection = LeftToRight`），胶囊水平与垂直间距统一为 `12px`（随 DPI 与字号档等比缩放）；
- 修正换行宽度判断（计入 `Margin.Right = gapX`）并在真实 `PerformLayout()` 后取最大子控件底边作为容器高度下界，确保窗口最大化、窄窗或大屏字号档下均平滑自动折行，无横向溢出或底部裁切。

---

## 4. 旧测试改写清单与全量编译/测试结果

### 4.1 因新路由改写的原有 Viewer 测试用例（`Test05_DecideLaunch`）
`Test05_DecideLaunch` 保持 16 项断言总数不变，全数迁移为新版 `SlideLauncher.DecideLaunch` 签名，其中按新路由规则更新 **5 处**既有断言：
1. `.pptx`（WPS 与 PowerPoint 同在时）：原断言 `LaunchMethod.PowerPointSlideshow` → 更新为 `LaunchMethod.WpsSlideshow`；
2. `.hhtx`（鸿合白板在场时）：原断言 `LaunchMethod.ShellOpen` → 更新为 `LaunchMethod.HiteBoard`；
3. `.enbx`（希沃白板在场时）：原断言 `LaunchMethod.ShellOpen` → 更新为 `LaunchMethod.SeewoEasiNote`；
4. `.dps`（WPS 演示在场时）：原断言 `LaunchMethod.ShellOpen` → 更新为 `LaunchMethod.WpsSlideshow`；
5. `.wps`（WPS 文字在场时）：原断言 `LaunchMethod.ShellOpen` → 更新为 `LaunchMethod.WpsWriter`。

### 4.2 全量 Release 编译与 Mono 单元测试实测
- **编译命令**：
  ```bash
  /home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental
  ```
  结果：**`0 Warning(s), 0 Error(s)`**（全部 6 个 `net46` + `C# 7.3` 工程通过）。

- **Mono 单元测试实测（Linux `Mono 6.8.0.105`）**：
  - `SlideKeeper.Core.Tests`：**`PASS=330, FAIL=0`**（阶段 9-B 基线 `304`，净增 **`+26`** 项，新增 `Test14` 覆盖 `OfficeSuiteDetector` 探测源优先级/五类软件命中与未命中/路径解析及 `ViewerFontScale` 旧配置自动补齐与 `Large` 往返持久化）；
  - `SlideKeeper.Agent.Tests`：**`PASS=301, FAIL=0`**（与阶段 9-B 基线 `301` 一致，全绿）；
  - `SlideKeeper.Viewer.Tests`：**`PASS=321, FAIL=0`**（阶段 9-B 基线 `243`，净增 **`+78`** 项，改写 `Test05` 中上述 5 处路由断言，新增 `Test14` 覆盖完整格式路由与中文缺失提示、`OfficeSuiteDetector`、配置与集中缩放纯函数、顶栏五要素防重叠及 `FlowLayoutPanel` 12px 自动换行结构断言）。

---

## 5. 环境限制与 Windows 实机待验清单

- **无头环境限制**：当前 Linux Mono 测试环境无 X11 显示（`DISPLAY` 为空），无法运行真实 WinForms GUI 窗体及读取真实 Windows 注册表与软件安装目录；`OfficeSuiteDetector`、`SlideLauncher` 与 `FlowLayoutPanel` 真实渲染/Win32 `ShellExecute` 行为已通过可注入委托、纯布局计算与反射断言在单元测试中覆盖，实机交互与真实注册表路径仍需在 Windows 教室机最终核验。
- **建议 Windows 实机验收项**：
  1. 教室机点击 `.pptx`/`.pps`/`.dps`/`.docx`/`.wps`/`.enbx`/`.hhtx`/`.pdf` 验证实际打开程序优先级与全屏放映；测试卸载/缺失白板软件的格式确认顶部红色提示横幅出现明确中文提示；
  2. 点击顶栏右上角「字号：标准 / 字号：大屏」验证即时放大 `1.25×`、重启程序后配置记忆保留、以及旧 `config.json` 自动补齐；
  3. 在不同屏幕分辨率与窗口尺寸下检查学科胶囊 `12px` 间距自动换行与顶栏五要素排版，确认无横向溢出或文字截断。
