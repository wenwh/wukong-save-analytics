# 悟空手记

《黑神话：悟空》WeGame 版的 Windows 个人存档统计工具，可查看角色成长、收集进度、周目与章节统计，以及复战和连战战绩。存档只读，所有数据在本机处理。

[**下载 v0.0.2 · Windows x64 便携版**](https://github.com/wenwh/wukong-save-analytics/releases/download/v0.0.2/wukong-save-analytics-v0.0.2-win-x64.zip)　·　[版本说明与校验值](https://github.com/wenwh/wukong-save-analytics/releases/tag/v0.0.2)　·　[历史版本](https://github.com/wenwh/wukong-save-analytics/releases)

## 快速开始

1. 完整解压 `wukong-save-analytics-v0.0.2-win-x64.zip` 到游戏存档目录之外的可写文件夹。便携版自带 .NET 10 运行时。
2. 双击 **悟空手记.exe**。程序会自动扫描存档，找不到时点击「选择目录」，选中游戏的 `SaveGames` 文件夹。
3. 在「当前存档」中切换角色。点击「立即扫描」更新一次，或点击「开启监听」持续记录游戏保存时的变化。

**从旧版升级**　先退出旧版，将新版解压到新目录。首次启动前，把旧版的 `results` 文件夹复制到新版 `悟空手记.exe` 旁边，即可继续查看原有历史记录。

## v0.0.2 更新

- **复战与连战**新增进度条。复战按章回并排展示行者、入圣、齐天三档难度的挑战次数与最快用时，连战按组展示通关状态、挑战次数和最快整组用时。
- **战绩明细**可展开或收起。点击「战绩」查看单场用时、总伤害、最高单次伤害与承伤。按钮上的数字表示存档保留的战绩条数，无法据此推算累计胜场。
- **界面显示**修复了存档总览和导出图片中「悟」字头像模糊的问题，调整了窄窗口下的导航间距和主页面滚动条样式。

最快用时取自已保存的战绩。复战中，某档难度没有统计条目时，挑战次数显示「—」。有条目且计数为零时显示「0 次」。

## 主要功能

- 查看角色等级、灵蕴、经验和游戏时长，按存档槽位浏览成长趋势与保存记录。
- 查看装备、影神图、神通、收集进度和章回探索，以及复战和连战战绩。
- 手动扫描或监听存档变更，支持隐藏身份信息后导出总览图片。

## 程序截图

以下截图均由程序读取合成存档生成。等级、收集进度和战绩均为演示数据。

### 存档总览

![存档总览，展示演示角色的等级、游戏时长和收集进度](docs/screenshots/overview.png)

### 成长趋势

![成长趋势，展示六份合成快照中的等级变化](docs/screenshots/growth.png)

### 复战记录

![复战记录，按章回对比行者、入圣、齐天的挑战次数和最快用时](docs/screenshots/challenges.png)

### 连战记录

![连战记录，展示通关状态、整组最快用时和展开的战绩明细](docs/screenshots/continuous.png)

## 从源码构建

在 Windows 上安装 .NET 10 SDK，从仓库根目录运行以下 PowerShell 命令。扫描单份存档、监听目录和查询历史的命令行示例见[运行与测试](wukong-analytics/README.md)。

~~~powershell
dotnet build wukong-analytics/Desktop/Wukong.Desktop.csproj -c Release
dotnet run --project wukong-analytics/Desktop/Wukong.Desktop.csproj -c Release --no-build

# 单次扫描，自动发现存档
dotnet build wukong-analytics/Wukong.Analytics.csproj -c Release
dotnet run --project wukong-analytics/Wukong.Analytics.csproj -c Release --no-build -- --once

# 自动发现失败时，手动指定存档目录和统计输出目录
dotnet run --project wukong-analytics/Wukong.Analytics.csproj -c Release --no-build -- --path 'D:\Games\SaveGames' --output './results' --once
~~~

端到端测试使用 Python 标准库生成合成存档。项目使用 Windows 自带的 SQLite，无须额外安装数据库。测试命令见[开发与验证](wukong-analytics/README.md#开发与验证)。

## 技术方案与支持范围

程序在启动和定期补扫时递归检查存档目录，监听则通过文件变化事件触发读取。存档稳定后只读复制，校验并解码 Protobuf 字段，统计结果保存为本地 SQLite 与 JSON。角色增量对比相邻快照，收集与探索按核对清单计数，挑战最快时间取已保存战绩中的最小值。完整流程、架构图及各字段的计算口径见[技术方案](docs/architecture.md)。

已验证的格式是 WeGame 协议 14、保存构建 23831、加密标志 1 的编号角色存档。其他平台和格式需另行验证。部分历史统计依赖自动备份。

## 项目目录

| 路径 | 内容 |
| --- | --- |
| [wukong-analytics/](wukong-analytics/) | 命令行、存档解析、统计和历史查询的 C# 源码 |
| [wukong-analytics/Desktop/](wukong-analytics/Desktop/) | WPF 图形界面及项目图标 |
| [wukong-analytics/tests/](wukong-analytics/tests/) | 命令行集成与桌面测试 |
| [wukong-analytics/portable/](wukong-analytics/portable/) | Windows 便携版命令行脚本 |
| [docs/](docs/) | 技术方案文档 |
| outputs、work、bin、obj、results | 本地发布包、构建产物、临时文件及统计数据 |

开发分支与版本流程见[贡献说明](CONTRIBUTING.md)，界面版本对应[更新记录](wukong-analytics/CHANGELOG.md)。

## 本地数据与许可

应用在本机处理数据。运行生成的 JSON、SQLite 和总览图片可能包含角色名、平台 ID 或绝对路径。使用 `--output` 自定义统计位置时，建议选在仓库外，或放到已忽略的 `results/` 或 `work/` 下。提交问题时可使用合成样本或经核对的脱敏资料。

本项目是独立工具，与游戏开发商及发行平台无隶属关系。代码授权仍待项目维护者确认。当前仓库未提供 LICENSE，公开分发前需由维护者明确代码及资源的授权。
