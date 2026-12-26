# SlideKeeper 阶段 6 交付说明 (STAGE6_NOTES)

## 1. 设计稿对照实现清单（`opus-ui.html` / `opus-ui.png`）

本阶段仅更换 Viewer 界面视觉外观与顶栏文案，全部使用自绘 WinForms 控件（零第三方 UI 库），内嵌阿里巴巴普惠体 3.0（55 Regular / 65 Medium / 85 Bold）并保留系统雅黑回退能力。

| 模块 / 元素 | 设计稿依据（`opus-ui.html` / `opus-ui.png`） | 阶段 6 工程落地实现 |
|---|---|---|
| **全局配色表** | 页面底 `#F3F6F8`、卡片底 `#FFFFFF`、主色蓝绿 `#0EA5A3` / `#0B8683` / 浅底 `#E3FBF9`、珊瑚橙 `#FF6B4A` / 浅底 `#FFE8E1`、正文 `#162B2B`、次要文字 `#5B6B6B`、弱文字 `#8FA0A0`、边框 `#E3E9EA` | 更新 `src/SlideKeeper.Viewer/ColorHelper.cs`，全量替换旧阶段 3 浅蓝配色为上述 Opus 色板；`MainForm` 主体内容居中限宽（最大逻辑宽 `1480px`，左右外边距 `40px`） |
| **顶部白底通栏** | `#FFFFFF` 通栏 + 底部 `2px #E3E9EA` 边线；左品牌图标与标题、中胶囊搜索框、右浅绿时钟胶囊 | 重写 `src/SlideKeeper.Viewer/HeaderBarPanel.cs`：左=应用图标+标题/副标题，中=`SearchBoxControl`（逻辑高 `62px`、`18pt` 正文、聚焦白底蓝绿描边 `#0EA5A3` + `#E3FBF9` 光环、水印「输入课件名搜索，例如：二次函数、细胞结构…」、右侧 `×` 清空按钮及 `Esc` 清空），右=时钟胶囊（`#E3FBF9` 浅绿底、`16px` 圆角） |
| **白色筛选卡片** | `#FFFFFF` 大圆角卡片（`22px` 圆角、`1px #E3E9EA` 边框）；第一行学科胶囊（选中蓝绿实底白字）；第二行时间胶囊（选中珊瑚橙实底白字）；第三行「仅看答案 / 讲评」带小字说明 + 右侧珊瑚橙开关 | 新增 `src/SlideKeeper.Viewer/FilterCardPanel.cs` 与 `src/SlideKeeper.Viewer/ToggleSwitchControl.cs`：<br>- 学科胶囊：`[全部]` + `RulesConfig.Subjects` + `[待分类]`，`18pt`（`≥18pt` 下限），去除了旧版圆点，统一使用 `#0EA5A3` 蓝绿实底白字选中态（未选中 `#F3F6F8` 底 `#E3E9EA` 边 `#5B6B6B` 字）；<br>- 时间胶囊：沿用阶段 5 逻辑（`近3天 / 近7天 / 本月 / 全部`，默认 `近3天`），取消旧分段条改用胶囊行，选中呈 `#FF6B4A` 珊瑚橙实底白字；<br>- 仅看答案/讲评：左侧 `#FFE8E1` 圆形珊瑚橙勾框图标 + `18pt` Bold 标题 + `12pt` 说明文字，右侧 `68×38` 逻辑像素圆角开关（关闭 `#D7DEDE`，开启 `#FF6B4A`） |
| **结果条与设置弹层** | 「共找到 N 个课件」（数字蓝绿加粗）+ 右侧「设置」白底胶囊按钮；点击打开遮罩弹层设置面板，底部全宽蓝绿「完成」按钮 | 新增 `src/SlideKeeper.Viewer/ResultBarPanel.cs` 与 `src/SlideKeeper.Viewer/SettingsDialog.cs`：<br>- 「共找到 N 个课件」实时反映当前筛选命中总数；「设置」按钮带矢量齿轮图标（`20pt` Bold）；<br>- 弹出面板在 Windows 下配合 `45%` 透明度 `#162B2B` 遮罩层居中弹出（点遮罩或按 `Esc` 或点「完成」关闭），内含真实有效的：**「开机自启动」**（操作系统启动目录 `.lnk` + `config.json`）、**「课件自动收集」**（单程序内双向同步 `_agentHost.Paused` 与托盘菜单「暂停收集 / 恢复收集」）、**「课件库位置」**（显示生效根目录并提供「打开」按钮）；未保留设计稿中不存在的假开关 |
| **课件列表行卡片** | 白底圆角卡片（`16px` 圆角、`2px #E3E9EA` 边，悬停 `#0EA5A3` 描边）；左 `64×64` PPT/PDF 色块；中间大字加粗文件名 + 下一行浅绿学科小标签 + 橙色含答案/含讲评小标签 + 相对时间；右蓝绿胶囊「▶ 放映」大按钮；整行点击或点按钮均放映 | 重写 `src/SlideKeeper.Viewer/SlideRow.cs`（取消旧左侧学科色条，行高 `≥104px` 满足 `≥96px` 下限）：<br>- 左侧格式块：PPT `#FFF2E2` 底 / `#F2994A` 图文，PDF `#FDE8E8` 底 / `#EB5757` 图文，其余格式 `#EDF2F4` 底 / `#5B6B6B` 图文（矢量文档图标 + 粗体后缀）；<br>- 中间：去日期前缀文件名（`20pt` Bold，满足 `≥20pt`），下一行依次为浅绿学科胶囊（`#E3FBF9` 底 / `#0B8683` 字）、可选「含答案」/「含讲评」橙色胶囊（`#FFE8E1` 底 / `#FF6B4A` 字）、相对时间（`#8FA0A0`）；<br>- 右侧：保留阶段 5 触控大按钮「编辑」与「改科」（浅灰底描边 `20pt`，悬停高亮）及主按钮蓝绿「▶ 放映」（自绘矢量白三角 + `20pt` Bold 字体，避免字体缺字）；点击行体或「▶ 放映」均调用 `SlideLauncher.OpenSlideshow` |
| **改科弹窗** | 同视觉体系一致化 | 更新 `src/SlideKeeper.Viewer/ReclassifyDialog.cs`：去除旧多色圆点，改用 `#F3F6F8` 底 + `#FFFFFF` 胶囊按钮 + `#0EA5A3` 蓝绿选中/悬停态，维持 `≥64px` 按钮高与 `20pt` Bold 字号及零 `MessageBox` 规范 |
| **底部浅绿提示条** | `#E3FBF9` 圆角浅绿条 + 信息图标 + 提示文案 | 新增 `src/SlideKeeper.Viewer/HintBarPanel.cs`：矢量圆圈 `i` 图标 + 「点击任意一行课件即可全屏放映，放映中按 Esc 可退出返回列表」 |

---

## 2. 用户点名三处修改的落地方式

1. **左上角图标（禁用「SK」字母块，使用应用图标本体约 56px 显示）**：
   - 在 `src/SlideKeeper.Viewer/SlideKeeper.Viewer.csproj` 同步将 `assets/icon/app.ico` 以 `SlideKeeper.Viewer.app.ico` 嵌入程序集（`SlideKeeper.App` 已通过 `SlideKeeper.App.app.ico` 内嵌该图标，避免重复资源报错）。
   - 新增 `src/SlideKeeper.Viewer/AppIconBitmapHelper.cs`，直接解析 ICO 目录头提取像素面积最大的帧（实测 `assets/icon/app.ico` 第 6 帧为 `256x256` 32bpp 无损 PNG 帧），构造透明通道完整的 `Bitmap`，并在 `HeaderBarPanel.OnPaint` 中以 `InterpolationMode.HighQualityBicubic` 渲染在 `56x56` 逻辑像素矩形内。
2. **顶栏副标题**：
   - `SlideDisplayHelper.HeaderBrandTitle` = `"SlideKeeper 课件管家"`（`22pt` Bold），`SlideDisplayHelper.HeaderBrandSubtitle` = **「今晚要用的课件都在这儿」**（`11.5pt` Medium，一字不改），直接绑定到 `HeaderBarPanel` 左侧副标题 `Label`。
3. **顶栏右侧时钟胶囊（不显示星期）**：
   - 主行通过 `SlideDisplayHelper.FormatClockTime(DateTime.Now)` 格式化为 `HH:mm`（`18pt` Bold `#0B8683`），由 `HeaderBarPanel` 内置 `Timer`（`Interval = 30000`）每 30 秒自动刷新，并在列表刷新及窗口重新显示时主动同步。
   - 副行固定显示常量 `SlideDisplayHelper.ClockSubtitleText` = **「晚自习 19:00–22:00」**（`11pt` Medium `#5B6B6B`），不显示星期。

---

## 3. 测试变更说明

- **Core 测试（`SlideKeeper.Core.Tests`）**：`PASS=121, FAIL=0`（与阶段 5 基线 121 完全一致，未删改任何断言）。
- **Agent 测试（`SlideKeeper.Agent.Tests`）**：`PASS=81, FAIL=0`（与阶段 5 基线 81 完全一致，未删改任何断言）。
- **Viewer 测试（`SlideKeeper.Viewer.Tests`）**：`PASS=179, FAIL=0`（基线 156 → 净增 23 项，共 11 组测试）：
  - **按新设计更新的旧配色断言（`Test07_DisplayPaletteAndFormatting`）**：
    1. **学科显示色映射断言**：阶段 3 曾对语文/数学/英语/物理/化学/地理/待分类及未知学科分别映射不同彩虹色（`#EF6461`/`#3D8BFD` 等）并回落 `rules.json` 的 `ColorHex`；阶段 6 派工单明确「学科胶囊的选中色统一按稿（蓝绿实底）；原阶段 3 的每学科一色方案本版让位于设计稿，仅保留 PPT/PDF 标签色与学科小标签的浅绿底样式（按稿）」。因此将 `SubjectColorPalette` 及 `Test07` 第 1–2 段更新为断言统一主色 `#0EA5A3` 及列表学科小标签浅绿配色 `#E3FBF9` / `#0B8683`（保持 12 项断言数量不减）。
    2. **行内文件格式标签色断言**：阶段 3 使用 `#FF7A45`（PPT）、`#EF6461`（PDF）、`#8BA1B5`（其他）；阶段 6 按 `opus-ui.html` 与派工单更新为 `#F2994A` / `#FFF2E2`（PPT）、`#EB5757` / `#FDE8E8`（PDF）、`#5B6B6B` / `#EDF2F4`（其他），同步更新 `Test07` 第 4 段前景色断言并新增背景色校验。
  - **新增测试组（`Test11_Stage6OpusUiAndIconExtraction`）**：
    - 校验顶栏主/副标题（「SlideKeeper 课件管家」/「今晚要用的课件都在这儿」）、时钟固定副行（「晚自习 19:00–22:00」）、搜索框水印、底部提示条文案常量；
    - 校验 `FormatClockTime`（`HH:mm` 补零）、`FormatResultSummary`（「共找到 N 个课件」与负数钳制）、`ResolveAnswerBadgeLabel`（「含答案」vs「含讲评」vs `null`）；
    - 校验 `SlideKeeper.Viewer` 内嵌 `app.ico` 资源存在，且 `AppIconBitmapHelper.ExtractLargestFrameBytes` 精确提取 `256x256` 无损 PNG 帧并在损坏输入时安全返回 `null`。

---

## 4. 本机编译、测试结果与 v1.2 打包清单

- **全量编译命令**：`/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental`
  - 结果：全部 7 个工程编译通过，**`0 Warning(s), 0 Error(s)`**。
- **Mono 单元测试实测（Linux `Mono 6.8.0.105`）**：
  - `mono src/SlideKeeper.Core.Tests/bin/Release/net48/SlideKeeper.Core.Tests.exe`：**`PASS=121, FAIL=0`**
  - `mono src/SlideKeeper.Agent.Tests/bin/Release/net48/SlideKeeper.Agent.Tests.exe`：**`PASS=81, FAIL=0`**
  - `mono src/SlideKeeper.Viewer.Tests/bin/Release/net48/SlideKeeper.Viewer.Tests.exe`：**`PASS=179, FAIL=0`**
- **版本升级**：`SlideKeeper.Core`、`SlideKeeper.Agent`、`SlideKeeper.Viewer`、`SlideKeeper.App` 四工程 `AssemblyVersion` / `AssemblyFileVersion` 与 `app.manifest` 均升级为 **`1.2.0.0`**，`version.txt` 升级为 **`1.2`**，`安装说明.txt` 已同步更新顶栏搜索、右侧「▶ 放映」按钮及「设置」弹出面板用法（UTF-8 BOM + CRLF）。
- **打包产物清单（`release/SlideKeeper/`，无 `.pdb` / 测试文件 / 散装字体）**：

| 包内相对路径 | 大小 (Bytes) | SHA256 |
|---|---:|---|
| `SlideKeeper/SlideKeeper.exe` | 25,563,136 | `7592aae42ce30534a3d6f5cbba612f10e26775624d081d1fd3170decefb03f04` |
| `SlideKeeper/SlideKeeper.Core.dll` | 45,056 | `3cf0f098da25d59375efb9a8538d495132326237e7033b75462d293d9f2fbc40` |
| `SlideKeeper/SlideKeeper.exe.config` | 169 | `d3ac458f80301bf7e6b9428a5a479317a613e0145a23d98315a3a3906ba9436a` |
| `SlideKeeper/安装说明.txt` | 7,009 | `a8c9698c5e6f8798e538108ed91206dc0b411c1798c96ec14ee9ff858a106f16` |
| `SlideKeeper/version.txt` | 909 | `52a8f86638ed501cc1b54dd6150134e799dfe86f00f8d7e9334e1ba801116d03` |

- **发布压缩包校验**：
  - `release/SlideKeeper-完整安装包.zip`：`17,232,723` 字节，SHA256：`e19bf0a4a65bbe9c8a152d37bca488fed937508569acfadae4026afe68437e84`（ZIP 中文文件名 `安装说明.txt` 已启用 UTF-8 标志 `0x800`）
  - `~/workspace/goals/slidekeeper/files/SlideKeeper-完整安装包.zip`：已覆盖复制，大小与 SHA256 完全一致。

---

## 5. 环境限制声明与 Windows 真机待验清单

- **声明**：本机为 Linux 环境，**未运行** `SlideKeeper.exe` Windows GUI 程序；所有界面布局渲染、高 DPI 缩放、字体抗锯齿及交互行为**真机验证待用户完成**。
- **建议 Windows 真机验收项**：
  1. 解压 `SlideKeeper-完整安装包.zip` 后运行 `SlideKeeper.exe`，核对顶栏三处修改：左上角 56px 实图图标（无 SK 字母块）、副标题「今晚要用的课件都在这儿」、右侧浅绿时钟胶囊（当前 `HH:mm` + 固定「晚自习 19:00–22:00」，等待 30 秒以上确认时间自动推进）。
  2. 在 `100%` / `150%` / `200%` DPI 缩放下核对顶栏搜索框水印与即时过滤、学科蓝绿胶囊、时间珊瑚橙胶囊、「仅看答案 / 讲评」开关、结果条「共找到 N 个课件」、列表行 PPT/PDF 色块、「含答案/含讲评」橙色标签、右侧「编辑 / 改科 / ▶ 放映」按钮及底部浅绿提示条，确认无裁切或文字截断。
  3. 点击「设置」按钮验证遮罩弹层显示效果，分别测试「开机自启动」开关（对照 `shell:startup`）、「课件自动收集」开关（对照右下角托盘菜单「暂停收集 / 恢复收集」状态同步）及「课件库位置 -> 打开」。
  4. 点击任意行主体或「▶ 放映」触发全屏放映、`Esc` 退出，验证「改科」弹窗移动文件与阶段 5 关窗进托盘/单实例唤醒/`--autostart` 不弹窗无回退。

---

## 6. 阶段 6 小修订 REV1 记录（v1.2.1：撤掉顶栏副标题）

依据 `docs/DISPATCH_STAGE6_REV1.md` 完成顶栏副标题整行移除、垂直居中调整、版本升级至 `1.2.1` 及重新打包。

### 6.1 改动文件清单
- `src/SlideKeeper.Viewer/SlideDisplayHelper.cs`：删除常量 `HeaderBrandSubtitle`。
- `src/SlideKeeper.Viewer/HeaderBarPanel.cs`：
  - 彻底移除 `_subtitleLabel` 控件与 `_subtitleFont` 字体（构造函数、字段、`Controls.Add` 与 `Dispose` 均已清理）；
  - 抽取无 GUI 依赖的纯布局计算 `HeaderBarLayoutHelper.ComputeLayoutMetrics` 与 `HeaderBarLayoutMetrics` / `HeaderBarRect`（`DpiHelper.Scale(float, int)` 同步复用 `HeaderBarLayoutHelper.ScaleLogical`），按单行主标题「SlideKeeper 课件管家」高度直接围绕 `ContentHeight / 2` 垂直居中，确保与左侧 56px 图标、中间胶囊搜索框、右侧时钟胶囊共享同一水平中线，不留空白行且在窄窗与高 DPI 下不重叠；
  - 更新文件顶部注释，移除原副标题描述。
- `src/SlideKeeper.Viewer/DpiHelper.cs`：`Scale(float, int)` 复用 `HeaderBarLayoutHelper.ScaleLogical`，避免测试工程触发 GUI 程序集加载。
- `src/SlideKeeper.Core/Properties/AssemblyInfo.cs`、`src/SlideKeeper.Agent/Properties/AssemblyInfo.cs`、`src/SlideKeeper.Viewer/Properties/AssemblyInfo.cs`、`src/SlideKeeper.App/Properties/AssemblyInfo.cs`：`AssemblyVersion` 与 `AssemblyFileVersion` 统一升级为 `1.2.1.0`。
- `src/SlideKeeper.Viewer/app.manifest`、`src/SlideKeeper.App/app.manifest`：`<assemblyIdentity version>` 统一升级为 `1.2.1.0`。
- `src/SlideKeeper.Viewer.Tests/Program.cs`：更新第 11 组测试（删除 1 项原副标题文案断言，新增 9 项 REV1 校验）。
- `release/SlideKeeper/version.txt`：版本号升至 `1.2.1`，去除原副标题文字引用，更新测试通过数为 `121 / 81 / 187`（UTF-8 BOM + CRLF）。
- `release/SlideKeeper/安装说明.txt`：标题版本号同步更新为 `v1.2.1`（UTF-8 BOM + CRLF），全篇核对无原副标题文案残留。
- `release/SlideKeeper/SlideKeeper.exe`、`release/SlideKeeper/SlideKeeper.Core.dll`、`release/SlideKeeper/SlideKeeper.exe.config`：更新为 v1.2.1 Release 产物。
- `release/SlideKeeper-完整安装包.zip` 与 `~/workspace/goals/slidekeeper/files/SlideKeeper-完整安装包.zip`：重新打包并覆盖复制。

### 6.2 全仓残留排查与测试变更说明
- **全仓 grep 核查**：在 `src/` 代码及 `release/` 发布目录全量检索原副标题句与 `HeaderBrandSubtitle` / `_subtitleLabel` / `_subtitleFont`，确认 C# 源码、测试断言、二进制可执行文件、`version.txt` 与 `安装说明.txt` 中均已无任何残留（仅保留 `docs/DISPATCH_STAGE6*.md` 历史派工单及本笔记第 1–5 节历史记录）。
- **测试变更明细（`SlideKeeper.Viewer.Tests` 第 11 组）**：
  - **删除断言（-1 项）**：删除原绑定副标题常量的 `TestAssert.Equal("...", SlideDisplayHelper.HeaderBrandSubtitle, ...)`。
  - **新增断言（+9 项）**：校验 `SlideDisplayHelper` 不再定义 `HeaderBrandSubtitle` 字段、`HeaderBarLayoutMetrics` 不含副标题布局区域，以及 `HeaderBarLayoutHelper.ComputeLayoutMetrics` 在 `100% DPI (1920px)`、`100% DPI (840px 最小窗宽)` 与 `200% DPI (1920px)` 下主标题垂直居中于内容区、与图标/搜索框/时钟胶囊水平中线对齐（误差 `<= 1px`）、不触碰底部分隔线且四要素水平无重叠。
  - Viewer 测试总用例由基线 `179` 净增至 **`187`**（`179 - 1 + 9 = 187`）。

### 6.3 本机编译、全部测试结果与 v1.2.1 新包校验
- **全量编译**：`/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental`
  - 结果：全部 7 个工程编译通过，**`0 Warning(s), 0 Error(s)`**。
- **Mono 单元测试实测（Linux `Mono 6.8.0.105`）**：
  - `SlideKeeper.Core.Tests`：**`PASS=121, FAIL=0`**
  - `SlideKeeper.Agent.Tests`：**`PASS=81, FAIL=0`**
  - `SlideKeeper.Viewer.Tests`：**`PASS=187, FAIL=0`**
- **v1.2.1 打包清单（`release/SlideKeeper/`，保持 5 件结构，无 `.pdb`/测试文件/散装字体）**：

| 包内相对路径 | 大小 (Bytes) | SHA256 |
|---|---:|---|
| `SlideKeeper/SlideKeeper.Core.dll` | 45,056 | `2c033a435a462786fb35fefb1cdca5fa3162cfa9501888b8790ee7effb559ad0` |
| `SlideKeeper/SlideKeeper.exe` | 25,564,160 | `513639816336f106f673d6a29004989410fad19a8f400fa82db99d8286f4294f` |
| `SlideKeeper/SlideKeeper.exe.config` | 169 | `d3ac458f80301bf7e6b9428a5a479317a613e0145a23d98315a3a3906ba9436a` |
| `SlideKeeper/version.txt` | 932 | `1f67808680b196ea6ceecbd61530e24006bb12be6d89c8bb7fdc78d0d333d02e` |
| `SlideKeeper/安装说明.txt` | 7,011 | `0b5324af2bf22cf6ff62caf80f0d24644bed9f9a51bae2aeceb12e9074cc2a12` |

- **发布压缩包校验**：
  - `release/SlideKeeper-完整安装包.zip`：`17,205,394` 字节，SHA256：**`a3eaecfa46a3689b3dad955941eadf2c5ed735259c415d126be927b350c81060`**（ZIP 内中文文件名 `安装说明.txt` 保持 UTF-8 标志 `0x800`）。
  - `~/workspace/goals/slidekeeper/files/SlideKeeper-完整安装包.zip`：已覆盖复制，大小（`17,205,394` 字节）与 SHA256 完全一致。
- **真机待验补充**：本机仍为 Linux 环境，未运行 Windows GUI；Windows 实机请额外核对顶栏已无副标题行且「SlideKeeper 课件管家」与左侧 56px 图标、中间搜索框、右侧时钟胶囊垂直居中对齐。
