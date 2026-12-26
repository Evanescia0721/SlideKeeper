# SlideKeeper 阶段 9 终版收尾交付说明（v1.5）

## 1. 任务执行边界确认

严格按 `docs/DISPATCH_STAGE9_FINAL.md` 执行阶段 9 终版升版、编译验证与组包自检：
- **未修改任何功能代码**：所有 `.cs` 业务/UI/测试源码均零改动；
- **未部署 Netlify、未改动复古站**：`netlify-drop/`、`netlify-drop.zip` 等保留原样未动；
- **旧版 v1.4 包保留未动**：`~/workspace/goals/slidekeeper/files/SlideKeeper-完整安装包.zip` 与 `release/SlideKeeper-完整安装包.zip`（均为 `17,220,511` 字节，SHA256 `02653dabe71ad89317d3d8ef9394e179899aad79bdbd561325846b55a4125964`）均保持原封不动。

---

## 2. 升版改动清单（统一升至 `1.5.0.0`）

### 2.1 `AssemblyInfo.cs` 与 `app.manifest` 改动
全部 7 个工程（含 3 个测试工程）的 `AssemblyVersion` / `AssemblyFileVersion` 与 2 处 `app.manifest` 的 `assemblyIdentity` 统一升为 `1.5.0.0`：

| 文件路径 | 原版本 | 新版本 |
|---|---|---|
| `src/SlideKeeper.Core/Properties/AssemblyInfo.cs` | `1.4.0.0` | `1.5.0.0` |
| `src/SlideKeeper.Agent/Properties/AssemblyInfo.cs` | `1.4.0.0` | `1.5.0.0` |
| `src/SlideKeeper.Viewer/Properties/AssemblyInfo.cs` | `1.4.0.0` | `1.5.0.0` |
| `src/SlideKeeper.App/Properties/AssemblyInfo.cs` | `1.4.0.0` | `1.5.0.0` |
| `src/SlideKeeper.Core.Tests/Properties/AssemblyInfo.cs` | `1.0.0.0` | `1.5.0.0` |
| `src/SlideKeeper.Agent.Tests/Properties/AssemblyInfo.cs` | `1.0.0.0` | `1.5.0.0` |
| `src/SlideKeeper.Viewer.Tests/Properties/AssemblyInfo.cs` | `1.0.0.0` | `1.5.0.0` |
| `src/SlideKeeper.App/app.manifest` | `1.4.0.0` | `1.5.0.0` |
| `src/SlideKeeper.Viewer/app.manifest` | `1.4.0.0` | `1.5.0.0` |

### 2.2 代码内其他用户可见版本字符串核查
对 `src/` 下全部 `.cs` 源码执行静态检索，核查界面标题、托盘文本、关于信息及日志头：
- `src/SlideKeeper.Viewer/SlideDisplayHelper.cs`：`HeaderBrandTitle = "SlideKeeper 课件管家"`（无版本号）
- `src/SlideKeeper.App/UnifiedApplicationContext.cs`：托盘提示 `"SlideKeeper 课件助手"` / `"SlideKeeper 课件助手 (已暂停)"`、退出日志 `"SlideKeeper 合并版正常彻底退出"`（无版本号）
- `src/SlideKeeper.Agent/AgentServiceHost.cs`：启动日志 `"SlideKeeper 后台服务初始化启动: ..."` 与 `"=== 本次启动挂载的监控/扫描路径 ==="`（无版本号）
- 全仓 `.cs` 源码内**不存在**任何硬编码用户可见版本号（无关于弹窗、标题栏版本号或日志头版本号），因此**未修改任何 `.cs` 代码**。

---

## 3. `安装说明.txt` 与 `version.txt` 改动记录

### 3.1 `release/SlideKeeper/安装说明.txt` 逐处改动记录
已逐行通读全文共 100 行：
1. **旧版本号更新（第 1 行）**：
   - 原文：`SlideKeeper 课件管家 (v1.4 合并版) - 安装与使用说明`
   - 改为：`SlideKeeper 课件管家 (v1.5 合并版) - 安装与使用说明`
2. **旧框架版本核查结论**：
   - 通读第 1–100 行，全文**原本未出现**“需要 .NET Framework 4.8”或任何旧 `.NET Framework` 框架版本字样。
   - 第 29 行“如果之前装过 1.0 分体版……”系指清理历史旧分体版的引导语，并非当前版本号，依据“其余内容不动”原则保持原样未改。
3. **编码与行尾保持**：保留原 UTF-8 BOM + CRLF 格式（实测大小仍为 `8,610` 字节）。

### 3.2 `release/SlideKeeper/version.txt` 更新内容
按 UTF-8 BOM + CRLF 写出更新（`2,115` 字节）：
- `版本号: 1.5`、`构建日期: 2026-11-30`；
- 补充 `目标框架: .NET Framework 4.6 (net46，Windows 10 原生自带框架即可运行，无需另装 .NET 4.8)`；
- 同步 `分类与规则`（V3 词库 10 类目 867 词含英语「派生词」，`.v1.bak`/`.v2.bak` 备份升级至 `Version=3`）、`收集范围与时间基准`（微信 3.x/4.0 与 QQ `UserDataInfo.ini`、非系统固定盘带未分类护栏全盘扫描 `DriveSweeper`、移动/复制时间戳保全与 `LastWriteTime` 基准）及 `查看与打开方式`（`OfficeSuiteDetector` 路由与失败提示、顶栏「字号：标准 / 大屏 (1.25×)」即时切换、学科胶囊 `FlowLayoutPanel` 12px 换行）；
- 同步更新三套单元测试实测数字（`330/330`、`301/301`、`321/321`）。

---

## 4. 全量编译与三套单元测试最终结果

### 4.1 全量 Release 编译
执行命令：
```bash
/home/hatch/workspace/tools/dotnet/dotnet build src/SlideKeeper.sln -c Release --no-restore --no-incremental
```
输出结果：
- `SlideKeeper.Core`、`SlideKeeper.Core.Tests`、`SlideKeeper.App`、`SlideKeeper.Viewer.Tests`、`SlideKeeper.Agent`、`SlideKeeper.Agent.Tests` 全部 6 个工程编译通过；
- **`Build succeeded. 0 Warning(s), 0 Error(s)`**。

### 4.2 三套单元测试实测（Linux `Mono 6.8.0.105`）
升版全量编译后重新运行全部三套 `net46` 测试程序：

| 测试工程 | 命令 | 结果 |
|---|---|---|
| `SlideKeeper.Core.Tests` | `mono src/SlideKeeper.Core.Tests/bin/Release/net46/SlideKeeper.Core.Tests.exe` | **`PASS=330, FAIL=0`** |
| `SlideKeeper.Agent.Tests` | `mono src/SlideKeeper.Agent.Tests/bin/Release/net46/SlideKeeper.Agent.Tests.exe` | **`PASS=301, FAIL=0`** |
| `SlideKeeper.Viewer.Tests` | `mono src/SlideKeeper.Viewer.Tests/bin/Release/net46/SlideKeeper.Viewer.Tests.exe` | **`PASS=321, FAIL=0`** |

（三套合计 `952/952` 全绿通过，无失败、无跳过。）

---

## 5. v1.5 安装包校验与解压自检结果

### 5.1 最终压缩包产物
- 目标路径：`~/workspace/goals/slidekeeper/files/SlideKeeper-完整安装包-v1.5.zip`（同时保留本地副本 `release/SlideKeeper-完整安装包-v1.5.zip`）
- **文件大小**：**`18,388,871` 字节**
- **SHA256**：**`a43583269c169fee3ca7b86a89f1c76010ec68e8ea9b200982342e3ddba1a4d6`**

### 5.2 自检 1：解压核对 9 个文件齐全（无多余文件、无 `.pdb`）
使用 `unzip` 将 `~/workspace/goals/slidekeeper/files/SlideKeeper-完整安装包-v1.5.zip` 解压至临时目录逐项核对，共 **9** 个条目（中文条目 `SlideKeeper/安装说明.txt` 与 `SlideKeeper/SlideKeeper-使用说明.pdf` 均已启用 zip UTF-8 文件名标志 `0x800`）：

| 包内相对路径 | 大小 (Bytes) | SHA256 | 备注 |
|---|---:|---|---|
| `SlideKeeper/SlideKeeper.exe` | 276,992 | `37d489b2f084f96306f69ee2bdff84424216bcb7715456221345e1eed8a424b3` | 新 Release 产物（net46，已嵌入 `app.ico`） |
| `SlideKeeper/SlideKeeper.Core.dll` | 85,504 | `10469e570c23ca98c398f01a2c317ca3a177b73ecb25a2e37b1720a252a34849` | 新 Release 产物（net46） |
| `SlideKeeper/SlideKeeper.exe.config` | 169 | `c3ff3b7100f1a0d0580e3f95d0b7f628d0d5a22342b888d2c647cc2ec146f5bd` | `v4.6` 运行时配置 |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-55-Regular.ttf` | 8,532,824 | `be33bc8d45ced30fa5c542f6f056565baf85003d4e079522110d76016f8a04e2` | 与 `assets/fonts/` 一致 |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-65-Medium.ttf` | 8,429,388 | `d92b378a2d08ac1e5c2b87d03b9939fdfae93d3c336b6a13ac4e00ce44f6db9e` | 与 `assets/fonts/` 一致 |
| `SlideKeeper/fonts/AlibabaPuHuiTi-3-85-Bold.ttf` | 8,371,268 | `d50f483fd8d9f95f9edbecdc199aee5fa9ddc5db8027f0d80334c3f502af61c8` | 与 `assets/fonts/` 一致 |
| `SlideKeeper/version.txt` | 2,115 | `2e201315df4260fd335b7d0e52762e3c047359f9d53e6979ed80d1e2b108264e` | UTF-8 BOM + CRLF |
| `SlideKeeper/安装说明.txt` | 8,610 | `ca14d332db4f9f982e45d17b850673c9bd17c7b7584e3495ed2aff31e0469d90` | UTF-8 BOM + CRLF，`flag_bits=0x800` |
| `SlideKeeper/SlideKeeper-使用说明.pdf` | 1,538,371 | `429f974ab95bcc62b24c5b6cc60a12bf7d4311114fa260fe220c89eca07257f9` | 原样复制，`flag_bits=0x800` |

- **PDF 原样复制校验**：
  - 源文件 `~/workspace/user/files/SlideKeeper____________0_aunk.pdf`：`1,538,371` 字节，SHA256 `429f974ab95bcc62b24c5b6cc60a12bf7d4311114fa260fe220c89eca07257f9`；
  - 解压出的 `SlideKeeper/SlideKeeper-使用说明.pdf`：`1,538,371` 字节，SHA256 `429f974ab95bcc62b24c5b6cc60a12bf7d4311114fa260fe220c89eca07257f9`（字节数与内容逐字节完全一致）。

### 5.3 自检 2：解压后 `SlideKeeper.exe.config` 原文
```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <startup>
    <supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.6" />
  </startup>
</configuration>
```
已确认 `sku=".NETFramework,Version=v4.6"`。

### 5.4 自检 3：解压后 `exe` / `dll` 版本读取结果
通过 `.NET` `AssemblyName.GetAssemblyName` 与 `FileVersionInfo.GetVersionInfo`（及 PE `VS_FIXEDFILEINFO` 资源校验）实测解压目录产物：
```text
SlideKeeper.exe | AssemblyVersion=1.5.0.0 | FileVersion=1.5.0.0 | ProductVersion=1.5.0.0
SlideKeeper.Core.dll | AssemblyVersion=1.5.0.0 | FileVersion=1.5.0.0 | ProductVersion=1.5.0.0
```
同时全套构建产物 `SlideKeeper.Core.Tests.exe`、`SlideKeeper.Agent.exe`、`SlideKeeper.Agent.Tests.exe`、`SlideKeeper.Viewer.Tests.exe` 亦均已实测为 `AssemblyVersion=1.5.0.0 | FileVersion=1.5.0.0 | ProductVersion=1.5.0.0`。

### 5.5 自检 4：全工程 `TargetFramework` 仍为 `net46`
执行 `grep -rn "<TargetFramework>" src/*/*.csproj` 输出原文：
```text
src/SlideKeeper.Agent.Tests/SlideKeeper.Agent.Tests.csproj:5:    <TargetFramework>net46</TargetFramework>
src/SlideKeeper.Agent/SlideKeeper.Agent.csproj:5:    <TargetFramework>net46</TargetFramework>
src/SlideKeeper.App/SlideKeeper.App.csproj:5:    <TargetFramework>net46</TargetFramework>
src/SlideKeeper.Core.Tests/SlideKeeper.Core.Tests.csproj:5:    <TargetFramework>net46</TargetFramework>
src/SlideKeeper.Core/SlideKeeper.Core.csproj:4:    <TargetFramework>net46</TargetFramework>
src/SlideKeeper.Viewer.Tests/SlideKeeper.Viewer.Tests.csproj:5:    <TargetFramework>net46</TargetFramework>
```

---

## 6. 环境声明

本机为 Linux 容器环境，Release 编译基于 `/home/hatch/workspace/tools/dotnet/dotnet`（`net46` 参考程序集），三套单元测试运行于 `Mono 6.8.0.105`，**未在本机运行 Windows GUI 程序 `SlideKeeper.exe`**。老 Win10 教室白板机首次启动、字体渲染、全盘扫描护栏、软件探测打开方式及字号大屏切换待上目标 Windows 实机终验。
