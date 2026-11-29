# 仓库贡献指南

## 项目结构与模块组织

本项目是《黑神话：悟空》WeGame 版的 Windows 存档统计工具，仅在本机处理数据，以只读方式访问原始存档。

- `wukong-analytics/`：C# 命令行、存档解析、Protobuf 解码、统计、资料目录和 SQLite 历史记录。
- `wukong-analytics/Desktop/`：WPF 界面、后台代码、样式，以及 `Assets/` 中的图片和图标。
- `wukong-analytics/tests/`：Python 集成测试和 `DesktopSmoke/` 桌面冒烟测试程序。
- `wukong-analytics/portable/`：便携版命令行启动脚本。
- `docs/`：架构和统计口径文档。

## 构建、测试与开发命令

开发环境需要 Windows 和 .NET 10 SDK，集成测试还需要 Python。SQLite 使用 Windows 系统组件，无须额外 NuGet 包。在 `wukong-analytics/` 目录执行：

```powershell
# 构建并启动桌面程序
 dotnet build Desktop/Wukong.Desktop.csproj -c Release
 dotnet run --project Desktop/Wukong.Desktop.csproj -c Release --no-build

# 构建命令行程序并单次扫描
 dotnet build Wukong.Analytics.csproj -c Release
 dotnet run --project Wukong.Analytics.csproj -c Release --no-build -- --once

# 集成测试、桌面冒烟测试和基础扫描检查
 python tests/integration.py dotnet bin/Release/net10.0/Wukong.Analytics.dll
 dotnet run --project tests/DesktopSmoke/DesktopSmoke.csproj -c Release
 ./smoke-test.ps1
```

## 编码风格与命名约定

遵循相邻 C# 代码的风格：四空格缩进、花括号独占一行、文件范围命名空间；类型和方法使用 PascalCase，参数和局部变量使用 camelCase。保留可空类型标注。WPF 视图与对应的 `.xaml.cs` 文件保持同名，解析和统计逻辑与界面展示分离。目前没有专用格式化或静态检查配置，避免无关的格式调整。

## 测试要求

现有测试使用 Python 标准库和自定义冒烟测试程序，没有采用单元测试框架，也未设置数值化覆盖率门槛。扩展现有测试时，使用合成存档和清晰的场景名称。根据改动覆盖原始存档保护、损坏输入、去重和历史记录行为；界面改动需运行桌面检查。

## 提交与合并请求

遵循 `CONTRIBUTING.md`：从 `develop` 创建 `feature/short-kebab-name` 分支，验证后合入 `develop`，`main` 保留稳定版本。现有提交使用简短中文说明，尚无固定提交前缀约定。

合并请求应说明改动目的、验证结果和相关问题；界面改动附截图。每个功能分支需更新 `wukong-analytics/Directory.Build.props` 中的版本号，并在 `wukong-analytics/CHANGELOG.md` 顶部添加日期、用户可见改动和分支名注释。

## 隐私与生成文件

不要提交真实存档、SQLite 数据库、统计结果或构建产物。分享日志和截图前，检查角色名、平台 ID 和绝对路径等个人信息。保持数据仅在本机处理，并确保游戏存档始终只读。
