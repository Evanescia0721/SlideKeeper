# SlideKeeper

给学校教室一体机用的课件归档小工具。老师把课件随手放在桌面、下载文件夹、QQ/微信缓存里，它自动按科目收进课件库，晚自习打开查看器就能大字找、大字看。

免费、免安装，解压就能用，低配白板机也跑得动。

## 下载

到本仓库的 Releases 里下最新版 zip，解压后双击 `SlideKeeper.exe` 即可。第一次运行会在桌面建快捷方式并设置开机自启（托盘里可以关）。

## 它能做什么

- **自动归档**：开机和点「刷新」时扫描桌面（含公共桌面）、下载、文档（深度 6 层，QQ/微信缓存也能扫到），按科目三级判定归档到 `D:\班级课件库`：文件名带科目名优先 → 关键词匹配 → 兜底「其他-未归类」。
- **判重保护**：快速指纹（大小 + 首尾 64KB）命中后，还要全文逐字核对一致才合并；内容不同的改名保留，绝不误删老师的课件。归档操作有日志，设置页可撤销。
- **晚自习查看器**：字体是阿里巴巴普惠体 3.0，大字高对比；白板挂得高，所以搜索框和所有要点的按钮都在屏幕下方，上面只放标题和时钟。
- **AI 解答（自定义版）**：在「设置 → AI 模型」填你自己在大模型服务商申请的 API Key（内置 DeepSeek 官方、MiniMax、小米 MiMo、智谱 GLM 四个预设，也可自定义任何 OpenAI 兼容接口），选中课件就能让 AI 讲解、给提示（分三层，不直接给答案）、出题、划重点，也能自由打字提问。问答按文件指纹 + 服务商 + 模型缓存到本地，重复打开不重复花钱。没填 Key 时其他功能全部照常。

## 数据放哪

- 课件和配置都在 `D:\班级课件库`（含 `_Config` 子目录），删程序文件夹不影响课件库。
- AI 设置存在 `_Config/ai-settings.json`，**API Key 是明文**，只适合放在自己教室的电脑上，别把这个文件发给别人。
- 升级/换版本：先退出托盘程序，删掉旧的程序文件夹（别删课件库），解压新版打开一次即可，配置自动沿用。

## 从源码构建

环境：Windows + .NET SDK（目标框架 net46），或任何能跑 `dotnet build` 的机器。

```
dotnet build src/SlideKeeper.sln -c Release
```

一份代码、三个口味，用 MSBuild 属性切换：

| 口味 | 命令 | 说明 |
| --- | --- | --- |
| 自定义 AI 版（公开版） | `dotnet build src/SlideKeeper.App/SlideKeeper.App.csproj -c Release -p:SlideKeeperByok=true` | 只有直连 AI，不含任何中转代码 |
| 不带 AI 版 | `dotnet build src/SlideKeeper.App/SlideKeeper.App.csproj -c Release -p:SlideKeeperNoAi=true` | 编译期移除全部 AI 文件 |
| 中转版 | 默认构建 | AI 走一个自建中转服务，端点是占位地址 `https://example.com/slidekeeper-tutor`，需自行部署兼容服务并改 `HttpAiAnswerProvider.DefaultEndpoint` |

构建产物在 `src/SlideKeeper.App/bin/Release/net46/`。组装完整包时，把 `assets/fonts/` 整个文件夹和 `assets/manual/SlideKeeper-使用说明.pdf` 拷到 exe 旁边。

测试（三个测试工程，控制台程序，直接运行看汇总行）：

```
dotnet build src/SlideKeeper.sln -c Release
SlideKeeper.Core.Tests.exe    :: 核心 728 条
SlideKeeper.Agent.Tests.exe   :: 收集 530 条
SlideKeeper.Viewer.Tests.exe  :: 界面与 AI 1647 条
```

## 结构

- `SlideKeeper.Core`：分类规则、指纹、课件库读写等纯逻辑
- `SlideKeeper.Agent`：文件夹扫描与归档执行
- `SlideKeeper.Viewer`：查看器界面与 AI 解答（含直连/中转两个提供者）
- `SlideKeeper.App`：托盘主程序，把上面三块组装成单个 exe

## 许可

MIT，见 LICENSE。字体（阿里巴巴普惠体 3.0）不在此许可范围内，按其官方授权使用。
