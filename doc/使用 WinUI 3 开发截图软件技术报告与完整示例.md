# 使用 WinUI 3 开发截图软件技术报告与完整示例

执行摘要：这类截图工具用 **WinUI 3 桌面应用 + Win32 互操作** 是可行且工程上稳妥的路线。就你给出的需求而言，最适合的实现不是直接依赖 `Windows.Graphics.Capture` 做“系统选取器式捕获”，而是采用 **GDI/`Graphics.CopyFromScreen` 捕获整张虚拟桌面，再在上层做矩形裁剪**：这样更容易覆盖“矩形截图、全屏截图、全局热键、可拖动悬浮按钮、多显示器、JPG 质量、默认保存路径、自动保存或另存为、位置持久化”等需求，同时避免 `Windows.Graphics.Capture` 常见的选择器初始化、捕获边框、硬件支持检查等额外约束。示例代码以 **WinUI 3 + C# + .NET 7** 为主，项目形式选择 **Unpackaged WinUI 3** 以减少样板工程；但需要明确的是，**Windows App SDK 1.2 与 .NET 7 在 2026 年都已不处于推荐支持状态**，工程上更建议迁移到 **Windows App SDK 当前稳定版** 与 **.NET 8 LTS**。WinUI 3 本身是桌面窗口模型，窗口管理建立在 HWND/AppWindow 之上，这使得 `RegisterHotKey`、窗口样式修改、工具窗体、DPI 换算、多显示器坐标处理都可以被可靠接入。citeturn20search5turn27view0turn11search0turn11search2turn35search0turn22view1turn31search0

## 需求归纳与可行性结论

你指定的**功能需求**可以完整落地：支持矩形截图、全屏截图；截图后复制到系统剪贴板；默认图片格式为 JPG；支持 JPG 质量 0–100；支持默认保存位置；支持全局快捷键；支持可拖动的悬浮按钮并停靠不同位置；支持位置持久化；截图后可按配置“仅复制”“直接保存到默认位置”“弹出另存为”。其中，“是否必须弹出另存为”是**未指定**，因此示例将它设计成用户可切换的保存策略，而不是写死其中一种行为。citeturn35search0turn14search1turn14search2turn7view2turn11search2

你给出的**技术前提**里有三个“未指定”点需要在设计阶段明确。其一，**Windows App SDK 版本未指定**，本报告按“**1.2+ 设计思路**”展开，但示例代码落实在 **1.8 稳定版**这一更现实的基础上，因为官方生命周期页面显示 1.2 已于 2023 年停止服务，而 1.8 仍属于后续维护分支；其二，**.NET 目标框架未指定**，你要求样例主用 .NET 7，本报告照做，但会明确说明 `.NET 7` 已于 2024 年结束支持，生产实践建议升到 `.NET 8 LTS`；其三，**是否商店打包未指定**，因此示例默认采用 Unpackaged 方案，以便把重点放在窗口互操作和截图链路本身，而报告会同时给出打包建议。citeturn22view1turn31search0turn25view1turn21view3

需要特别说明的是，**“复制为 JPG 到剪贴板”**在 Windows 的开发语义里并不等于“剪贴板里一定以 `.jpg 文件` 身份存在”。官方 `DataPackage.SetBitmap` 文档明确表明它设置的是 `StandardFormats.Bitmap`，参数是“包含位图图像的流”；也就是说，示例可以把 **JPEG 编码后的流** 放进剪贴板入口，但多数目标应用粘贴时会将其当作“位图内容”处理，而不是把它识别成某个 JPEG 文件路径。这一点不是缺陷，而是 Windows 剪贴板图像契约本身的特性。若你后续的真实业务要求“下游必须以 JPEG 文件格式名义读取”，则应附加自定义格式或文件投递（file-drop）方案。citeturn10view0turn7view3turn8search3

## 技术选型与架构方案

本报告建议的整体架构是：**WinUI 3 负责主设置窗口与悬浮按钮窗口，Win32 负责窗口样式、全局热键、显示器坐标与 DPI，截图底层使用 GDI，矩形选择层使用一个零边框覆盖层**。这样设计的原因在于，WinUI 3 的窗口管理本来就同时依赖 `Window` 与 `AppWindow`，并且官方文档明确说明 WinUI 窗口功能建立在 HWND 模型之上，`AppWindow` 是 HWND 的高层抽象；这使得把 Win32 的热键、样式、监视器 API 融入 WinUI 3 是自然且官方认可的做法，而不是“旁门做法”。citeturn27view0turn29search7

截图路径上，本报告明确选择 **GDI `Graphics.CopyFromScreen` / `BitBlt` 型方案** 作为示例主路线，而不是 `Windows.Graphics.Capture`。理由很直接：官方屏幕捕获文章说明，`Windows.Graphics.Capture` 更适合“让用户先通过系统 UI 选择要捕获的显示器或窗口”，WinUI 3 里还必须先做 HWND 初始化；它还要求开发者检查 `GraphicsCaptureSession.IsSupported()`，并且捕获中通常存在系统边框提示。对一个以“**区域截图 + 全屏截图 + 热键 + 悬浮球**”为目标的轻量截图工具来说，GDI 一次性抓整张虚拟桌面、由应用自己完成矩形选择和裁剪，工程复杂度更低，行为也更接近传统截图工具。citeturn21view0turn21view1turn21view2turn11search0turn11search1

多显示器支持的核心不是“枚举每块屏幕再各抓一次”，而是先理解 **虚拟屏幕**。`GetSystemMetrics` 官方文档说明 `SM_XVIRTUALSCREEN / SM_YVIRTUALSCREEN / SM_CXVIRTUALSCREEN / SM_CYVIRTUALSCREEN` 描述的是所有显示器共同围成的边界矩形，其坐标可能出现负值；因此只要一次抓取整块虚拟屏幕，再以虚拟屏幕坐标系做矩形换算，就能天然支持主副屏、左侧副屏、上下堆叠屏等布局。悬浮按钮停靠则不应再依赖主屏指标，官方多显示器定位文档建议使用 `MonitorFromPoint`/`GetMonitorInfo` 获取当前监视器的工作区，这也是示例里悬浮球“拖到哪块屏就停靠哪块屏边缘”的基础。citeturn11search2turn11search3turn33search0turn33search2turn33search16

DPI 处理是实现里最容易出错的一部分。官方 WinUI/Windowing 文档明确指出，**XAML 使用 effective pixels**，而 **AppWindow/Win32 窗口坐标使用 physical pixels**；官方互操作示例也直接说明需要通过 `GetDpiForWindow` 在两种坐标系之间换算。示例因此采取一个很实用的分层：**主 WinUI 窗口与悬浮窗口的移动/停靠使用物理像素，截图位图与剪裁也全部使用物理像素**，从而把 DPI 风险集中在 UI 交互层；矩形选择层也采用像素级坐标，从根本上避免“125% 缩放下选区与最终裁剪区域偏移”的典型问题。citeturn27view0turn12search4turn12search7

从工程形态看，示例选择 **Unpackaged WinUI 3**。官方文档指出，新的 WinUI 3 项目默认是打包的，而 Unpackaged 分发则适合传统文件夹安装或企业内部场景；同时只要 `.csproj` 中设置 `<WindowsPackageType>None</WindowsPackageType>`，自动初始化器就会帮助未打包应用定位并加载合适的 Windows App SDK 运行时。这种形态很适合你的示例诉求，因为它减少了 MSIX、清单能力、商店资产等与核心截图逻辑无关的样板内容。citeturn21view3turn25view1turn18search0

```mermaid
flowchart TD
    A[全局热键 / 悬浮按钮 / 主窗口按钮] --> B[隐藏悬浮按钮]
    B --> C{截图模式}
    C -->|全屏| D[抓取虚拟桌面位图]
    C -->|矩形| D
    D --> E{是否矩形模式}
    E -->|是| F[显示区域选择覆盖层]
    F --> G[得到物理像素矩形]
    G --> H[从虚拟桌面位图裁剪]
    E -->|否| H2[直接使用整张位图]
    H --> I[JPEG 编码并应用质量参数]
    H2 --> I
    I --> J[复制到系统剪贴板]
    I --> K{保存策略}
    K -->|仅复制| L[结束]
    K -->|直接保存| M[写入默认目录]
    K -->|另存为| N[弹出保存选择器]
    M --> O[显示反馈并恢复悬浮按钮]
    N --> O
    L --> O
```

## 关键实现点与设计取舍

**屏幕捕获方法。** 示例用 `Graphics.CopyFromScreen` 完成一次性整屏抓取；其 .NET 文档定义就是“把与像素矩形对应的颜色数据从屏幕复制到绘图表面”。底层它对应传统 `BitBlt` 模式，而 `BitBlt` 的 Win32 文档是像素块搬运。对截图工具而言，这种方案的优点是：不依赖系统捕获选择器、不需要 Direct3D 设备初始化、非常适合“先抓全屏，再裁剪局部”的经典流程。缺点则是它属于桌面图像复制语义，遇到受保护内容、受策略限制的远程桌面或自带屏幕保护的窗口时，可能出现黑屏或空白。微软关于窗口内容保护和远程会话屏幕保护的文档都证明了这种限制真实存在。citeturn11search0turn11search1turn19search0turn19search1turn19search4

**多显示器与 DPI。** 这里最关键的工程规则只有两条。第一条，**截图像素坐标统一使用虚拟屏幕物理像素坐标**；第二条，**WinUI 中需要拖动或显示的窗口位置再做物理像素与有效像素换算**。这两条规则直接来自官方文档：虚拟屏幕指标给出的就是像素级矩形，WinUI 布局使用的是 effective pixels，而窗口移动/尺寸 API 使用的是 physical pixels。只要秉持这套坐标纪律，主副屏缩放比不一致时也不会把选区裁错到别处。citeturn11search2turn27view0turn12search4turn12search7

**JPG 编码与质量参数。** 如果你只关心“截图保存成 JPG 并可调质量”，最直接的 Windows 桌面实现就是对抓到的位图进行 JPEG 编码，并把 0–100 的质量参数映射到 JPEG 编码器。官方 Windows Imaging 文档说明 `BitmapEncoder` 支持 JPEG，`BitmapEncoder` 选项文档又明确给出 `ImageQuality` 的范围是 0–1，值越高质量越高。这说明“JPG 质量是编码阶段参数”而不是截图阶段参数。示例代码为了保持桌面应用开发成本低、减少 Direct3D/WIC/SoftwareBitmap 的桥接样板，采用 `System.Drawing.Common` 做 JPG 编码；该库在 .NET 6+ 中已被 Microsoft 明确标注为 **仅支持 Windows**，而你的目标正是 WinUI 3 Windows 桌面应用，因此这种取舍是成立的。citeturn7view0turn7view1turn28search0turn28search1turn28search2

**剪贴板处理。** 官方 `DataPackage.SetBitmap` 要求的是“包含位图图像的流”，设置结果对应 `StandardFormats.Bitmap`。因此示例做法是：先把位图编码为 JPEG 字节流，再用 `InMemoryRandomAccessStream` 包装后喂给 `SetBitmap`。这样可满足“复制图片到系统剪贴板”的用户层需求，并保证大多数目标应用可直接粘贴图像；但从开发契约上讲，这仍然属于 **Bitmap clipboard contract**，不是“把一个 `.jpg` 文件拖进剪贴板历史”。如果未来你要求某些应用以文件名或扩展名方式识别 JPEG，应增加 `StorageItems` 或自定义格式。citeturn10view0turn7view2turn7view3turn8search3

**可拖动悬浮窗口。** WinUI 3 的窗口管理依托 HWND/AppWindow，官方文档明确指出二者存在 1:1 映射；因此做“无任务栏图标、始终置顶、可手动拖动并持久化”的悬浮按钮，最佳路线是：用 WinUI 3 的第二个窗口承载 UI，用 AppWindow/Win32 样式控制外观和行为。示例具体采用两层手段：其一，用 `OverlappedPresenter.IsAlwaysOnTop` 做置顶；其二，用 `WS_EX_TOOLWINDOW` 把窗口变成工具窗口，从而不出现在任务栏和 Alt+Tab 中。官方扩展窗口样式文档对 `WS_EX_TOOLWINDOW` 的描述与这个目标完全一致。用户未指定“点击穿透”，所以示例**默认不启用**；若以后要启用，可再评估 `WS_EX_TRANSPARENT` 的副作用，它的官方语义更接近绘制时机透明，而不是通用意义上的输入穿透。citeturn15search9turn23view0turn23view2turn27view0

**全局热键注册与冲突处理。** 全局热键必须使用 `RegisterHotKey`。官方文档说明它定义的是系统级热键，成功后窗口会收到 `WM_HOTKEY` 消息；同时官方也明确指出：带 Windows 键的快捷方式通常保留给操作系统，F12 也始终保留给调试器，而已经被其他应用抢占的按键注册通常会失败。示例因此采用 `RegisterHotKey(hwnd, id, modifiers, vk)` + WndProc 子类化接收 `WM_HOTKEY`，并且在每次重新绑定前先调用 `UnregisterHotKey` 释放旧绑定。这样做既符合 Win32 规范，也能把“热键冲突”明确暴露为 UI 错误，而不是悄悄失效。citeturn35search0turn35search1turn35search5

**设置持久化。** 位置、质量、保存路径、快捷键等都属于典型“每用户配置”。官方 Windows 文档的确提供了 `ApplicationData.LocalSettings`/`LocalFolder` 这一组 API，但它更偏 WinRT/应用身份语义；而本示例是 Unpackaged WinUI 3，因此实践中采用 `%LocalAppData%` 下的 JSON 配置文件更直接，也更容易在未打包、传统安装、调试与发布环境之间保持一致。报告仍建议你在未来若切回 MSIX/Package Identity 时，再评估迁移到 `ApplicationData`。citeturn13search0turn13search3turn25view1turn21view3

## 界面交互、权限安全与发布建议

从 **UI/UX** 看，截图工具最重要的是“最少打扰”。因此主窗口不承担持续交互职责，它更像“设置中心”；日常操作入口应是**悬浮小按钮**与**全局热键**。悬浮按钮只做三类动作：点击触发默认截图模式；右键打开“立即截图 / 打开设置 / 退出”；拖动改位置并自动吸附到当前显示器工作区边缘。矩形选择层则应遵循桌面截图工具的常见交互：按下开始框选、拖拽改变大小、选区建立后可移动和重新调整边缘、`Enter` 确认、`Esc` 或右键取消。这样的交互模型与 WinUI 对对话与最小阻塞交互的设计原则是一致的。citeturn24view0turn27view0

保存与复制的**反馈**不宜用大量弹窗。微软在对话控件文档中强调，对话框应只用于阻塞性问题或明确选择，而不应把所有上下文消息都做成弹窗。基于这一原则，示例把“截图成功”“已复制”“已保存到某目录”“热键绑定失败”等消息统一做成主窗口 `InfoBar` 与悬浮窗口短暂提示，而不是每次都弹 `ContentDialog`。只有需要用户显式选文件路径时，才使用保存选择器。citeturn24view0

从**权限与安全**上说，这个工具没有摄像头、麦克风、位置等声明式能力需求；它本质上是一个 WinUI 3 桌面程序，依赖桌面图形与 Win32 API 完成截图和热键。真正要注意的不是“申请什么权限”，而是**哪些内容本来就不保证可被截取**：微软的 `SetWindowDisplayAffinity` 文档说明应用可以请求保护自己的窗口内容不被特定公共捕获 API 复制；远程桌面/云桌面上的屏幕捕获保护也会让受保护内容在截图里表现为黑屏或空白。因此，这类异常应被视为系统/策略限制，而不是截图工具 bug。citeturn19search0turn19search1turn19search17

关于 **UWP/Win32 混合注意事项**，WinUI 3 桌面开发本质就是“现代 XAML UI + 传统桌面窗口模型”。官方文档已经反复强调，WinUI 3 窗口仍然对应真实 HWND，很多 WinRT UI 对象在桌面应用里都要先与窗口句柄关联，例如 `GraphicsCapturePicker`、`FileSavePicker`、`FolderPicker` 等；同理，`ContentDialog` 在 `Window` 场景下则需要手动设置 `XamlRoot`。这意味着你的应用虽然 UI 是 WinUI 3，但工程上要把 HWND 互操作视为一等公民。citeturn21view0turn14search1turn14search2turn24view0turn29search14

关于**打包与发布**，如果你的目标是“尽快开发并在团队内部直接使用”，示例所选的 **Unpackaged** 路线最省事；如果你的目标是“更干净的安装/更新、商店分发、更多依赖 package identity 的集成能力”，则应回到 **Packaged/MSIX**。官方打包概览明确指出：打包应用更容易获得自动更新、上下文菜单扩展、后台任务、Share target 等能力，而 Unpackaged 则没有 package identity，但在文件系统、注册表和传统部署模型上更自由。本报告建议：**开发阶段先用 Unpackaged，正式发布前评估 MSIX**；“是否商店发布”因你未指定，故这里只给建议，不做单向强制。citeturn21view3turn25view1turn18search3turn18search4

## 测试、调试与风险清单

多显示器与不同缩放比是第一优先级测试项。至少应覆盖以下组合：主屏 100% + 副屏 125%，主屏在右副屏在左导致虚拟坐标为负值，主屏与副屏上下堆叠，截图过程中跨屏框选，以及悬浮按钮在不同显示器上的吸附与位置恢复。这样安排不是经验拍脑袋，而是因为官方文档已经明确：虚拟屏幕坐标可能跨越所有显示器边界，而 WinUI 布局与 AppWindow 坐标存在“有效像素/物理像素”差异。citeturn11search2turn33search0turn27view0turn12search7

热键测试要覆盖“正常注册、重复注册、冲突注册、Windows 键组合、F12、PrintScreen、前台/后台窗口触发、最小化后触发”。原因同样来自官方文档：`RegisterHotKey` 对被占用组合通常返回失败，Windows 键通常保留给系统，F12 永久保留给调试器，而某些默认系统热键如 PrintScreen 在窗口前台时可能被覆盖或受系统设置影响。你的 UI 必须把这些差异解释给用户，而不是简单把失败吞掉。citeturn35search0turn35search1

保存与路径测试要覆盖“默认目录不存在”“目录可写/只读”“另存为取消”“目录在网络驱动器”“路径含中文与空格”“连续截图高频命名冲突”。虽然这是通用桌面软件测试项，但在本项目里尤其重要，因为 Unpackaged 应用不依赖包身份存储，路径是用户真实文件系统路径。官方打包/未打包文档也说明这两种分发模型在文件与身份语义上差别明显。citeturn25view1turn21view3

受限场景测试应至少覆盖三类：第一，带内容保护的窗口；第二，受策略保护的远程会话；第三，`Windows.Graphics.Capture` 不可用设备上的降级路径验证。前两类是为了确认“空白/黑屏是系统保护而非截图器崩溃”，第三类是为了验证你的设计确实没有把核心功能绑死在更高要求的捕获 API 上。citeturn19search0turn19search1turn21view1

开放问题与限制也应提前写入设计文档。第一，**剪贴板中的图像虽然由 JPEG 流构造，但消费端通常按 `Bitmap` 契约读取**，这满足“复制图片”但不等价于“下游一定保留 JPG 文件语义”；第二，示例的“全屏截图”定义为**整个虚拟桌面**，不是“单块当前显示器”；第三，示例未启用“点击穿透”，因为你的需求对此标注为“未指定”，而工具窗默认仍应可点。citeturn10view0turn7view3turn11search2turn23view2

## 完整可编译示例代码

下面给出一套**可直接用于开发的完整示例工程**。它基于 **WinUI 3 + C# + .NET 7 + Windows App SDK 1.8 稳定包**，但代码尽量只使用 1.2+ 就有的关键 API 路径：窗口句柄互操作、AppWindow 获取、Win32 热键、传统 `Windows.Storage.Pickers`。如果你改用 .NET 8，只需要修改 `<TargetFramework>`；如果你改回 .NET 6，也只需要修改目标框架并确认你使用的 Windows App SDK 包版本与开发环境匹配。需要注意的是，**.NET 7 已结束支持**，所以你应把它视为“满足题设的演示目标”，而不是生产推荐版本。WinUI 开发环境按官方要求需要安装 WinUI/Windows App SDK 工作负载并开启开发者模式；如果采用本文的 Unpackaged 方式，则 `.csproj` 里要设置 `<WindowsPackageType>None</WindowsPackageType>`，并在目标机器上确保 Windows App SDK 运行时可用，或改为自包含发布。citeturn25view0turn25view1turn22view0turn31search0

建议的项目结构如下：

```text
WinUIShot/
├─ WinUIShot.csproj
├─ app.manifest
├─ App.xaml
├─ App.xaml.cs
├─ MainWindow.xaml
├─ MainWindow.xaml.cs
├─ FloatingToolWindow.xaml
├─ FloatingToolWindow.xaml.cs
├─ Models/
│  └─ AppSettings.cs
├─ Services/
│  ├─ SettingsService.cs
│  ├─ ScreenshotService.cs
│  ├─ ClipboardService.cs
│  └─ HotkeyService.cs
├─ Interop/
│  └─ NativeMethods.cs
└─ Forms/
   └─ RegionSelectionForm.cs
```

编译与运行步骤建议如下：先用官方 WinUI 开发环境创建一个空白 WinUI 3 C# 项目，再把项目文件、XAML、代码文件替换为下面内容；确认已安装 WinUI workload，切换到 **Unpackaged** 启动配置；首次运行后在主窗口里设置保存目录、质量与快捷键即可。若在目标机器上缺少 Windows App SDK 运行时，可按官方运行时下载页安装对应版本，或改成 self-contained 发布。citeturn25view0turn25view1turn22view0

主要参考来源集中来自 Microsoft 官方文档：WinUI/Windowing 总览、屏幕捕获、位图编码、剪贴板、全局热键、多显示器与 DPI、打包与未打包部署。对应链接均已体现在文中引用，可直接点开查阅原始页面。citeturn27view0turn21view0turn7view0turn7view2turn35search0turn11search2turn21view3turn25view1

**`WinUIShot.csproj`**

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net7.0-windows10.0.19041.0</TargetFramework>
    <TargetPlatformMinVersion>10.0.17763.0</TargetPlatformMinVersion>
    <RootNamespace>WinUIShot</RootNamespace>
    <ApplicationManifest>app.manifest</ApplicationManifest>

    <UseWinUI>true</UseWinUI>
    <UseWindowsForms>true</UseWindowsForms>
    <UseSystemDrawing>true</UseSystemDrawing>

    <WindowsPackageType>None</WindowsPackageType>
    <WindowsAppSDKSelfContained>false</WindowsAppSDKSelfContained>

    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <Platforms>x64</Platforms>
    <PlatformTarget>x64</PlatformTarget>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.WindowsAppSDK" Version="1.8.260529003" />
    <PackageReference Include="System.Drawing.Common" Version="7.0.0" />
  </ItemGroup>

  <ItemGroup>
    <Manifest Include="$(ApplicationManifest)" />
  </ItemGroup>
</Project>
```

**`app.manifest`**

```xml
<?xml version="1.0" encoding="utf-8"?>
<assembly manifestVersion="1.0" xmlns="urn:schemas-microsoft-com:asm.v1">
  <assemblyIdentity version="1.0.0.0" name="WinUIShot.app" />
  <trustInfo xmlns="urn:schemas-microsoft-com:asm.v3">
    <security>
      <requestedPrivileges>
        <requestedExecutionLevel level="asInvoker" uiAccess="false" />
      </requestedPrivileges>
    </security>
  </trustInfo>

  <application xmlns="urn:schemas-microsoft-com:asm.v3">
    <windowsSettings>
      <dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true/pm</dpiAware>
      <dpiAwareness xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">PerMonitorV2</dpiAwareness>
      <longPathAware xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">true</longPathAware>
    </windowsSettings>
  </application>
</assembly>
```

**`App.xaml`**

```xml
<Application
    x:Class="WinUIShot.App"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
    <Application.Resources />
</Application>
```

**`App.xaml.cs`**

```csharp
using Microsoft.UI.Xaml;
using WinUIShot.Services;

namespace WinUIShot;

public partial class App : Application
{
    public static MainWindow MainWindowInstance { get; private set; } = null!;
    public static FloatingToolWindow FloatingWindowInstance { get; private set; } = null!;
    public static SettingsService SettingsService { get; private set; } = null!;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        SettingsService = new SettingsService();

        MainWindowInstance = new MainWindow();
        MainWindowInstance.Activate();
        MainWindowInstance.InitializeAfterActivation();

        FloatingWindowInstance = new FloatingToolWindow();
        FloatingWindowInstance.Activate();
        FloatingWindowInstance.InitializeAfterActivation();

        MainWindowInstance.AttachFloatingWindow(FloatingWindowInstance);
    }
}
```

**`Models/AppSettings.cs`**

```csharp
using System.Text;
using Windows.System;

namespace WinUIShot.Models;

public enum CaptureMode
{
    Rectangle,
    FullScreen
}

public enum SaveBehavior
{
    ClipboardOnly,
    AutoSaveToDefaultFolder,
    AskEveryTime
}

[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Win = 8
}

public sealed class AppHotkey
{
    public HotkeyModifiers Modifiers { get; set; } =
        HotkeyModifiers.Control | HotkeyModifiers.Shift;

    public int VirtualKeyValue { get; set; } = (int)VirtualKey.S;

    public uint ToNativeModifiers(bool includeNoRepeat = true)
    {
        uint value = 0;

        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) value |= 0x0001;
        if (Modifiers.HasFlag(HotkeyModifiers.Control)) value |= 0x0002;
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) value |= 0x0004;
        if (Modifiers.HasFlag(HotkeyModifiers.Win)) value |= 0x0008;
        if (includeNoRepeat) value |= 0x4000;

        return value;
    }

    public override string ToString()
    {
        var sb = new StringBuilder();

        if (Modifiers.HasFlag(HotkeyModifiers.Control)) sb.Append("Ctrl+");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) sb.Append("Shift+");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) sb.Append("Alt+");
        if (Modifiers.HasFlag(HotkeyModifiers.Win)) sb.Append("Win+");

        sb.Append(VirtualKeyValueToString(VirtualKeyValue));
        return sb.ToString();
    }

    public static bool TryParse(string? text, out AppHotkey hotkey, out string error)
    {
        hotkey = new AppHotkey();
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(text))
        {
            error = "热键不能为空。";
            return false;
        }

        var tokens = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0)
        {
            error = "热键格式无效。示例：Ctrl+Shift+S";
            return false;
        }

        HotkeyModifiers modifiers = HotkeyModifiers.None;
        int? vk = null;

        foreach (var token in tokens)
        {
            switch (token.ToUpperInvariant())
            {
                case "CTRL":
                case "CONTROL":
                    modifiers |= HotkeyModifiers.Control;
                    break;
                case "SHIFT":
                    modifiers |= HotkeyModifiers.Shift;
                    break;
                case "ALT":
                    modifiers |= HotkeyModifiers.Alt;
                    break;
                case "WIN":
                case "WINDOWS":
                    modifiers |= HotkeyModifiers.Win;
                    break;
                default:
                    vk = ParseVirtualKey(token);
                    if (vk is null)
                    {
                        error = $"不支持的按键：{token}";
                        return false;
                    }
                    break;
            }
        }

        if (vk is null)
        {
            error = "请指定主键，例如 S / F8 / PrintScreen。";
            return false;
        }

        hotkey = new AppHotkey
        {
            Modifiers = modifiers,
            VirtualKeyValue = vk.Value
        };
        return true;
    }

    private static int? ParseVirtualKey(string token)
    {
        var normalized = token.ToUpperInvariant();

        if (normalized.Length == 1 && normalized[0] >= 'A' && normalized[0] <= 'Z')
        {
            return normalized[0];
        }

        if (normalized.Length == 1 && normalized[0] >= '0' && normalized[0] <= '9')
        {
            return normalized[0];
        }

        if (normalized.StartsWith("F", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(normalized[1..], out int fn) &&
            fn >= 1 && fn <= 24)
        {
            return 0x70 + (fn - 1); // VK_F1..VK_F24
        }

        return normalized switch
        {
            "PRTSC" or "PRINTSCREEN" => 0x2C,
            "SPACE" => 0x20,
            "ESC" or "ESCAPE" => 0x1B,
            "TAB" => 0x09,
            "ENTER" => 0x0D,
            "HOME" => 0x24,
            "END" => 0x23,
            "INSERT" => 0x2D,
            "DELETE" => 0x2E,
            "LEFT" => 0x25,
            "UP" => 0x26,
            "RIGHT" => 0x27,
            "DOWN" => 0x28,
            _ => null
        };
    }

    private static string VirtualKeyValueToString(int vk)
    {
        if (vk >= 'A' && vk <= 'Z')
            return ((char)vk).ToString();

        if (vk >= '0' && vk <= '9')
            return ((char)vk).ToString();

        if (vk >= 0x70 && vk <= 0x87)
            return $"F{vk - 0x70 + 1}";

        return vk switch
        {
            0x2C => "PrintScreen",
            0x20 => "Space",
            0x1B => "Esc",
            0x09 => "Tab",
            0x0D => "Enter",
            0x24 => "Home",
            0x23 => "End",
            0x2D => "Insert",
            0x2E => "Delete",
            0x25 => "Left",
            0x26 => "Up",
            0x27 => "Right",
            0x28 => "Down",
            _ => $"VK_{vk:X2}"
        };
    }
}

public sealed class AppSettings
{
    public int JpegQuality { get; set; } = 90;

    public string DefaultSaveFolder { get; set; } =
        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);

    public AppHotkey Hotkey { get; set; } = new();

    public CaptureMode DefaultCaptureMode { get; set; } = CaptureMode.Rectangle;

    public SaveBehavior SaveBehavior { get; set; } = SaveBehavior.AutoSaveToDefaultFolder;

    public int? FloatingWindowX { get; set; }

    public int? FloatingWindowY { get; set; }

    public bool StartMainWindowVisible { get; set; } = true;
}
```

**`Interop/NativeMethods.cs`**

```csharp
using System.Runtime.InteropServices;

namespace WinUIShot.Interop;

internal static class NativeMethods
{
    public delegate IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    public const int WM_HOTKEY = 0x0312;

    public const int GWL_STYLE = -16;
    public const int GWL_EXSTYLE = -20;
    public const int GWLP_WNDPROC = -4;

    public const long WS_CAPTION = 0x00C00000L;
    public const long WS_THICKFRAME = 0x00040000L;
    public const long WS_MINIMIZEBOX = 0x00020000L;
    public const long WS_MAXIMIZEBOX = 0x00010000L;
    public const long WS_SYSMENU = 0x00080000L;
    public const long WS_EX_TOOLWINDOW = 0x00000080L;
    public const long WS_EX_APPWINDOW = 0x00040000L;

    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_FRAMECHANGED = 0x0020;

    public const int SM_XVIRTUALSCREEN = 76;
    public const int SM_YVIRTUALSCREEN = 77;
    public const int SM_CXVIRTUALSCREEN = 78;
    public const int SM_CYVIRTUALSCREEN = 79;

    public const uint MONITOR_DEFAULTTONULL = 0x00000000;
    public const uint MONITOR_DEFAULTTOPRIMARY = 0x00000001;
    public const uint MONITOR_DEFAULTTONEAREST = 0x00000002;

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;

        public POINT(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    public struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(
        IntPtr hWnd,
        int id,
        uint fsModifiers,
        uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UnregisterHotKey(
        IntPtr hWnd,
        int id);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    public static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll")]
    public static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int X,
        int Y,
        int cx,
        int cy,
        uint uFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr CallWindowProc(
        IntPtr lpPrevWndFunc,
        IntPtr hWnd,
        uint msg,
        IntPtr wParam,
        IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    public static IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex)
    {
        return IntPtr.Size == 8
            ? GetWindowLongPtr64(hWnd, nIndex)
            : new IntPtr(GetWindowLong32(hWnd, nIndex));
    }

    public static IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
    {
        return IntPtr.Size == 8
            ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong)
            : new IntPtr(SetWindowLong32(hWnd, nIndex, dwNewLong.ToInt32()));
    }
}
```

**`Services/SettingsService.cs`**

```csharp
using System.Text.Json;
using WinUIShot.Models;

namespace WinUIShot.Services;

public sealed class SettingsService
{
    private readonly string _settingsDirectory;
    private readonly string _settingsFilePath;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true
    };

    public AppSettings Settings { get; private set; }

    public SettingsService()
    {
        _settingsDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinUIShot");

        _settingsFilePath = Path.Combine(_settingsDirectory, "settings.json");

        Directory.CreateDirectory(_settingsDirectory);

        Settings = Load();
        Normalize();
        Save();
    }

    private AppSettings Load()
    {
        try
        {
            if (!File.Exists(_settingsFilePath))
                return new AppSettings();

            var json = File.ReadAllText(_settingsFilePath);
            return JsonSerializer.Deserialize<AppSettings>(json, _jsonOptions) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save()
    {
        Normalize();
        var json = JsonSerializer.Serialize(Settings, _jsonOptions);
        File.WriteAllText(_settingsFilePath, json);
    }

    private void Normalize()
    {
        Settings.JpegQuality = Math.Clamp(Settings.JpegQuality, 0, 100);

        if (string.IsNullOrWhiteSpace(Settings.DefaultSaveFolder))
        {
            Settings.DefaultSaveFolder =
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        }

        if (!Directory.Exists(Settings.DefaultSaveFolder))
        {
            Directory.CreateDirectory(Settings.DefaultSaveFolder);
        }
    }
}
```

**`Services/ClipboardService.cs`**

```csharp
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Streams;

namespace WinUIShot.Services;

public sealed class ClipboardService
{
    public async Task CopyJpegAsync(byte[] jpegBytes)
    {
        var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(jpegBytes.AsBuffer());
        stream.Seek(0);

        var package = new DataPackage
        {
            RequestedOperation = DataPackageOperation.Copy
        };

        package.SetBitmap(RandomAccessStreamReference.CreateFromStream(stream));
        Clipboard.SetContent(package);
        Clipboard.Flush();
    }
}
```

**`Services/ScreenshotService.cs`**

```csharp
using Drawing = System.Drawing;
using DrawingImaging = System.Drawing.Imaging;
using WinUIShot.Interop;

namespace WinUIShot.Services;

public sealed class CapturedScreen : IDisposable
{
    public Drawing.Bitmap Bitmap { get; }
    public Drawing.Rectangle VirtualBounds { get; }

    public CapturedScreen(Drawing.Bitmap bitmap, Drawing.Rectangle virtualBounds)
    {
        Bitmap = bitmap;
        VirtualBounds = virtualBounds;
    }

    public void Dispose()
    {
        Bitmap.Dispose();
    }
}

public sealed class ScreenshotService
{
    public CapturedScreen CaptureVirtualScreen()
    {
        int x = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
        int y = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
        int width = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
        int height = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);

        var bitmap = new Drawing.Bitmap(width, height, DrawingImaging.PixelFormat.Format32bppArgb);

        using (var g = Drawing.Graphics.FromImage(bitmap))
        {
            g.CopyFromScreen(
                x,
                y,
                0,
                0,
                new Drawing.Size(width, height),
                Drawing.CopyPixelOperation.SourceCopy | Drawing.CopyPixelOperation.CaptureBlt);
        }

        return new CapturedScreen(bitmap, new Drawing.Rectangle(x, y, width, height));
    }

    public Drawing.Bitmap Crop(CapturedScreen source, Drawing.Rectangle virtualSelection)
    {
        var localRect = virtualSelection;
        localRect.Offset(-source.VirtualBounds.X, -source.VirtualBounds.Y);

        localRect.Intersect(new Drawing.Rectangle(0, 0, source.Bitmap.Width, source.Bitmap.Height));

        var output = new Drawing.Bitmap(
            localRect.Width,
            localRect.Height,
            DrawingImaging.PixelFormat.Format24bppRgb);

        using (var g = Drawing.Graphics.FromImage(output))
        {
            g.DrawImage(
                source.Bitmap,
                new Drawing.Rectangle(0, 0, output.Width, output.Height),
                localRect,
                Drawing.GraphicsUnit.Pixel);
        }

        return output;
    }

    public byte[] EncodeJpeg(Drawing.Bitmap bitmap, int quality)
    {
        quality = Math.Clamp(quality, 0, 100);

        var codec = DrawingImaging.ImageCodecInfo
            .GetImageEncoders()
            .First(x => x.FormatID == DrawingImaging.ImageFormat.Jpeg.Guid);

        using var ms = new MemoryStream();
        var encoder = DrawingImaging.Encoder.Quality;
        using var encoderParam = new DrawingImaging.EncoderParameter(encoder, (long)quality);
        using var encoderParams = new DrawingImaging.EncoderParameters(1);
        encoderParams.Param[0] = encoderParam;

        bitmap.Save(ms, codec, encoderParams);
        return ms.ToArray();
    }

    public string BuildAutoSavePath(string folder)
    {
        Directory.CreateDirectory(folder);
        string fileName = $"Screenshot_{DateTime.Now:yyyyMMdd_HHmmss_fff}.jpg";
        return Path.Combine(folder, fileName);
    }

    public async Task SaveToPathAsync(string path, byte[] bytes)
    {
        string? folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(folder))
        {
            Directory.CreateDirectory(folder);
        }

        await File.WriteAllBytesAsync(path, bytes);
    }
}
```

**`Services/HotkeyService.cs`**

```csharp
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using WinUIShot.Interop;
using WinUIShot.Models;

namespace WinUIShot.Services;

public sealed class HotkeyService : IDisposable
{
    private const int HotkeyId = 0x1001;

    private readonly IntPtr _hwnd;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly Func<Task> _onHotkeyAsync;

    private NativeMethods.WndProc? _newWndProc;
    private IntPtr _oldWndProc = IntPtr.Zero;
    private bool _subclassed;
    private bool _registered;

    public HotkeyService(IntPtr hwnd, DispatcherQueue dispatcherQueue, Func<Task> onHotkeyAsync)
    {
        _hwnd = hwnd;
        _dispatcherQueue = dispatcherQueue;
        _onHotkeyAsync = onHotkeyAsync;

        SubclassWindow();
    }

    public bool TryRegister(AppHotkey hotkey, out string error)
    {
        error = string.Empty;

        Unregister();

        bool ok = NativeMethods.RegisterHotKey(
            _hwnd,
            HotkeyId,
            hotkey.ToNativeModifiers(includeNoRepeat: true),
            (uint)hotkey.VirtualKeyValue);

        if (!ok)
        {
            int win32Error = Marshal.GetLastWin32Error();
            error = $"热键注册失败。可能是与系统或其他应用冲突。Win32Error={win32Error}";
            return false;
        }

        _registered = true;
        return true;
    }

    public void Unregister()
    {
        if (_registered)
        {
            NativeMethods.UnregisterHotKey(_hwnd, HotkeyId);
            _registered = false;
        }
    }

    private void SubclassWindow()
    {
        if (_subclassed)
            return;

        _newWndProc = WndProc;
        IntPtr newWndProcPtr = Marshal.GetFunctionPointerForDelegate(_newWndProc);

        _oldWndProc = NativeMethods.SetWindowLongPtr(
            _hwnd,
            NativeMethods.GWLP_WNDPROC,
            newWndProcPtr);

        _subclassed = true;
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            _dispatcherQueue.TryEnqueue(() =>
            {
                _ = _onHotkeyAsync();
            });

            return IntPtr.Zero;
        }

        return NativeMethods.CallWindowProc(_oldWndProc, hWnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        Unregister();

        if (_subclassed && _oldWndProc != IntPtr.Zero)
        {
            NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWLP_WNDPROC, _oldWndProc);
            _subclassed = false;
        }

        _newWndProc = null;
    }
}
```

**`Forms/RegionSelectionForm.cs`**

```csharp
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace WinUIShot.Forms;

public sealed class RegionSelectionForm : Forms.Form
{
    private enum DragMode
    {
        None,
        Creating,
        Move,
        ResizeLeft,
        ResizeTop,
        ResizeRight,
        ResizeBottom,
        ResizeTopLeft,
        ResizeTopRight,
        ResizeBottomLeft,
        ResizeBottomRight
    }

    private readonly Drawing.Bitmap _backgroundBitmap;
    private readonly Drawing.Rectangle _virtualBounds;

    private Drawing.Rectangle _selection;
    private Drawing.Point _dragStartPoint;
    private Drawing.Rectangle _selectionAtDragStart;
    private DragMode _dragMode = DragMode.None;
    private const int Grip = 6;

    public Drawing.Rectangle SelectedVirtualBounds =>
        new(_selection.X + _virtualBounds.X, _selection.Y + _virtualBounds.Y, _selection.Width, _selection.Height);

    public RegionSelectionForm(Drawing.Bitmap backgroundBitmap, Drawing.Rectangle virtualBounds)
    {
        _backgroundBitmap = backgroundBitmap;
        _virtualBounds = virtualBounds;

        FormBorderStyle = Forms.FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = Forms.FormStartPosition.Manual;
        Bounds = virtualBounds;
        DoubleBuffered = true;
        KeyPreview = true;
        Cursor = Forms.Cursors.Cross;

        SetStyle(
            Forms.ControlStyles.AllPaintingInWmPaint |
            Forms.ControlStyles.OptimizedDoubleBuffer |
            Forms.ControlStyles.UserPaint, true);

        MouseDown += OnMouseDownInternal;
        MouseMove += OnMouseMoveInternal;
        MouseUp += OnMouseUpInternal;
        MouseDoubleClick += OnMouseDoubleClickInternal;
        KeyDown += OnKeyDownInternal;
    }

    protected override void OnPaint(Forms.PaintEventArgs e)
    {
        base.OnPaint(e);

        e.Graphics.DrawImage(_backgroundBitmap, 0, 0, _backgroundBitmap.Width, _backgroundBitmap.Height);

        using var dimBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(110, 0, 0, 0));
        e.Graphics.FillRectangle(dimBrush, ClientRectangle);

        if (_selection.Width > 0 && _selection.Height > 0)
        {
            e.Graphics.DrawImage(_backgroundBitmap, _selection, _selection, Drawing.GraphicsUnit.Pixel);

            using var borderPen = new Drawing.Pen(Drawing.Color.DeepSkyBlue, 2);
            e.Graphics.DrawRectangle(borderPen, _selection);

            using var gripBrush = new Drawing.SolidBrush(Drawing.Color.White);
            foreach (var gripRect in GetGripRects(_selection))
            {
                e.Graphics.FillRectangle(gripBrush, gripRect);
                e.Graphics.DrawRectangle(Drawing.Pens.DeepSkyBlue, gripRect);
            }

            string info = $"{_selection.Width} × {_selection.Height}";
            using var font = new Drawing.Font("Segoe UI", 10, Drawing.FontStyle.Bold);
            var size = e.Graphics.MeasureString(info, font);
            var labelRect = new Drawing.Rectangle(
                _selection.Left,
                Math.Max(0, _selection.Top - (int)size.Height - 8),
                (int)size.Width + 12,
                (int)size.Height + 4);

            using var labelBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(210, 0, 0, 0));
            e.Graphics.FillRectangle(labelBrush, labelRect);
            e.Graphics.DrawString(info, font, Drawing.Brushes.White, labelRect.Left + 6, labelRect.Top + 2);
        }

        using var hintFont = new Drawing.Font("Segoe UI", 10);
        using var hintBrush = new Drawing.SolidBrush(Drawing.Color.White);
        string hint = "拖动框选；框选后可拖动边缘/角点调整；Enter 确认；Esc 或右键取消";
        e.Graphics.DrawString(hint, hintFont, hintBrush, 16, 16);
    }

    private void OnMouseDownInternal(object? sender, Forms.MouseEventArgs e)
    {
        if (e.Button == Forms.MouseButtons.Right)
        {
            DialogResult = Forms.DialogResult.Cancel;
            Close();
            return;
        }

        if (e.Button != Forms.MouseButtons.Left)
            return;

        _dragStartPoint = e.Location;
        _selectionAtDragStart = _selection;

        if (_selection.Width <= 0 || _selection.Height <= 0)
        {
            _dragMode = DragMode.Creating;
            _selection = new Drawing.Rectangle(e.X, e.Y, 0, 0);
        }
        else
        {
            _dragMode = HitTestDragMode(e.Location);

            if (_dragMode == DragMode.None)
            {
                _dragMode = DragMode.Creating;
                _selection = new Drawing.Rectangle(e.X, e.Y, 0, 0);
            }
        }

        Capture = true;
        Invalidate();
    }

    private void OnMouseMoveInternal(object? sender, Forms.MouseEventArgs e)
    {
        if (_dragMode == DragMode.None)
        {
            Cursor = CursorForDragMode(HitTestDragMode(e.Location));
            return;
        }

        var current = e.Location;
        int dx = current.X - _dragStartPoint.X;
        int dy = current.Y - _dragStartPoint.Y;

        switch (_dragMode)
        {
            case DragMode.Creating:
                _selection = NormalizeRect(_dragStartPoint, current);
                break;

            case DragMode.Move:
                _selection = new Drawing.Rectangle(
                    _selectionAtDragStart.X + dx,
                    _selectionAtDragStart.Y + dy,
                    _selectionAtDragStart.Width,
                    _selectionAtDragStart.Height);
                break;

            case DragMode.ResizeLeft:
                _selection = NormalizeRect(
                    new Drawing.Point(_selectionAtDragStart.Right, _selectionAtDragStart.Top),
                    new Drawing.Point(_selectionAtDragStart.Left + dx, _selectionAtDragStart.Bottom));
                break;

            case DragMode.ResizeRight:
                _selection = NormalizeRect(
                    new Drawing.Point(_selectionAtDragStart.Left, _selectionAtDragStart.Top),
                    new Drawing.Point(_selectionAtDragStart.Right + dx, _selectionAtDragStart.Bottom));
                break;

            case DragMode.ResizeTop:
                _selection = NormalizeRect(
                    new Drawing.Point(_selectionAtDragStart.Left, _selectionAtDragStart.Bottom),
                    new Drawing.Point(_selectionAtDragStart.Right, _selectionAtDragStart.Top + dy));
                break;

            case DragMode.ResizeBottom:
                _selection = NormalizeRect(
                    new Drawing.Point(_selectionAtDragStart.Left, _selectionAtDragStart.Top),
                    new Drawing.Point(_selectionAtDragStart.Right, _selectionAtDragStart.Bottom + dy));
                break;

            case DragMode.ResizeTopLeft:
                _selection = NormalizeRect(
                    new Drawing.Point(_selectionAtDragStart.Right, _selectionAtDragStart.Bottom),
                    new Drawing.Point(_selectionAtDragStart.Left + dx, _selectionAtDragStart.Top + dy));
                break;

            case DragMode.ResizeTopRight:
                _selection = NormalizeRect(
                    new Drawing.Point(_selectionAtDragStart.Left, _selectionAtDragStart.Bottom),
                    new Drawing.Point(_selectionAtDragStart.Right + dx, _selectionAtDragStart.Top + dy));
                break;

            case DragMode.ResizeBottomLeft:
                _selection = NormalizeRect(
                    new Drawing.Point(_selectionAtDragStart.Right, _selectionAtDragStart.Top),
                    new Drawing.Point(_selectionAtDragStart.Left + dx, _selectionAtDragStart.Bottom + dy));
                break;

            case DragMode.ResizeBottomRight:
                _selection = NormalizeRect(
                    new Drawing.Point(_selectionAtDragStart.Left, _selectionAtDragStart.Top),
                    new Drawing.Point(_selectionAtDragStart.Right + dx, _selectionAtDragStart.Bottom + dy));
                break;
        }

        _selection = ClampToClient(_selection);
        Invalidate();
    }

    private void OnMouseUpInternal(object? sender, Forms.MouseEventArgs e)
    {
        _dragMode = DragMode.None;
        Capture = false;
        Cursor = CursorForDragMode(HitTestDragMode(e.Location));
        Invalidate();
    }

    private void OnMouseDoubleClickInternal(object? sender, Forms.MouseEventArgs e)
    {
        if (_selection.Width > 1 && _selection.Height > 1 && _selection.Contains(e.Location))
        {
            DialogResult = Forms.DialogResult.OK;
            Close();
        }
    }

    private void OnKeyDownInternal(object? sender, Forms.KeyEventArgs e)
    {
        if (e.KeyCode == Forms.Keys.Escape)
        {
            DialogResult = Forms.DialogResult.Cancel;
            Close();
            return;
        }

        if (e.KeyCode == Forms.Keys.Enter && _selection.Width > 1 && _selection.Height > 1)
        {
            DialogResult = Forms.DialogResult.OK;
            Close();
        }
    }

    private DragMode HitTestDragMode(Drawing.Point p)
    {
        if (_selection.Width <= 0 || _selection.Height <= 0)
            return DragMode.None;

        var grips = GetGripRects(_selection).ToArray();

        if (grips[0].Contains(p)) return DragMode.ResizeTopLeft;
        if (grips[1].Contains(p)) return DragMode.ResizeTop;
        if (grips[2].Contains(p)) return DragMode.ResizeTopRight;
        if (grips[3].Contains(p)) return DragMode.ResizeLeft;
        if (grips[4].Contains(p)) return DragMode.ResizeRight;
        if (grips[5].Contains(p)) return DragMode.ResizeBottomLeft;
        if (grips[6].Contains(p)) return DragMode.ResizeBottom;
        if (grips[7].Contains(p)) return DragMode.ResizeBottomRight;

        var leftRect = new Drawing.Rectangle(_selection.Left - Grip, _selection.Top + Grip, Grip * 2, _selection.Height - Grip * 2);
        var rightRect = new Drawing.Rectangle(_selection.Right - Grip, _selection.Top + Grip, Grip * 2, _selection.Height - Grip * 2);
        var topRect = new Drawing.Rectangle(_selection.Left + Grip, _selection.Top - Grip, _selection.Width - Grip * 2, Grip * 2);
        var bottomRect = new Drawing.Rectangle(_selection.Left + Grip, _selection.Bottom - Grip, _selection.Width - Grip * 2, Grip * 2);

        if (leftRect.Contains(p)) return DragMode.ResizeLeft;
        if (rightRect.Contains(p)) return DragMode.ResizeRight;
        if (topRect.Contains(p)) return DragMode.ResizeTop;
        if (bottomRect.Contains(p)) return DragMode.ResizeBottom;

        return _selection.Contains(p) ? DragMode.Move : DragMode.None;
    }

    private static IEnumerable<Drawing.Rectangle> GetGripRects(Drawing.Rectangle r)
    {
        yield return new Drawing.Rectangle(r.Left - Grip, r.Top - Grip, Grip * 2, Grip * 2);
        yield return new Drawing.Rectangle(r.Left + r.Width / 2 - Grip, r.Top - Grip, Grip * 2, Grip * 2);
        yield return new Drawing.Rectangle(r.Right - Grip, r.Top - Grip, Grip * 2, Grip * 2);
        yield return new Drawing.Rectangle(r.Left - Grip, r.Top + r.Height / 2 - Grip, Grip * 2, Grip * 2);
        yield return new Drawing.Rectangle(r.Right - Grip, r.Top + r.Height / 2 - Grip, Grip * 2, Grip * 2);
        yield return new Drawing.Rectangle(r.Left - Grip, r.Bottom - Grip, Grip * 2, Grip * 2);
        yield return new Drawing.Rectangle(r.Left + r.Width / 2 - Grip, r.Bottom - Grip, Grip * 2, Grip * 2);
        yield return new Drawing.Rectangle(r.Right - Grip, r.Bottom - Grip, Grip * 2, Grip * 2);
    }

    private static Forms.Cursor CursorForDragMode(DragMode mode)
    {
        return mode switch
        {
            DragMode.Move => Forms.Cursors.SizeAll,
            DragMode.ResizeLeft or DragMode.ResizeRight => Forms.Cursors.SizeWE,
            DragMode.ResizeTop or DragMode.ResizeBottom => Forms.Cursors.SizeNS,
            DragMode.ResizeTopLeft or DragMode.ResizeBottomRight => Forms.Cursors.SizeNWSE,
            DragMode.ResizeTopRight or DragMode.ResizeBottomLeft => Forms.Cursors.SizeNESW,
            _ => Forms.Cursors.Cross
        };
    }

    private Drawing.Rectangle ClampToClient(Drawing.Rectangle rect)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
            return rect;

        int x = Math.Clamp(rect.X, 0, Math.Max(0, ClientSize.Width - rect.Width));
        int y = Math.Clamp(rect.Y, 0, Math.Max(0, ClientSize.Height - rect.Height));
        int width = Math.Min(rect.Width, ClientSize.Width);
        int height = Math.Min(rect.Height, ClientSize.Height);

        return new Drawing.Rectangle(x, y, width, height);
    }

    private static Drawing.Rectangle NormalizeRect(Drawing.Point p1, Drawing.Point p2)
    {
        int x = Math.Min(p1.X, p2.X);
        int y = Math.Min(p1.Y, p2.Y);
        int width = Math.Abs(p1.X - p2.X);
        int height = Math.Abs(p1.Y - p2.Y);

        return new Drawing.Rectangle(x, y, width, height);
    }
}
```

**`FloatingToolWindow.xaml`**

```xml
<Window
    x:Class="WinUIShot.FloatingToolWindow"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:d="http://schemas.microsoft.com/expression/blend/2008"
    xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006"
    mc:Ignorable="d"
    Title="WinUIShot Floating">
    <Grid x:Name="RootGrid"
          Background="#0F000000"
          PointerPressed="RootGrid_PointerPressed"
          PointerMoved="RootGrid_PointerMoved"
          PointerReleased="RootGrid_PointerReleased">
        <Grid.RowDefinitions>
            <RowDefinition />
            <RowDefinition Height="Auto" />
        </Grid.RowDefinitions>

        <Border Margin="6"
                Padding="0"
                CornerRadius="18"
                Background="{ThemeResource AccentFillColorDefaultBrush}">
            <Button x:Name="CaptureButton"
                    Width="64"
                    Height="64"
                    Background="Transparent"
                    BorderThickness="0"
                    Click="CaptureButton_Click">
                <Button.Flyout>
                    <MenuFlyout>
                        <MenuFlyoutItem Text="立即截图" Click="CaptureMenuItem_Click" />
                        <MenuFlyoutItem Text="打开设置" Click="OpenSettingsMenuItem_Click" />
                        <MenuFlyoutSeparator />
                        <MenuFlyoutItem Text="退出" Click="ExitMenuItem_Click" />
                    </MenuFlyout>
                </Button.Flyout>
                <StackPanel Orientation="Vertical" HorizontalAlignment="Center" VerticalAlignment="Center">
                    <FontIcon Glyph="&#xE722;" FontSize="22" HorizontalAlignment="Center" />
                    <TextBlock Text="截图" FontSize="12" HorizontalAlignment="Center" />
                </StackPanel>
            </Button>
        </Border>

        <Border x:Name="StatusBorder"
                Grid.Row="1"
                Margin="8,0,8,8"
                Padding="8,4"
                CornerRadius="8"
                Background="#CC111111"
                Visibility="Collapsed">
            <TextBlock x:Name="StatusText"
                       FontSize="12"
                       Foreground="White"
                       TextWrapping="WrapWholeWords" />
        </Border>
    </Grid>
</Window>
```

**`FloatingToolWindow.xaml.cs`**

```csharp
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Windows.Graphics;
using WinRT.Interop;
using WinUIShot.Interop;

namespace WinUIShot;

public sealed partial class FloatingToolWindow : Window
{
    private IntPtr _hwnd;
    private AppWindow? _appWindow;

    private bool _dragging;
    private NativeMethods.POINT _dragStartCursor;
    private PointInt32 _dragStartWindowPosition;
    private int _statusToken;

    public FloatingToolWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
    }

    public void InitializeAfterActivation()
    {
        _hwnd = WindowNative.GetWindowHandle(this);
        _appWindow = AppWindow.GetFromWindowId(Microsoft.UI.Win32Interop.GetWindowIdFromWindow(_hwnd));

        if (_appWindow?.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsAlwaysOnTop = true;
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
        }

        MakeWindowBorderlessToolWindow();

        var settings = App.SettingsService.Settings;
        int x = settings.FloatingWindowX ?? (NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN) +
                                             NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN) - 92);
        int y = settings.FloatingWindowY ?? (NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN) + 120);

        _appWindow?.MoveAndResize(new RectInt32(x, y, 82, 104));
    }

    public void HideTemporarily()
    {
        _appWindow?.Hide();
    }

    public void ShowTemporarily()
    {
        _appWindow?.Show();
    }

    public async void ShowTransientStatus(string message)
    {
        StatusText.Text = message;
        StatusBorder.Visibility = Visibility.Visible;

        int token = ++_statusToken;
        await Task.Delay(1500);

        if (token == _statusToken)
        {
            StatusBorder.Visibility = Visibility.Collapsed;
        }
    }

    private void MakeWindowBorderlessToolWindow()
    {
        IntPtr stylePtr = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_STYLE);
        long style = stylePtr.ToInt64();

        style &= ~NativeMethods.WS_CAPTION;
        style &= ~NativeMethods.WS_THICKFRAME;
        style &= ~NativeMethods.WS_MINIMIZEBOX;
        style &= ~NativeMethods.WS_MAXIMIZEBOX;
        style &= ~NativeMethods.WS_SYSMENU;

        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_STYLE, new IntPtr(style));

        IntPtr exStylePtr = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE);
        long exStyle = exStylePtr.ToInt64();

        exStyle |= NativeMethods.WS_EX_TOOLWINDOW;
        exStyle &= ~NativeMethods.WS_EX_APPWINDOW;

        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle));

        NativeMethods.SetWindowPos(
            _hwnd,
            IntPtr.Zero,
            0,
            0,
            0,
            0,
            NativeMethods.SWP_NOMOVE |
            NativeMethods.SWP_NOSIZE |
            NativeMethods.SWP_NOZORDER |
            NativeMethods.SWP_NOACTIVATE |
            NativeMethods.SWP_FRAMECHANGED);
    }

    private async void CaptureButton_Click(object sender, RoutedEventArgs e)
    {
        await App.MainWindowInstance.TriggerCaptureAsync(null);
    }

    private async void CaptureMenuItem_Click(object sender, RoutedEventArgs e)
    {
        await App.MainWindowInstance.TriggerCaptureAsync(null);
    }

    private void OpenSettingsMenuItem_Click(object sender, RoutedEventArgs e)
    {
        App.MainWindowInstance.Activate();
    }

    private void ExitMenuItem_Click(object sender, RoutedEventArgs e)
    {
        App.MainWindowInstance.SafeShutdown();
    }

    private void RootGrid_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (_appWindow is null)
            return;

        _dragging = true;
        NativeMethods.GetCursorPos(out _dragStartCursor);
        _dragStartWindowPosition = _appWindow.Position;
        RootGrid.CapturePointer(e.Pointer);
    }

    private void RootGrid_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging || _appWindow is null)
            return;

        NativeMethods.GetCursorPos(out var current);
        int dx = current.X - _dragStartCursor.X;
        int dy = current.Y - _dragStartCursor.Y;

        _appWindow.Move(new PointInt32(
            _dragStartWindowPosition.X + dx,
            _dragStartWindowPosition.Y + dy));
    }

    private void RootGrid_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging || _appWindow is null)
            return;

        _dragging = false;
        RootGrid.ReleasePointerCapture(e.Pointer);

        DockToNearestEdge();
    }

    private void DockToNearestEdge()
    {
        if (_appWindow is null)
            return;

        var currentPos = _appWindow.Position;
        var pt = new NativeMethods.POINT(currentPos.X, currentPos.Y);
        IntPtr monitor = NativeMethods.MonitorFromPoint(pt, NativeMethods.MONITOR_DEFAULTTONEAREST);

        var info = new NativeMethods.MONITORINFO
        {
            cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MONITORINFO>()
        };

        if (!NativeMethods.GetMonitorInfo(monitor, ref info))
            return;

        int width = _appWindow.Size.Width;
        int height = _appWindow.Size.Height;

        int left = info.rcWork.Left;
        int top = info.rcWork.Top;
        int right = info.rcWork.Right;
        int bottom = info.rcWork.Bottom;

        int distLeft = Math.Abs(currentPos.X - left);
        int distRight = Math.Abs((right - width) - currentPos.X);
        int distTop = Math.Abs(currentPos.Y - top);
        int distBottom = Math.Abs((bottom - height) - currentPos.Y);

        int min = new[] { distLeft, distRight, distTop, distBottom }.Min();

        int newX = currentPos.X;
        int newY = currentPos.Y;

        if (min == distLeft) newX = left;
        else if (min == distRight) newX = right - width;
        else if (min == distTop) newY = top;
        else newY = bottom - height;

        newX = Math.Clamp(newX, left, right - width);
        newY = Math.Clamp(newY, top, bottom - height);

        _appWindow.Move(new PointInt32(newX, newY));

        App.SettingsService.Settings.FloatingWindowX = newX;
        App.SettingsService.Settings.FloatingWindowY = newY;
        App.SettingsService.Save();
    }
}
```

**`MainWindow.xaml`**

```xml
<Window
    x:Class="WinUIShot.MainWindow"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:d="http://schemas.microsoft.com/expression/blend/2008"
    xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006"
    mc:Ignorable="d"
    Title="WinUIShot">
    <Grid x:Name="RootGrid" Padding="20">
        <ScrollViewer>
            <StackPanel Spacing="16">
                <TextBlock Text="WinUI 3 截图工具设置"
                           FontSize="28"
                           FontWeight="SemiBold" />

                <InfoBar x:Name="StatusInfoBar"
                         IsClosable="True"
                         IsOpen="False" />

                <Border Padding="16" CornerRadius="12" BorderThickness="1">
                    <StackPanel Spacing="12">
                        <TextBlock Text="截图设置" FontSize="20" FontWeight="SemiBold" />

                        <TextBlock Text="默认截图模式" />
                        <ComboBox x:Name="DefaultModeComboBox">
                            <ComboBoxItem Content="矩形截图" Tag="Rectangle" />
                            <ComboBoxItem Content="全屏截图" Tag="FullScreen" />
                        </ComboBox>

                        <TextBlock Text="JPG 质量（0-100）" />
                        <NumberBox x:Name="QualityNumberBox"
                                   Minimum="0"
                                   Maximum="100"
                                   SmallChange="1"
                                   SpinButtonPlacementMode="Inline" />

                        <TextBlock Text="保存策略" />
                        <ComboBox x:Name="SaveBehaviorComboBox">
                            <ComboBoxItem Content="仅复制到剪贴板" Tag="ClipboardOnly" />
                            <ComboBoxItem Content="截图后直接保存到默认目录" Tag="AutoSaveToDefaultFolder" />
                            <ComboBoxItem Content="每次截图都弹出另存为" Tag="AskEveryTime" />
                        </ComboBox>

                        <TextBlock Text="默认保存位置" />
                        <Grid ColumnSpacing="8">
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width="*" />
                                <ColumnDefinition Width="Auto" />
                            </Grid.ColumnDefinitions>
                            <TextBox x:Name="SaveFolderTextBox" IsReadOnly="True" />
                            <Button Grid.Column="1" Content="选择目录" Click="ChooseFolderButton_Click" />
                        </Grid>

                        <TextBlock Text="全局热键（示例：Ctrl+Shift+S）" />
                        <Grid ColumnSpacing="8">
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width="*" />
                                <ColumnDefinition Width="Auto" />
                            </Grid.ColumnDefinitions>
                            <TextBox x:Name="HotkeyTextBox" PlaceholderText="Ctrl+Shift+S" />
                            <Button Grid.Column="1" Content="应用设置" Click="ApplySettingsButton_Click" />
                        </Grid>
                    </StackPanel>
                </Border>

                <Border Padding="16" CornerRadius="12" BorderThickness="1">
                    <StackPanel Spacing="12">
                        <TextBlock Text="手动测试"
                                   FontSize="20"
                                   FontWeight="SemiBold" />
                        <StackPanel Orientation="Horizontal" Spacing="8">
                            <Button Content="立即矩形截图" Click="RectangleCaptureButton_Click" />
                            <Button Content="立即全屏截图" Click="FullCaptureButton_Click" />
                        </StackPanel>
                    </StackPanel>
                </Border>

                <TextBlock TextWrapping="WrapWholeWords"
                           Text="说明：悬浮按钮为独立工具窗口，支持拖动与停靠。截图后默认会复制到系统剪贴板；保存行为取决于上面的保存策略。" />
            </StackPanel>
        </ScrollViewer>
    </Grid>
</Window>
```

**`MainWindow.xaml.cs`**

```csharp
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;
using WinUIShot.Forms;
using WinUIShot.Models;
using WinUIShot.Services;

namespace WinUIShot;

public sealed partial class MainWindow : Window
{
    private readonly ScreenshotService _screenshotService = new();
    private readonly ClipboardService _clipboardService = new();

    private HotkeyService? _hotkeyService;
    private IntPtr _hwnd;
    private bool _initialized;
    private bool _isCapturing;
    private FloatingToolWindow? _floatingWindow;

    public MainWindow()
    {
        InitializeComponent();
        Closed += MainWindow_Closed;
        LoadSettingsToUi();
    }

    public void InitializeAfterActivation()
    {
        if (_initialized)
            return;

        _initialized = true;
        _hwnd = WindowNative.GetWindowHandle(this);

        var appWindow = AppWindow.GetFromWindowId(Microsoft.UI.Win32Interop.GetWindowIdFromWindow(_hwnd));
        appWindow?.Resize(new Windows.Graphics.SizeInt32(900, 760));

        _hotkeyService = new HotkeyService(_hwnd, DispatcherQueue, OnHotkeyTriggeredAsync);

        var settings = App.SettingsService.Settings;
        if (_hotkeyService.TryRegister(settings.Hotkey, out string error))
        {
            ShowStatus($"热键已注册：{settings.Hotkey}", false);
        }
        else
        {
            ShowStatus(error, true);
        }
    }

    public void AttachFloatingWindow(FloatingToolWindow floatingToolWindow)
    {
        _floatingWindow = floatingToolWindow;
    }

    public async Task TriggerCaptureAsync(CaptureMode? forcedMode)
    {
        if (_isCapturing)
            return;

        _isCapturing = true;

        try
        {
            var settings = App.SettingsService.Settings;
            var mode = forcedMode ?? settings.DefaultCaptureMode;

            _floatingWindow?.HideTemporarily();
            await Task.Delay(120);

            using var captured = _screenshotService.CaptureVirtualScreen();
            using var finalBitmap = await BuildFinalBitmapAsync(mode, captured);

            if (finalBitmap is null)
            {
                ShowStatus("已取消截图。", false);
                return;
            }

            byte[] jpegBytes = _screenshotService.EncodeJpeg(finalBitmap, settings.JpegQuality);

            await _clipboardService.CopyJpegAsync(jpegBytes);

            string? savedPath = settings.SaveBehavior switch
            {
                SaveBehavior.ClipboardOnly => null,
                SaveBehavior.AutoSaveToDefaultFolder => await AutoSaveAsync(jpegBytes, settings.DefaultSaveFolder),
                SaveBehavior.AskEveryTime => await AskSaveAsync(jpegBytes),
                _ => null
            };

            if (string.IsNullOrWhiteSpace(savedPath))
            {
                ShowStatus("截图已复制到系统剪贴板。", false);
                _floatingWindow?.ShowTransientStatus("已复制");
            }
            else
            {
                ShowStatus($"截图已复制，并保存到：{savedPath}", false);
                _floatingWindow?.ShowTransientStatus("已复制并保存");
            }
        }
        catch (Exception ex)
        {
            ShowStatus("截图失败：" + ex.Message, true);
            _floatingWindow?.ShowTransientStatus("截图失败");
        }
        finally
        {
            _floatingWindow?.ShowTemporarily();
            _isCapturing = false;
        }
    }

    public void SafeShutdown()
    {
        try
        {
            _hotkeyService?.Dispose();
        }
        catch
        {
            // ignore
        }

        Application.Current.Exit();
    }

    private async Task<global::System.Drawing.Bitmap?> BuildFinalBitmapAsync(CaptureMode mode, CapturedScreen captured)
    {
        if (mode == CaptureMode.FullScreen)
        {
            return (global::System.Drawing.Bitmap)captured.Bitmap.Clone();
        }

        using var selector = new RegionSelectionForm(captured.Bitmap, captured.VirtualBounds);
        var result = selector.ShowDialog();

        if (result != System.Windows.Forms.DialogResult.OK)
            return null;

        var selection = selector.SelectedVirtualBounds;
        if (selection.Width <= 1 || selection.Height <= 1)
            return null;

        return _screenshotService.Crop(captured, selection);
    }

    private async Task<string?> AutoSaveAsync(byte[] bytes, string folder)
    {
        string path = _screenshotService.BuildAutoSavePath(folder);
        await _screenshotService.SaveToPathAsync(path, bytes);
        return path;
    }

    private async Task<string?> AskSaveAsync(byte[] bytes)
    {
        var picker = new FileSavePicker();
        InitializeWithWindow.Initialize(picker, _hwnd);

        picker.SuggestedStartLocation = PickerLocationId.PicturesLibrary;
        picker.SuggestedFileName = $"Screenshot_{DateTime.Now:yyyyMMdd_HHmmss}";
        picker.FileTypeChoices.Add("JPEG image", new List<string> { ".jpg" });

        StorageFile? file = await picker.PickSaveFileAsync();
        if (file is null)
            return null;

        await FileIO.WriteBytesAsync(file, bytes);
        return file.Path;
    }

    private void LoadSettingsToUi()
    {
        var settings = App.SettingsService.Settings;

        SelectComboItemByTag(DefaultModeComboBox, settings.DefaultCaptureMode.ToString());
        QualityNumberBox.Value = settings.JpegQuality;
        SaveFolderTextBox.Text = settings.DefaultSaveFolder;
        HotkeyTextBox.Text = settings.Hotkey.ToString();
        SelectComboItemByTag(SaveBehaviorComboBox, settings.SaveBehavior.ToString());
    }

    private bool ReadSettingsFromUi(out AppSettings updated, out string error)
    {
        error = string.Empty;
        updated = App.SettingsService.Settings;

        if (!AppHotkey.TryParse(HotkeyTextBox.Text, out var hotkey, out error))
            return false;

        updated.JpegQuality = (int)Math.Clamp(QualityNumberBox.Value, 0, 100);
        updated.Hotkey = hotkey;
        updated.DefaultSaveFolder = SaveFolderTextBox.Text;
        updated.DefaultCaptureMode = Enum.Parse<CaptureMode>(GetSelectedTag(DefaultModeComboBox));
        updated.SaveBehavior = Enum.Parse<SaveBehavior>(GetSelectedTag(SaveBehaviorComboBox));
        return true;
    }

    private async Task OnHotkeyTriggeredAsync()
    {
        await TriggerCaptureAsync(null);
    }

    private async void ChooseFolderButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FolderPicker();
            InitializeWithWindow.Initialize(picker, _hwnd);
            picker.FileTypeFilter.Add("*");

            StorageFolder? folder = await picker.PickSingleFolderAsync();
            if (folder is null)
                return;

            SaveFolderTextBox.Text = folder.Path;

            App.SettingsService.Settings.DefaultSaveFolder = folder.Path;
            App.SettingsService.Save();

            ShowStatus("默认保存目录已更新。", false);
        }
        catch (Exception ex)
        {
            ShowStatus("选择目录失败：" + ex.Message, true);
        }
    }

    private void ApplySettingsButton_Click(object sender, RoutedEventArgs e)
    {
        if (!ReadSettingsFromUi(out var updated, out string error))
        {
            ShowStatus(error, true);
            return;
        }

        App.SettingsService.Save();

        if (_hotkeyService is not null)
        {
            if (_hotkeyService.TryRegister(updated.Hotkey, out string registerError))
            {
                ShowStatus($"设置已保存，热键已更新为：{updated.Hotkey}", false);
            }
            else
            {
                ShowStatus(registerError, true);
            }
        }
        else
        {
            ShowStatus("设置已保存。", false);
        }
    }

    private async void RectangleCaptureButton_Click(object sender, RoutedEventArgs e)
    {
        await TriggerCaptureAsync(CaptureMode.Rectangle);
    }

    private async void FullCaptureButton_Click(object sender, RoutedEventArgs e)
    {
        await TriggerCaptureAsync(CaptureMode.FullScreen);
    }

    private void MainWindow_Closed(object sender, WindowEventArgs args)
    {
        _hotkeyService?.Dispose();
    }

    private void ShowStatus(string message, bool isError)
    {
        StatusInfoBar.IsOpen = true;
        StatusInfoBar.Message = message;
        StatusInfoBar.Severity = isError ? InfoBarSeverity.Error : InfoBarSeverity.Success;
    }

    private static void SelectComboItemByTag(ComboBox comboBox, string tag)
    {
        foreach (var item in comboBox.Items)
        {
            if (item is ComboBoxItem cbItem && string.Equals(cbItem.Tag?.ToString(), tag, StringComparison.Ordinal))
            {
                comboBox.SelectedItem = cbItem;
                return;
            }
        }
    }

    private static string GetSelectedTag(ComboBox comboBox)
    {
        if (comboBox.SelectedItem is ComboBoxItem item && item.Tag is not null)
            return item.Tag.ToString()!;

        throw new InvalidOperationException("未选择有效项。");
    }
}
```

**如何改为 .NET 6 或 .NET 8**

```xml
<!-- .NET 6 -->
<TargetFramework>net6.0-windows10.0.19041.0</TargetFramework>

<!-- .NET 8 -->
<TargetFramework>net8.0-windows10.0.19041.0</TargetFramework>
```

配套建议如下：如果升级到 `.NET 8`，其余代码几乎不需要改动；如果你同时升级到较新的 Windows App SDK，也可以视需要把 `Windows.Storage.Pickers` 替换成 `Microsoft.Windows.Storage.Pickers`，这样在 WinUI 3 中可减少 HWND 初始化样板，因为官方新文档已明确 1.8 之后提供了面向 WinUI 的新 picker API。citeturn14search3turn14search6turn14search17turn31search0

这套示例满足你要求的关键源码文件范围：`MainWindow`、悬浮按钮实现、截图服务、剪贴板处理、设置持久化、全局热键处理都已覆盖；同时也给出了工程结构、编译步骤、必要 NuGet 包与运行时说明。若后续你要把它进一步产品化，我建议优先继续做三件事：单显示器“当前屏全屏截图”、截图后图片预览/标注、以及带文件投递语义的 JPEG 剪贴板增强。这三项不是当前示例的前置条件，但会显著提升完整度。citeturn27view0turn7view2turn25view1