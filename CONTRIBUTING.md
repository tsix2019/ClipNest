# 参与开发 / Contributing

欢迎提交 Issue 和 Pull Request。下面是从源码构建和调试 ClipNest 需要的信息。

## 从源码构建

需要 [.NET 10 SDK](https://dotnet.microsoft.com/download)。本地调试使用框架依赖模式，还需要安装 [Windows App Runtime 2.3](https://learn.microsoft.com/windows/apps/windows-app-sdk/downloads)。

```powershell
dotnet run --project tests/ClipNest.Core.Tests
dotnet run --project tests/ClipNest.Data.Tests
dotnet run --project tests/ClipNest.Platform.Tests
dotnet build src/ClipNest.App -c Release -p:Platform=x64
```

发布版（自包含 + Native AOT）由 CI 构建，见 [`.github/workflows/ci.yml`](.github/workflows/ci.yml)。

## 技术栈

- **界面**：WinUI 3（Windows App SDK 2.3）、`x:Bind`、Native AOT。
- **存储**：Windows 自带的 SQLite（winsqlite3）+ FTS5 trigram 全文索引，没有原生依赖。
- **系统集成**：剪贴板监听、`SendInput` 粘贴、全局热键、托盘图标，直接调用 Win32 API。
- **图像与文字识别**：WIC 和 Windows.Media.Ocr，都在本机完成。

## 调试用的环境变量和参数

数据默认保存在 `%LocalAppData%\ClipNest\`。

- `CLIPNEST_DATA=<目录>`：使用其他数据目录。
- `CLIPNEST_SNAPSHOT=<目录>`：写入示例数据，把面板和设置窗口渲染成 PNG 后退出（CI 冒烟测试用）。
- `CLIPNEST_DEMO=1`：写入演示数据并铺上生成的壁纸，不记录真实剪贴板（README 截图用）。
- `ClipNest.exe --toggle`：切换面板显示，可以绑定到其他快捷工具。

## 网站

`site/` 是 GitHub Pages 官网（介绍页 + 隐私政策），推送到 `main` 后由 [`.github/workflows/pages.yml`](.github/workflows/pages.yml) 自动发布。`docs/images/` 下的截图会在发布时复制进网站。

## Building from source (English)

Install the .NET 10 SDK (and Windows App Runtime 2.3 for local framework-dependent builds), then run the commands above. Release builds (self-contained, Native AOT) are produced by CI.
