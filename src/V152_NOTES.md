# SlideKeeper v1.5.2 交付说明（Viewer 侧边栏布局重排 + 今日新增视图）

## 1. 任务边界与红线核查

严格按 `docs/DISPATCH_V152_SIDEBAR.md` 执行 v1.5.2 Viewer 侧边栏布局改造、升版与打包交付：
- **业务与核心隔离**：`SlideKeeper.Core` 与 `SlideKeeper.Agent` 零业务/逻辑改动（仅按派工单升版要求统一将 7 处 `AssemblyInfo.cs` 与 2 处 `app.manifest` 升至 `1.5.2.0`）；`SlideLauncher` 路由、`AppConfig` / `RulesConfig` 配置结构零改动；`SlideQueryHelper` 既有 5 参/6 参 `Filter` 重载过滤语义零改动；
- **编译锁与零新依赖**：全工程维持 `TargetFramework = net46`、`LangVersion = 7.3`，零新增依赖；
- **字号与无副标题红线**：`SlideRow` 文件名 `20pt`、全部按钮（`编辑`/`改科`/`放映`/侧边栏导航项/`设置`/`标准`/`大屏`/`今日新增 N 份`/`完成`/`取消`）均 `>= 20pt`；时间筛选胶囊 `18pt`；顶栏无副标题（`HeaderBrandSubtitle` 与 `SubtitleRect` 均不存在）；
- **字号档与 DPI 重排**：`AppConfig.ViewerFontScale`（标准 `1.0×` / 大屏 `1.25×`）与 `MainForm.WndProc` 拦截 `WM_DPICHANGED (0x02E0)` 均覆盖 `SidebarPanel`、`MainTopStripPanel`、`FilterStripPanel`、`BottomActionBarPanel`、`SearchBoxControl`、`SlideRow` 与 `HintBarPanel`，切换即时生效；
- **未改动旧版包与发布站点**：`release/SlideKeeper-完整安装包*.zip` 与 `netlify-drop/` 保持原样未动。

---

## 2. 改动文件清单

### 2.1 `SlideKeeper.Viewer` 新增 / 修改 / 退役文件
- **修改**：
  - `src/SlideKeeper.Viewer/ColorHelper.cs`：补充侧边栏底色 `#F7FAFA`、分隔线 `#E3ECEC`、顶条分隔线 `#EDF1F1`、侧边栏品牌深蓝绿 `#0B7D7B`、底部搜索药丸填充色 `#F2FAF9` 及导航文字/灰字常量（既有颜色字段全保留）。
  - `src/SlideKeeper.Viewer/SlideQueryHelper.cs`：新增 `TodayNewLabel = "今日新增"`、`IsTodayNew(item, now)`、`CountTodayNew(items, now)` 及 7 参 `Filter(..., bool todayNewOnly)` 重载；既有 5 参/6 参 `Filter` 语义原样保留。
  - `src/SlideKeeper.Viewer/SlideDisplayHelper.cs`：新增 `FormatTopStripCountText(int)` 与 `FormatTodayNewCountText(int)` 纯函数；既有文案常量（`HeaderBrandTitle`、`ClockSubtitleText`、`SearchPlaceholderText`、`BottomHintText`）及无副标题结构保持不变。
  - `src/SlideKeeper.Viewer/DpiHelper.cs`：`Scale(float, int)` 改为内置计算，不再依赖已退役的 `HeaderBarLayoutHelper`。
  - `src/SlideKeeper.Viewer/SearchBoxControl.cs`：外观改造为底部全宽药丸搜索框（高 `76` 逻辑像素，圆角 `Height/2`，填充 `#F2FAF9`，描边 `#0EA5A3` 约 `3px`，蓝绿放大镜与蓝绿 `×` 清空按钮；移除原聚焦外发光 `HaloMarginLogical` / `haloRect`，无橙色、无任何动效/发光）；完整保留 `SearchText`、`ClearSearch()`、`SearchTextChanged`、`SearchPlaceholderText` 与 `Esc` 清空逻辑。
  - `src/SlideKeeper.Viewer/MainForm.cs`：改组为左右两栏全宽布局（取消原 `1480px` 居中内容列与居中偏移逻辑），接入 `SidebarPanel`、`MainTopStripPanel`、`FilterStripPanel`、`BottomActionBarPanel` 与「今日新增」视图互斥状态机，保留横幅、300 行上限与溢出页脚、空状态卡、`SlideRow` 事件、`HintBarPanel`、`SettingsDialog`、`ReclassifyDialog`、`F5` 刷新与 `Esc` 清空、托盘关闭隐藏及 `WM_DPICHANGED` 重排。
- **新增**：
  - `src/SlideKeeper.Viewer/SidebarPanel.cs`（含纯布局计算 `SidebarLayoutHelper`）：左侧边栏（逻辑宽 `300`，底色 `#F7FAFA`，右 `1px` 分隔线 `#E3ECEC`）。
  - `src/SlideKeeper.Viewer/MainTopStripPanel.cs`（含纯布局计算 `TopStripLayoutHelper`）：主区顶条（逻辑高 `92`，当前视图标题+灰色计数+右侧时钟胶囊）。
  - `src/SlideKeeper.Viewer/FilterStripPanel.cs`（承接 `FilterFlowLayoutHelper`）：筛选行（逻辑高约 `64`，左侧时间胶囊 `FlowLayoutPanel` + 右侧「仅看答案 / 讲评」开关）。
  - `src/SlideKeeper.Viewer/BottomActionBarPanel.cs`（含纯布局计算 `BottomBarLayoutHelper`）：底部操作栏（逻辑高 `116`，白底上 `1px` 分隔线，药丸搜索框 + 右侧「今日新增 N 份」点击提示）。
- **退役移除**：
  - `src/SlideKeeper.Viewer/HeaderBarPanel.cs`（时钟迁至 `MainTopStripPanel`，搜索迁至 `BottomActionBarPanel`，字号切换迁至 `SidebarPanel`）
  - `src/SlideKeeper.Viewer/FilterCardPanel.cs`（学科行迁至 `SidebarPanel`，时间行与仅看答案开关迁至 `FilterStripPanel`）
  - `src/SlideKeeper.Viewer/ResultBarPanel.cs`（计数职责迁至 `MainTopStripPanel`，设置按钮迁至 `SidebarPanel`）

### 2.2 版本号与测试文件
- **7 处 `AssemblyInfo.cs` 与 2 处 `app.manifest`**（`1.5.1.0` -> `1.5.2.0`）：
  - `src/SlideKeeper.Core/Properties/AssemblyInfo.cs`
  - `src/SlideKeeper.Core.Tests/Properties/AssemblyInfo.cs`
  - `src/SlideKeeper.Agent/Properties/AssemblyInfo.cs`
  - `src/SlideKeeper.Agent.Tests/Properties/AssemblyInfo.cs`
  - `src/SlideKeeper.Viewer/Properties/AssemblyInfo.cs`
  - `src/SlideKeeper.Viewer.Tests/Properties/AssemblyInfo.cs`
  - `src/SlideKeeper.App/Properties/AssemblyInfo.cs`
  - `src/SlideKeeper.App/app.manifest`
  - `src/SlideKeeper.Viewer/app.manifest`
- **`release/SlideKeeper/version.txt`**：升为 `1.5.2`，补充 v1.5.2 侧边栏布局说明及三套测试通过数（UTF-8 BOM + CRLF，`2,722` 字节）。
- **`src/SlideKeeper.Viewer.Tests/Program.cs`**：调整 `Test11`、`Test14` 中因旧面板退役产生的布局断言写法，并新增第 15 组 `Test15_V152SidebarLayoutAndTodayNew`（+48 项断言）。
- **`src/V152_NOTES.md`**：本文档。

---

## 3. 新布局结构说明

1. **左侧边栏 `SidebarPanel`（逻辑宽 300px，底色 `#F7FAFA`，右 `1px` 分隔线 `#E3ECEC`）**：
   - **品牌区**（逻辑高 `92px`，底部 `1px` 分隔线）：两行文字——`SlideKeeper`（`#0B7D7B` 粗体）与 `课件管家`（`#2B3333` 粗体），位于侧边栏内，非顶栏副标题。
   - **导航区**（`ScrollableNavPanel` 垂直可滚动容器，高度不足时滚动不溢出且不出现横向滚动条）：整宽药丸行（逻辑高 `72px`、圆角全高、`20pt` 字体），按规则动态生成「全部」「今日新增」「各学科（语文/数学/.../班级与综合）」「其他-未归类」；选中呈 `#0EA5A3` 蓝绿实心白字，未选中透明底 `#4A5555` 深灰字；「今日新增」右侧带珊瑚橙 `#FF6B4A` 圆形/胶囊数字角标（选中态反色为白底橙字以保持对比度）。
   - **底部固定区**（顶部 `1px` 分隔线）：全宽「设置」胶囊按钮（带齿轮图标、`20pt` 粗体，复用 `SettingsDialog` 全套行为）+ 「字号」标签 + 「标准 / 大屏」两枚等宽药丸切换按钮（`20pt`，复用 `FontScaleToggleClicked` 切换与 `AppConfig.ViewerFontScale` 持久化）。
2. **主区（侧边栏右侧 `Dock=Fill`）**：
   - **顶条 `MainTopStripPanel`**（逻辑高 `92px`，白底 + 底 `1px` 分隔线 `#EDF1F1`）：左侧当前视图标题（当前学科名或「今日新增」）+ 灰色小字「 · 共找到 N 个课件」；右侧时钟胶囊（`HH:mm` 每 30 秒定时刷新 + 「晚自习 19:00–22:00」，只显示不可点）。
   - **横幅 `_bannerPanel`**：位于顶条正下方，保持成功绿/失败红、定时消失及点击关闭行为。
   - **筛选行 `FilterStripPanel`**（逻辑高 `>= 64px`，白底 + 底 `1px` 分隔线）：左侧 `FlowLayoutPanel` 排列 4 枚时间胶囊（`近3天 / 近7天 / 本月 / 全部`，珊瑚橙 `#FF6B4A` 选中态，窄窗自动换行）；右侧「仅看答案 / 讲评」与 `ToggleSwitchControl` 开关。
   - **全宽滚动列表区 `_mainScrollPanel` / `_contentColumnPanel`**：取消原 `1480px` 最大宽度限制，全宽展示 `SlideRow`（保留图标色块、文件名、学科/答案徽章、相对时间、`编辑`/`改科`/`▶ 放映` 与整行点击放映）、300 行上限及溢出提示、空状态卡；下方紧接原样迁移的 `HintBarPanel`。
   - **底部操作栏 `BottomActionBarPanel`**（逻辑高 `116px`，白底 + 上 `1px` 分隔线 `#E3ECEC`）：左侧自适应全宽药丸搜索框 `SearchBoxControl`（高 `76px`、`#F2FAF9` 填充、`#0EA5A3` `3px` 描边、无橙色无发光），右侧「● 今日新增 N 份」（点击激活今日新增视图）。

---

## 4. 「今日新增」视图实现口径

- **日期判定**：`SlideQueryHelper.IsTodayNew(SlideItem item, DateTime now)` 以 `item != null && item.FileTime.Date == now.Date` 判定，与 `LibraryScanner`（`info.LastWriteTime`）、`SlideDisplayHelper.FormatRelativeTime` 及 `SlideQueryHelper.MatchesTimeRange` 采用完全一致的本地日期字段口径。
- **计数口径**：`SlideQueryHelper.CountTodayNew(_allSlides, now)` 跨全部分类汇总今日总数，不受当前选中学科、时间范围、仅看答案或搜索关键字影响，同步更新侧边栏「今日新增」角标数字及底部「今日新增 N 份」数字。
- **视图互斥与正交叠加**：
  - 点击侧边栏「今日新增」或底部「今日新增 N 份」时，进入今日新增视图（`_todayNewSelected = true`），侧边栏取消所有学科/「全部」高亮而高亮「今日新增」，顶条标题切换为「今日新增」；
  - 点击任意学科或「全部」时立即退出今日新增视图（`_todayNewSelected = false`）；
  - 在 `SlideQueryHelper.Filter(..., todayNewOnly: true)` 中先按 `IsTodayNew` 跨学科锁定今日集合，再按原顺序正交叠加 `answerOnly`、`TimeRangeFilter` 与 `searchKeyword` 过滤，顶条右侧显示过滤后的「共找到 N 个课件」。

---

## 5. 编译与测试自验结果

### 5.1 Release 全量编译
执行命令：
```bash
/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental
```
结果：**`Build succeeded. 0 Warning(s), 0 Error(s)`**（全 6 个工程通过，全工程 `<TargetFramework>` 均为 `net46`）。

### 5.2 三套单元测试实测（Linux `Mono 6.8.0.105`）

| 测试工程 | 命令 | 基线 | 本次实测 | 净增 |
|---|---|---:|---|---:|
| `SlideKeeper.Core.Tests` | `mono src/SlideKeeper.Core.Tests/bin/Release/net46/SlideKeeper.Core.Tests.exe` | 370 | **`PASS=370, FAIL=0`** | 0 |
| `SlideKeeper.Agent.Tests` | `mono src/SlideKeeper.Agent.Tests/bin/Release/net46/SlideKeeper.Agent.Tests.exe` | 348 | **`PASS=348, FAIL=0`** | 0 |
| `SlideKeeper.Viewer.Tests` | `mono src/SlideKeeper.Viewer.Tests/bin/Release/net46/SlideKeeper.Viewer.Tests.exe` | 321 | **`PASS=369, FAIL=0`** | +48 |
| **合计** | — | **1,039** | **`1,087 / 1,087`** | **+48** |

### 5.3 Viewer 旧布局断言调整逐条说明
1. **`Test11_Stage6OpusUiAndIconExtraction` 第 4 小节**：
   - 将 `typeof(HeaderBarLayoutMetrics).GetField("SubtitleRect") == null` 改为 `typeof(TopStripLayoutMetrics).GetField("SubtitleRect") == null`：因原 `HeaderBarPanel` 已退役，主区顶条结构迁至 `TopStripLayoutMetrics`，仍断言无副标题字段（`SlideDisplayHelper.HeaderBrandSubtitle == null` 原样保留）。
   - 将 `HeaderBarLayoutHelper.ComputeLayoutMetrics` 的三组分辨率/DPI（`1920 @ 100%`、`840 @ 100%`、`1920 @ 200%`）布局断言改为调用 `TopStripLayoutHelper.ComputeLayoutMetrics`（对应主区宽 `1620 @ 100%`、`540 @ 100%`、`1620 @ 200%`），继续验证视图标题/统计文字/时钟胶囊垂直居中（误差 `<= 1.0px`）、不触边且水平顺序无重叠，覆盖意图未减。
2. **`Test14_Stage9cLauncherFontScaleAndFlowWrap` 第 4、5 小节**：
   - 将 `HeaderBarLayoutMetrics.SubtitleRect` 与 `HeaderBarLayoutHelper.ComputeLayoutMetrics(..., fontScaleBtn)` 断言改为 `TopStripLayoutMetrics.SubtitleRect` 与 `SidebarLayoutHelper.ComputeLayoutMetrics`（校验 `1080 @ 100%` 及 `600 + Large 1.25x` 下侧边栏品牌/可滚动导航/底部「设置」与「标准/大屏」两枚药丸不重叠且正确触发垂直滚动）。
   - 将反射断言 `FilterCardPanel._subjectFlow` / `FilterCardPanel._timeFlow` 改为 `SidebarPanel._navScrollPanel`（`Panel` 可滚动导航容器）与 `FilterStripPanel._timeFlow`（`FlowLayoutPanel`）：因 `FilterCardPanel` 已拆解退役，学科导航迁入左侧边栏，时间胶囊留在 `FilterStripPanel`；`FilterFlowLayoutHelper` 换行计算与 `SlideRow` 行高/字号下限断言全部保留未减。
3. **新增 `Test15_V152SidebarLayoutAndTodayNew`（+48 项纯函数与布局规范断言）**：覆盖 `IsTodayNew` 时分边界、`CountTodayNew` 跨学科统计与空集合、`Filter(..., todayNewOnly)` 与学科互斥/时间范围/答案/关键词叠加/空集、`FormatTopStripCountText`/`FormatTodayNewCountText`、侧边栏与底部栏尺寸/字号红线/配色/无发光及 `1920`/`840+Large`/`200% DPI` 无重叠校验。

---

## 6. 打包产物与解压校验

- **打包路径**：`release/SlideKeeper-v1.5.2.zip`
- **Zip 字节数**：**`18,395,302` 字节**
- **Zip SHA256**：**`7d675de173a0fd102343798f78707b4b24737528fb73226ece907bd54a46f8f0`**
- **解压核对（共 9 个文件，无 `.pdb`、无多余文件，目录结构与 v1.5.1 一致）**：

| 包内路径 | 字节数 | SHA256 | 说明 |
|---|---:|---|---|
| `SlideKeeper/SlideKeeper.Core.dll` | 88,064 | `d479b08d4c950053f858702d126c0b5e1421239c027ec8fcf3b766cf4d5832c8` | Release net46，`FileVersion=1.5.2.0` |
| `SlideKeeper/SlideKeeper.exe` | 291,328 | `e87ef09d69627840a6148ddcb7eb2570768eff2d0913a976a19643710c30f96d` | Release net46，`FileVersion=1.5.2.0` |
| `SlideKeeper/SlideKeeper.exe.config` | 169 | `c3ff3b7100f1a0d0580e3f95d0d5a22342b888d2c647cc2ec146f5bd` | `sku=".NETFramework,Version=v4.6"` |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-55-Regular.ttf` | 8,532,824 | `be33bc8d45ced30fa5c542f6f056565baf85003d4e079522110d76016f8a04e2` | 外置普惠体 Regular |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-65-Medium.ttf` | 8,429,388 | `d92b378a2d08ac1e5c2b87d03b9939fdfae93d3c336b6a13ac4e00ce44f6db9e` | 外置普惠体 Medium |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-85-Bold.ttf` | 8,371,268 | `d50f483fd8d9f95f9edbecdc199aee5fa9ddc5db8027f0d80334c3f502af61c8` | 外置普惠体 Bold |
| `SlideKeeper/version.txt` | 2,722 | `f52beaf73f0b067190869a1394c1b8689be3e38dfdd5f3301c67f6458071b57e` | `1.5.2`，UTF-8 BOM + CRLF |
| `SlideKeeper/安装说明.txt` | 8,612 | `0dca22b0375d164c8ce31bd032ff20587c7f01d3ddd36273c433767ea427777a` | 从 v1.5.1 包原样复制（逐字节一致，`flag=0x800`） |
| `SlideKeeper/SlideKeeper-使用说明.pdf` | 1,538,371 | `429f974ab95bcc62b24c5b6cc60a12bf7d4311114fa260fe220c89eca07257f9` | 从 v1.5.1 包原样复制（逐字节一致，`flag=0x800`） |

---

## 7. 未验证项（待 Windows 实机确认）

本机为无头 Linux 容器环境（Release 基于 `.NET` SDK + `net46` 参考程序集编译，单元测试运行于 `Mono 6.8.0.105`），**未在本机启动运行 Windows GUI 窗体 `SlideKeeper.exe`**，以下实机体验项需在目标 Windows 10 教室一体机上终验：
1. `1920×1080` 最大化及不同缩放比例（100% / 125% / 150% / 200%）下的真机视觉还原度、文字抗锯齿与触摸拖拽滚动手感；
2. 运行期在「标准 / 大屏 (1.25×)」间实时切换及跨屏 `WM_DPICHANGED` 移动窗口时的重排流畅度与控件重绘无闪烁表现；
3. 底部药丸搜索框 `CueTextBox` 水印与输入法候选窗定位、右侧「今日新增 N 份」点击跳转及 `SlideRow` 点击放映/编辑/改科/设置弹窗联动；
4. 侧边栏导航项超过视口高度时的滚轮/触屏滚动及滚动条宽度自适应。
