# SlideKeeper v1.5.3 交付说明（Viewer 暖纸课堂换皮）

## 1. 任务边界与红线核查

严格按 `docs/DISPATCH_V153_WARMPAPER.md`（及定稿样机 `mockups/design11-claude4.html` / `design11-claude4.png`、设计全文 `SlideKeeper-暖纸课堂设计-AWSQuick.md`）执行 Viewer 暖纸课堂换皮、升版与本地打包交付：
- **只换皮不动骨架与行为**：1:1 保留 v1.5.2 全部布局骨架、控件位置、逻辑尺寸、交互流程与数据查询语义（侧边栏品牌/全部/今日新增+角标/各学科/其他-未归类/设置/字号分段、顶条视图名+计数+只读时钟、横幅、筛选行、SlideRow 300 行上限与溢出提示、空状态卡、提示条、底部全宽搜索框+今日新增入口、`SettingsDialog`、`ReclassifyDialog`），仅变更配色、圆角矩形形状、描边、黑底白字规则与衬线字体分工；
- **业务与核心隔离**：`SlideKeeper.Core`、`SlideKeeper.Agent` 与 `SlideQueryHelper` 零业务逻辑改动（仅按升版规范将全部 7 处 `AssemblyInfo.cs` 与 2 处 `app.manifest` 统一升至 `1.5.3.0`）；
- **编译锁与包体清单不变**：全工程维持 `TargetFramework = net46`、`LangVersion = 7.3`，不新增字体文件与外部依赖，`release/SlideKeeper-v1.5.3.zip` 维持 9 文件清单且无 `.pdb`；
- **只做本地交付**：未做任何部署与上传，未改动 `netlify-drop/`、`netlify-drop.zip`、复古站目录及 `release/SlideKeeper-v1.5.2.zip`。

---

## 2. 改动文件清单

### 2.1 `SlideKeeper.Viewer` 皮肤与字体改造（共 16 个源码文件）
- `src/SlideKeeper.Viewer/ColorHelper.cs`：切换为暖纸课堂配色表（纸面 `#F7F4EC`、侧栏 `#EFEBE0`、白纸卡/输入框 `#FFFDF8`、墨黑 `#1F1E1B`、暖灰 `#6B6559`、陶土橙 `#C96442`/`#B2553A`/`#F3E4DC`、细边 `#E3DDCC`、时钟框边 `#A79E88`、开关关轨 `#D8D2C2`、苔绿成功 `#5A7D5A`/`#EAF0E6`、砖红失败 `#B2503F`/`#F5E6E1`、学科徽章 `#DCEAE8`/`#2F6F6A`/`#9DBEBA`、文件色块 PPT `#D97B4F` / PDF `#5B6B7A` / 其余 `#736C60` 白字），移除旧蓝绿/珊瑚橙色常量。
- `src/SlideKeeper.Viewer/SubjectColorPalette.cs`：统一主色 `UnifiedPrimaryHex` 更新为 `#C96442`，学科徽章常量更新为 `#DCEAE8`（底）/ `#2F6F6A`（字）/ `#9DBEBA`（边，新增 `ResolveBadgeBorderHex`）。
- `src/SlideKeeper.Viewer/SlideDisplayHelper.cs`：`ResolveFileTypeColorHex` 统一返回 `#FFFFFF`（实心色块内白字）；`ResolveFileTypeBackgroundHex` 更新为 PPT `#D97B4F`、PDF `#5B6B7A`、其余类型 `#736C60`。
- `src/SlideKeeper.Viewer/FontFamilyResolver.cs`：新增 `SerifFontStack`（`"Georgia", "Times New Roman", "SimSun", "宋体"`）及纯函数 `ResolveSerifFamilyName(IEnumerable<string>)`（按栈序忽略大小写匹配，全缺失返回 `null`）。
- `src/SlideKeeper.Viewer/FontManager.cs`：初始化时枚举系统已安装字体并解析衬线族名 `ResolvedSerifFamilyName`，新增 `CreateSerifFont(float, FontStyle)`（支持 `ScalePointSize` 随标准 `1.0×` / 大屏 `1.25×` 档等比缩放，缺失时回退 `FontFamily.GenericSerif`），原有普惠体无衬线加载与回退逻辑保持不变。
- `src/SlideKeeper.Viewer/CapsuleButton.cs`：默认形态改为圆角矩形（`IsPill = false`、`DefaultCornerRadiusLogical = 12`），默认未选中态采用墨黑底 `#1F1E1B` 白字、选中态采用陶土橙 `#C96442` 白字；修正 `ResolveBorderColor()` 在显式设置 `SelectedBorderColor` 时悬停仍保持边框色不被填充色覆盖的细节，替换残留 `PrimaryTeal` 混色为 `AccentClay`。
- `src/SlideKeeper.Viewer/ToggleSwitchControl.cs`：轨道改为 `TrackCornerRadiusLogical = 10` 圆角矩形（开 `#C96442` / 关 `#D8D2C2`），白色滑块由圆形改为 `KnobCornerRadiusLogical = 7` 方角带小圆角矩形并带暖墨柔和投影。
- `src/SlideKeeper.Viewer/SidebarPanel.cs`：
  - 品牌标题（`SlideKeeper` 墨黑 `#1F1E1B` / `课件管家` 暖灰 `#6B6559`）改用 `CreateSerifFont`；
  - 导航项改 `NavCornerRadiusLogical = 12` 圆角矩形：选中态 `#F3E4DC` 陶土浅底 + `1.5px` `#C96442` 内圈描边 + `#C96442` 粗字，未选中态透明底墨字 `#1F1E1B`；「今日新增」角标改为 `NavBadgeCornerRadiusLogical = 8` 陶土橙实心白字；
  - 「设置」按钮改为 `SettingsCornerRadiusLogical = 14` 墨黑底 `#1F1E1B` 白字圆角矩形；
  - 字号分段（「标准 / 大屏」）外框绘制 `1.5px` `#1F1E1B` 圆角矩形边框（`12px` 圆角），选中档 `#1F1E1B` 底白字（`9px` 圆角），未选中档透明底墨字。
- `src/SlideKeeper.Viewer/MainTopStripPanel.cs`：主区背景融为纸面 `#F7F4EC`、分隔线 `#E3DDCC`；视图标题（墨黑 `#1F1E1B`）与时钟大字（墨黑 `#1F1E1B`）改用 `CreateSerifFont`，计数与「晚自习 19:00–22:00」保留无衬线 `#6B6559`；只读时钟框改为 `ClockCornerRadiusLogical = 14` 圆角矩形（`#EFEBE0` 浅底 + `1.5px` `#A79E88` 细描边）。
- `src/SlideKeeper.Viewer/FilterStripPanel.cs`：背景 `#F7F4EC`；时间筛选片（近3天/近7天/本月/全部）改为 `ChipCornerRadiusLogical = 12` 圆角矩形——未选中墨黑底 `#1F1E1B` 白字，选中陶土浅底 `#F3E4DC` + `1.5px` `#C96442` 描边 + `#C96442` 粗字；「仅看答案 / 讲评」墨字配合新 `ToggleSwitchControl`。
- `src/SlideKeeper.Viewer/SlideRow.cs`：文件名 `_titleFont` 改用 `CreateSerifFont`；文件色块改实心暖调底 + 白字；学科徽章改为 `BadgeCornerRadiusLogical = 7` 圆角矩形（`#DCEAE8` + `#9DBEBA` 边 + `#2F6F6A` 字），答案徽章改为 `7px` 陶土橙实心 `#C96442` 白字；行内「编辑」「改科」改为 `12px` 墨黑底 `#1F1E1B` 白字，「放映」改为 `12px` 陶土橙 `#C96442` 白字；卡片按压加深 `#F7F1E3`。
- `src/SlideKeeper.Viewer/SearchBoxControl.cs`：保持全宽与 `76px` 逻辑高，外观改为 `CornerRadiusLogical = 16` 圆角矩形，白纸底 `#FFFDF8` + 墨字 `#1F1E1B` + `2px` 墨色描边 `#1F1E1B`（聚焦变 `#C96442` 陶土橙）；清除按钮同步改为 `8px` 圆角矩形。
- `src/SlideKeeper.Viewer/BottomActionBarPanel.cs`：背景 `#F7F4EC`，顶部 `1px` `#E3DDCC` 分隔线；右侧「今日新增 N 份」改用陶土橙圆点/数字 + 墨字，悬停高亮为 `12px` 陶土浅底圆角矩形。
- `src/SlideKeeper.Viewer/HintBarPanel.cs`：改为 `12px` 圆角矩形暖米灰底 `#EFEBE0` + `1px` `#E3DDCC` 细边 + `#6B6559` 图标与提示文案。
- `src/SlideKeeper.Viewer/MainForm.cs`：横幅升级为 `RoundedBannerPanel`（`12px` 圆角矩形浮于纸面，成功 `#EAF0E6`/`#5A7D5A`，失败 `#F5E6E1`/`#B2503F`）；空状态卡 `#FFFDF8` 底 + `#E3DDCC` 边 + `#6B6559` 字；溢出页脚 `#6B6559`。
- `src/SlideKeeper.Viewer/SettingsDialog.cs` & `src/SlideKeeper.Viewer/ReclassifyDialog.cs`：同步暖纸课堂配色、圆角矩形按钮（`12px`）及墨黑/陶土橙语义（「打开」「取消」墨黑白字，「完成」陶土橙白字，改科当前学科陶土浅底+橙边橙字）。

### 2.2 升版、测试与交付文档
- **7 处 `AssemblyInfo.cs` 与 2 处 `app.manifest`**（`1.5.2.0` → `1.5.3.0`）：
  - `src/SlideKeeper.Core/Properties/AssemblyInfo.cs`
  - `src/SlideKeeper.Core.Tests/Properties/AssemblyInfo.cs`
  - `src/SlideKeeper.Agent/Properties/AssemblyInfo.cs`
  - `src/SlideKeeper.Agent.Tests/Properties/AssemblyInfo.cs`
  - `src/SlideKeeper.Viewer/Properties/AssemblyInfo.cs`
  - `src/SlideKeeper.Viewer.Tests/Properties/AssemblyInfo.cs`
  - `src/SlideKeeper.App/Properties/AssemblyInfo.cs`
  - `src/SlideKeeper.App/app.manifest`
  - `src/SlideKeeper.Viewer/app.manifest`
- **`release/SlideKeeper/version.txt`**：升至 `1.5.3`（日期 `2026-12-01`，补充 v1.5.3 暖纸课堂说明与实测测试数，UTF-8 BOM + CRLF，`3,286` 字节）。
- **`src/SlideKeeper.Viewer.Tests/Program.cs`**：调整 `Test07`、`Test15` 中受换皮影响的旧皮肤常量断言，并新增 `Test16_V153WarmPaperSkin`（+67 项断言）。
- **`src/V153_NOTES.md`**：本文档。

---

## 3. 暖纸课堂视觉规格对照表

### 3.1 核心配色与文件色块调整前后对照
| 界面部位 | v1.5.2 旧色值 | v1.5.3 暖纸课堂色值 | 说明 |
|---|---|---|---|
| 主背景（纸面）/ 顶条 / 筛选行 / 底栏 | `#F3F6F8` / `#FFFFFF` | `#F7F4EC` | 统一暖米白纸面 |
| 侧边栏底色 | `#F7FAFA` | `#EFEBE0` | 纸张分层暖米灰 |
| 卡片 / 列表行 / 搜索框 / 弹窗底 | `#FFFFFF` / `#F2FAF9` | `#FFFDF8` | 浮于纸面的暖白卡片 |
| 细分隔线 / 卡片描边 | `#E3E9EA` / `#E3ECEC` / `#EDF1F1` | `#E3DDCC` | 柔和暖灰边 |
| 主文字 / 品牌主色 / 墨黑按钮底 | `#162B2B` / `#0B7D7B` / `#2B3333` | `#1F1E1B` | 墨黑底/墨字 |
| 次要文字 / 提示 / 日期 | `#5B6B6B` / `#6B7676` / `#8FA0A0` | `#6B6559` | 暖灰棕，提高纸面可读性 |
| 强调主色（放映/开关开/答案徽章/选中边字） | `#0EA5A3` / `#FF6B4A` | `#C96442`（按下 `#B2553A`） | Claude 陶土橙 |
| 选中浅底（导航/时间筛选/改科当前） | `#0EA5A3` 实底 / `#FFE8E1` | `#F3E4DC` + `1.5px #C96442` 描边 | 陶土浅底+橙边橙字 |
| 时钟框（只读） | `#E3FBF9` 无框 | `#EFEBE0` 底 + `1.5px #A79E88` 描边 | 保持浅底细边不做黑底 |
| 开关关闭轨 | `#D7DEDE` | `#D8D2C2` | 暖灰关闭轨 |
| 学科徽章 | `#E3FBF9` 底 / `#0B8683` 字 | `#DCEAE8` 底 / `#2F6F6A` 字 / `#9DBEBA` 边 | 暖纸灰绿徽章 |
| 答案徽章 | `#FFE8E1` 底 / `#FF6B4A` 字 | `#C96442` 底 / `#FFFFFF` 字 | 陶土橙底白字 |
| 成功 / 失败横幅 | `#E3FBF9`/`#0B8683`；`#FDE8E8`/`#EB5757` | `#EAF0E6`/`#5A7D5A`；`#F5E6E1`/`#B2503F` | 低饱和苔绿 / 砖红 |
| PPT 类型色块 | 浅底 `#FFF2E2` + 字 `#F2994A` | **实底 `#D97B4F` + 白字 `#FFFFFF`** | 暖赭橙实心色块 |
| PDF 类型色块 | 浅底 `#FDE8E8` + 字 `#EB5757` | **实底 `#5B6B7A` + 白字 `#FFFFFF`** | 暖岩灰蓝实心色块 |
| 其余类型色块（DOC/XLS/希沃/鸿合/WPS/白板） | 浅底 `#EDF2F4` + 字 `#5B6B6B` | **实底 `#736C60` + 白字 `#FFFFFF`** | 由冷灰 `#5B6B6B` 降饱和并向暖调偏移为暖灰褐实底 |

### 3.2 黑底白字与全面圆角矩形对照
| 控件 | v1.5.2 形状与配色 | v1.5.3 形状（逻辑半径）与配色 |
|---|---|---|
| 搜索框 | 全药丸（`Height/2` = 38px），`#F2FAF9` + `3px #0EA5A3` | **16px 圆角矩形**，`#FFFDF8` + `2px #1F1E1B`（聚焦变 `#C96442`） |
| 筛选片（近3天/近7天/本月/全部） | 全药丸，灰底灰字 / 珊瑚橙白字 | **12px 圆角矩形**，未选中 **#1F1E1B 黑底白字**；选中 `#F3E4DC` + `#C96442` 边/字 |
| 行内「编辑」「改科」 | 全药丸，灰底灰边灰字 | **12px 圆角矩形**，**#1F1E1B 黑底白字** |
| 行内「▶ 放映」 | 全药丸，蓝绿实心白字 | **12px 圆角矩形**，**#C96442 陶土橙实心白字** |
| 侧边栏「设置」 | 全药丸，白底灰边灰字 | **14px 圆角矩形**，**#1F1E1B 黑底白字** |
| 侧边栏「标准 / 大屏」字号分段 | 两枚分离全药丸，蓝绿实底/白底蓝绿边 | **外框 12px 墨色细描边**；内项 **9px 圆角矩形**，选中 **#1F1E1B 黑底白字**，未选中透明底墨字 |
| 侧边栏导航项 / 今日新增角标 | 全药丸 / 全圆形角标 | **12px 圆角矩形**（选中 `#F3E4DC`+橙内圈+橙字；未选中透明底墨字）/ **8px 圆角矩形角标** |
| 开关 `ToggleSwitchControl` | 全药丸滑轨 + 圆形滑块 | **10px 圆角矩形滑轨 + 7px 方角带小圆角滑块** |
| 时钟框 / 横幅 / 提示条 / 列表徽章 | 16px / 直角矩形 / 16px / 全药丸 | **14px**（时钟框）/ **12px**（横幅/提示条）/ **7px**（学科与答案徽章） |

### 3.3 字体分工
- **衬线栈**（`"Georgia", "Times New Roman", "SimSun", "宋体"`，缺失回退 `FontFamily.GenericSerif`）：
  1. 侧边栏品牌标题（`SlideKeeper` / `课件管家`）
  2. 主区顶条视图标题（当前学科名或「今日新增」）
  3. 课件列表行 `SlideRow` 文件名
  4. 顶条时钟大字数字（`HH:mm`）
- **无衬线**（既有外置 `AlibabaPuHuiTi 3.0` 三档字重 + `Microsoft YaHei UI` 回退逻辑不变）：其余全部 UI 文字。

---

## 4. 编译与单元测试自验结果

### 4.1 Release 全量编译
执行命令：
```bash
/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental
```
结果：**`Build succeeded. 0 Warning(s), 0 Error(s)`**（全 6 个工程通过，`TargetFramework = net46`、`LangVersion = 7.3`，全部 6 个二进制内嵌版本 string 均核实为 `1.5.3.0`）。

### 4.2 三套单元测试实测（Linux `Mono 6.8.0.105`）

| 测试工程 | 命令 | 基线 | 本次实测 | 净增 |
|---|---|---:|---|---:|
| `SlideKeeper.Core.Tests` | `mono src/SlideKeeper.Core.Tests/bin/Release/net46/SlideKeeper.Core.Tests.exe` | 370 | **`PASS=370, FAIL=0`** | 0 |
| `SlideKeeper.Agent.Tests` | `mono src/SlideKeeper.Agent.Tests/bin/Release/net46/SlideKeeper.Agent.Tests.exe` | 348 | **`PASS=348, FAIL=0`** | 0 |
| `SlideKeeper.Viewer.Tests` | `mono src/SlideKeeper.Viewer.Tests/bin/Release/net46/SlideKeeper.Viewer.Tests.exe` | 369 | **`PASS=436, FAIL=0`** | +67 |
| **合计** | — | **1,087** | **`1,154 / 1,154`** | **+67** |

### 4.3 旧皮肤断言逐条调整说明
1. **`Test07_DisplayPaletteAndFormatting` 第 1–2 小节（`SubjectColorPalette` 共 12 条）**：
   - 将 `ResolveColorHex(...)` 预期由 `#0EA5A3` 调整为 `#C96442`；将 `ResolveBadgeBackgroundHex("数学")` 由 `#E3FBF9` 调整为 `#DCEAE8`，`ResolveBadgeTextHex("数学")` 由 `#0B8683` 调整为 `#2F6F6A`。理由：暖纸课堂用陶土橙 `#C96442` 替代 Opus 蓝绿作为统一强调主色，学科徽章采用 `design11` 的 `#DCEAE8`/`#2F6F6A`。
2. **`Test07_DisplayPaletteAndFormatting` 第 4 小节（文件类型色块共 6 条色值断言）**：
   - 将 PPT/PDF/其余格式的前景色 `ResolveFileTypeColorHex` 由 `#F2994A`/`#EB5757`/`#5B6B6B` 统一调整为 `#FFFFFF`，将底色 `ResolveFileTypeBackgroundHex` 由 `#FFF2E2`/`#FDE8E8`/`#EDF2F4` 调整为 `#D97B4F`（PPT）、`#5B6B7A`（PDF）、`#736C60`（其余类型）。理由：按 `design11` 与派工单改为实心暖调色块配白字。
3. **`Test15_V152SidebarLayoutAndTodayNew` 第 4 小节（共 5 条）**：
   - `SearchBoxControl.BorderWidthLogical`：`3.0f` → `2.0f`（派工单指定搜索框为墨色描边 `2px`）；
   - `ColorHelper.SearchPillBackground`：`#F2FAF9` → `#FFFDF8`（输入框改白纸底 `#FFFDF8`）；
   - `ColorHelper.SidebarBackground`：`#F7FAFA` → `#EFEBE0`（侧边栏改暖米灰 `#EFEBE0`）；
   - `ColorHelper.SidebarDivider`：`#E3ECEC` → `#E3DDCC`（分隔线改暖灰细边 `#E3DDCC`）；
   - `ColorHelper.BrandTealDark` (`#0B7D7B`) → `ColorHelper.BrandTitleColor` (`#1F1E1B`)（移除旧蓝绿品牌常量，品牌主字改墨黑 `#1F1E1B`）。
4. **新增 `Test16_V153WarmPaperSkin`（+67 项断言）**：覆盖全部暖纸课堂色板常量（纸面/侧栏/白纸底/墨黑/暖灰/陶土橙/描边/时钟/开关/徽章/苔绿成功/砖红失败/实心类型块）、14 项全面圆角矩形半径常量（退出全药丸）、`FontFamilyResolver.SerifFontStack` 四级字栈选择与 `null`/全缺失回退及 `FontManager.CreateSerifFont` 在 `Standard (1.0×)`/`Large (1.25×)` 下的字号缩放校验。

---

## 5. 打包产物与解压核对

- **打包路径**：`release/SlideKeeper-v1.5.3.zip`
- **Zip 字节数**：**`18,396,980` 字节**
- **Zip SHA256**：**`17068f5f7d9a16a2c164d11f61876684e2548f5691104eb67b5f0b7a4db9c3c9`**
- **解压核对（共 9 个文件，无 `.pdb`、无多余文件，目录结构与 v1.5.2 一致）**：

| 包内路径 | 字节数 | SHA256 | 说明 |
|---|---:|---|---|
| `SlideKeeper/SlideKeeper.Core.dll` | 88,064 | `17ca7dbf337aaa698798fc5de14f7f9afb2d607a36b68dee461223ff3488734e` | Release net46，`1.5.3.0` |
| `SlideKeeper/SlideKeeper.exe` | 295,424 | `e384d51f7218541a012669542b93ad770d92a74122875eb2902b64a098781882` | Release net46，`1.5.3.0` |
| `SlideKeeper/SlideKeeper.exe.config` | 169 | `c3ff3b7100f1a0d0580e3f95d0b7f628d0d5a22342b888d2c647cc2ec146f5bd` | `sku=".NETFramework,Version=v4.6"` |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-55-Regular.ttf` | 8,532,824 | `be33bc8d45ced30fa5c542f6f056565baf85003d4e079522110d76016f8a04e2` | 外置普惠体 Regular |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-65-Medium.ttf` | 8,429,388 | `d92b378a2d08ac1e5c2b87d03b9939fdfae93d3c336b6a13ac4e00ce44f6db9e` | 外置普惠体 Medium |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-85-Bold.ttf` | 8,371,268 | `d50f483fd8d9f95f9edbecdc199aee5fa9ddc5db8027f0d80334c3f502af61c8` | 外置普惠体 Bold |
| `SlideKeeper/version.txt` | 3,286 | `c84429e66e837755a06e331f8c9c972ee75d93ec3037fd0b0694d8d06d01d435` | `1.5.3`，UTF-8 BOM + CRLF |
| `SlideKeeper/安装说明.txt` | 8,612 | `0dca22b0375d164c8ce31bd032ff20587c7f01d3ddd36273c433767ea427777a` | 从 v1.5.2 包原样复制（逐字节一致，`flag=0x800`） |
| `SlideKeeper/SlideKeeper-使用说明.pdf` | 1,538,371 | `429f974ab95bcc62b24c5b6cc60a12bf7d4311114fa260fe220c89eca07257f9` | 从 v1.5.2 包原样复制（逐字节一致，`flag=0x800`） |

---

## 6. 待 Windows 实机终验项

本机为无头 Linux 容器环境（Release 基于 `.NET` SDK + `net46` 参考程序集编译，单元测试运行于 `Mono 6.8.0.105`），**未在本机启动运行 Windows GUI 窗体 `SlideKeeper.exe`**，以下视觉与交互项需在目标 Windows 10 教室一体机上终验：
1. **暖纸课堂实机观感与黑底白字对比度**：`#F7F4EC` 纸面、`#EFEBE0` 侧边栏、`#FFFDF8` 卡片与「编辑」「改科」「设置」「未选中筛选片」墨黑底 `#1F1E1B` 白字、「放映」陶土橙 `#C96442` 白字在大屏亮度与教室灯光下的视觉协调度；
2. **中英文衬线字体（serif）实机混排**：Windows 10 下 `Georgia` + GDI 字体回退渲染中文（如品牌「SlideKeeper / 课件管家」、顶条视图标题、列表行文件名、时钟 `HH:mm`）的抗锯齿、字重与基线对齐效果；
3. **字号分段外框与开关方角滑块渲染**：左侧栏底部「标准 / 大屏」外圈 `1.5px` 墨色圆角边框与内部按钮贴合度、`ToggleSwitchControl` 方角圆滑块在不同 DPI（100% / 125% / 150% / 200%）下的抗锯齿表现；
4. **搜索框与圆角矩形控件交互态**：底部白纸底搜索框 `2px` 墨色描边与聚焦切陶土橙反馈、输入法候选窗定位、清除 `×` 按钮、`RoundedBannerPanel` 成功苔绿/失败砖红圆角横幅、`SettingsDialog` 与 `ReclassifyDialog` 弹窗交互。
