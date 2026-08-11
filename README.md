<p align="center">
  <img src="WinUIShot/Assets/Brand/winuishot-logo.png" alt="WinUIShot logo" width="720">
</p>

![WinUIShot hero](WinUIShot/Assets/Brand/winuishot-hero.png)

# WinUIShot

WinUIShot 是一个基于 **WinUI 3 + Windows App SDK** 的轻量截图工具。它把常用截图动作收束到一个安静的设置窗口、一个可拖动悬浮按钮和一个全局热键里，适合日常快速截取、复制和保存屏幕内容。

## Highlights

| 能力 | 说明 |
| --- | --- |
| 矩形截图 | 拖拽框选区域，支持调整选区、移动选区、工具条确认、回车确认、Esc/右键取消。 |
| 截图标注 | 框选后可绘制自定义颜色矩形、自由涂抹马赛克和矩形马赛克，并支持逐步撤销。 |
| 窗口截图 | 鼠标悬停高亮目标窗口，单击或 Enter 捕获，Esc/右键取消。 |
| 全屏截图 | 捕获整个虚拟桌面，适合多显示器桌面全景。 |
| 剪贴板复制 | 截图后自动写入系统剪贴板，方便直接粘贴到聊天、文档或工单。 |
| JPG 保存 | 支持 0-100 JPG 质量设置，自动保存或每次另存为。 |
| 全局热键 | 默认 `Ctrl+Shift+S`，支持在设置窗口中改绑。 |
| 悬浮按钮 | 置顶工具窗，支持拖动、吸附屏幕边缘、位置持久化。 |
| 任务栏托盘 | 常驻通知区域；左键打开设置，右键可截图、打开设置或退出。关闭设置窗口时应用继续在后台运行。 |

## Visual Identity

<p>
  <img src="WinUIShot/Assets/Brand/winuishot-icon.png" alt="WinUIShot app icon" width="160">
  <img src="WinUIShot/Assets/Brand/winuishot-wide-logo.png" alt="WinUIShot wide logo" width="360">
</p>

品牌视觉围绕“截图选区框 + 窗口层 + 快门光点”展开：蓝色选区强调精准捕获，深色玻璃质感贴近 Windows Fluent 风格，暖色高光让图标在任务栏和文档中更醒目。

## Tech Stack

- **UI:** WinUI 3, XAML, Windows App SDK `1.8.260529003`
- **Target:** `net10.0-windows10.0.26100.0`
- **Packaging:** unpackaged desktop app
- **Capture:** GDI / `Graphics.CopyFromScreen`
- **Selection Overlay:** Windows Forms borderless top-level form
- **Persistence:** `%LocalAppData%\WinUIShot\settings.json`

## Region Annotation Toolbar

完成矩形框选后，选区旁会出现标注工具条：

- **选择：** 移动、缩放或重新框选截图区域。
- **矩形：** 按住左键拖动绘制无填充矩形；颜色菜单提供常用色和系统颜色选择器，并记住最后使用的颜色。
- **涂抹马赛克：** 按住左键自由涂抹；单击可添加一个圆形马赛克点。
- **矩形马赛克：** 拖动生成整块像素化区域。
- **撤销：** 点击撤销按钮或按 `Ctrl+Z` 撤销最近一次标注。
- **完成或取消：** 点击对勾或按 `Enter` 确认；点击叉号、按 `Esc` 或右键取消。

标注固定在原屏幕内容上。切回选择工具调整选区时，已有标注不会缩放或移动，只会根据最终选区进行裁剪。

## Build And Run

```powershell
dotnet build .\WinUIShot\WinUIShot.csproj -c Debug -p:Platform=x64
.\WinUIShot\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64\WinUIShot.exe
```

首次启动后会创建默认配置文件，默认保存目录为当前用户的 Pictures 文件夹。

## CI And Release

仓库包含 GitHub Actions 工作流 `.github/workflows/ci.yml`。它会在分支 push、Pull Request 和手动触发时执行 Release 构建，并上传 `WinUIShot-<ref>-win-x64.zip` 作为构建产物。

发布任意 Git tag 时，同一个工作流会自动创建 GitHub Release，并把 self-contained `win-x64` zip 附加到 Release 资产中：

```powershell
git tag v0.1.0
git push origin v0.1.0
```

打包命令使用未打包 WinUI 桌面应用模型，并显式启用 `WindowsAppSDKSelfContained=true`，生成的 zip 可以直接从解压目录运行 `WinUIShot.exe`。

## Default Settings

- 默认截图模式：矩形截图
- 默认矩形标注颜色：红色（会记住工具条中最后选择的颜色）
- 默认保存策略：复制到剪贴板并自动保存
- 默认剪贴板格式：复制为 JPG 文件
- 默认 JPG 质量：90
- 默认热键：`Ctrl+Shift+S`
- 全屏截图范围：整个虚拟桌面

## Project Layout

```text
WinUIShot/
├─ Assets/Brand/              # 新生成的图标、Logo、展示图
├─ Forms/RegionSelectionForm.cs
├─ Interop/NativeMethods.cs
├─ Models/AppSettings.cs
├─ Services/
│  ├─ ClipboardService.cs
│  ├─ HotkeyService.cs
│  ├─ ScreenshotService.cs
│  └─ SettingsService.cs
├─ FloatingToolWindow.xaml
└─ MainWindow.xaml
```

## Notes

GDI 截图会遵守系统和应用的内容保护策略。遇到受保护窗口、远程桌面保护策略或 DRM 内容时，截图中可能出现黑屏或空白，这是系统限制而不是应用保存逻辑错误。
