# 黑神话：悟空 · WeGame 个人存档统计

这个 Windows x64 工具读取编号角色槽位（如 ArchiveSaveFile.1.sav），显示等级、灵蕴、经验和累计游戏时长，并记录同一角色两次保存间的变化。所有数据保存在本机。

## 使用 Windows 运行包

从 [GitHub Releases](https://github.com/wenwh/wukong-save-analytics/releases/latest) 下载文件名以 `-win-x64.zip` 结尾的便携包。GitHub 自动生成的源码压缩包不含运行时。便携包内的命令行启动器依赖同级 `runtime/dotnet.exe` 和 `app/Wukong.Analytics.dll`。源码构建的桌面入口名为 `Wukong.Desktop.exe`。

点击窗口顶部的版本号可查看程序自带的更新记录。命令行也可用 `wukong.cmd --version` 查看版本号。

1. 将运行包完整解压到一个可写文件夹，放在游戏存档目录之外。
2. 双击 **悟空手记.exe** 打开中文图形界面。首次启动会自动定位 SaveGames 并扫描，找不到时点击「选择目录」。选择的目录保存在 results/desktop-directory.txt。
3. 在「当前存档」选择槽位。「存档总览」按角色、收集、配装、影神图、神通和章回探索排列。「查看收集明细」可展开已核对名称的物品。「隐藏身份」适合截图，会隐藏昵称和平台 ID。「成长趋势」可切换等级、灵蕴、累计经验或时长，「保存记录」列出最近 50 份快照。
4. 点击「开启监听」持续记录游戏保存，再次点击或关闭窗口即可停止。「立即扫描」用于单次更新。旧版用户可将原来的 results 文件夹复制到新程序旁边，继续使用原有历史。

在「存档总览」点击「导出图片」，选择要保存的位置即可获得整页 PNG，包括滚动区域。导出保留当前选中的周目、已展开的明细和身份显示状态。

在「复战 / 连战」中切换模式。复战按章回和难度比较挑战次数与用时，连战按组查看通关状态和最快整组用时。页头进度条分别显示有战绩的对手占比和已通关的组数占比，分母取自当前存档列出的对手或连战组总数。

有单场记录时，点击右侧「战绩」可展开或收起明细。按钮上的数字表示已保存的战绩条数。仅凭挑战次数和战绩条数无法还原累计胜场。

命令行入口仍可使用：双击 report.cmd 查看中文摘要，watch.cmd 持续监听，Ctrl+C 停止。

自定义位置可以将 SaveGames 文件夹拖到 report.cmd 或 watch.cmd 上。也可在解压目录的 PowerShell 中使用以下命令。运行包自带 .NET 10 运行时，SQLite 使用 Windows 系统组件。

~~~powershell
# 自动发现并单次扫描
.\wukong.cmd --once

# 指定存档根目录并持续监听
.\wukong.cmd --path "D:\Games\BlackMythWukong\b1\Saved\SaveGames"

# 只处理一份存档
.\wukong.cmd --file "D:\样本\ArchiveSaveFile.1.sav"

# 查询已有结果。--summary 显示中文摘要，--history 输出历史 JSON 数组
.\wukong.cmd --summary
.\wukong.cmd --history
~~~

所有命令都支持 --output "D:\我的统计"。扫描和查询需使用同一个输出目录。便携启动器的相对路径以解压目录为基准。存档位置按 --path、环境变量 WUKONG_SAVE_PATH、各磁盘根目录下的 WeGameApps/rail_apps/BlackMythWukong(2002122)/b1/Saved/SaveGames 顺序选择。自动发现多个候选或未发现时，请指定路径。使用普通目录，根目录下的子目录会递归扫描。

## 统计口径与隐私

统计公式、数据来源、文件格式和局限见[技术方案](../docs/architecture.md)。应用仅在本机读取存档，输出的 JSON、SQLite、目录配置、诊断日志和截图仍可能包含个人信息。分享截图前可用「隐藏身份」遮盖界面中的身份与存档目录，并在分享前检查成品。

## 开发与验证

先从仓库根目录执行 `cd wukong-analytics`，再用 .NET 10 SDK 构建。无需额外 NuGet 包。

~~~powershell
dotnet build Desktop/Wukong.Desktop.csproj -c Release
dotnet run --project Desktop/Wukong.Desktop.csproj -c Release --no-build
dotnet build Wukong.Analytics.csproj -c Release
dotnet run -c Release --no-build -- --once
python tests/integration.py dotnet bin/Release/net10.0/Wukong.Analytics.dll
./smoke-test.ps1
~~~

桌面冒烟测试需要指定合成存档、预期等级和预览图路径。下面的示例假设已在仓库根目录的 `work/` 下准备好等级为 38 的 `demo.sav`。样本需包含道具、装备和打坐点，加入复战与连战记录还可验证明细展开和收起。

~~~powershell
dotnet run --project tests/DesktopSmoke/DesktopSmoke.csproj -c Release -- ../work/demo.sav 38 ../work/preview.png
~~~

端到端测试使用 Python 标准库构造合成存档，验证实时分段写入、防抖、重命名替换、跨进程去重、旧占位结果升级、JSON 恢复、按游戏时间计算差值，以及损坏文件或更换角色时的行为。真实样本另与独立读取结果逐字段核对。

格式和字段含义参考 [WukongMM 的存档格式记录](https://github.com/aloneGtz/WukongMM/blob/main/docs/SAVE_FORMAT.md)。该文档基于 Steam 样本，本实现独立编写，以实际 WeGame 样本核对字段。[Achievement Tracker](https://github.com/nitingururajk/black-myth-wukong-achievement-tracker) 可用于后续研究收集统计；[BlackWukongSaveEditer](https://github.com/BlameTwo/BlackWukongSaveEditer) 属于实验性编辑器，均未作为本程序的运行依赖。
