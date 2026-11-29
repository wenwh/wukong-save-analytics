# 悟空手记开发流程

- `main` 保留验证过的稳定版本。
- `develop` 汇总待发布的改动。
- 新功能从 `develop` 创建 `feature/<简短功能名>`，使用小写英文和连字符，例如 `feature/chapter-comparison`。

开始功能开发时，先切换到 `develop`，再创建功能分支。

```powershell
git switch develop
git switch -c feature/chapter-comparison
```

在功能分支上提交相关改动并运行适用的检查。通过后合入 `develop`。发布前验证 `develop` 上的整体改动，再将通过验证的版本合入 `main`。

程序统一使用 `wukong-analytics/Directory.Build.props` 中的三段版本号。每个功能分支对应一条版本记录。合入前更新版本号，并在 `wukong-analytics/CHANGELOG.md` 顶部加入该版本的日期、用户可见改动和分支名注释。更新记录随桌面程序打包。验证后，在 `main` 的发布提交创建 `v<版本号>` 标签。
