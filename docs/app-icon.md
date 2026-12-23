# 应用图标与平台导出

Typair 使用 **Light** 作为桌面窗口、Windows 托盘与 EXE、macOS 应用包、手机网页、Android、iOS 和 Browser 的图标来源。macOS 菜单栏单独使用从 Light 线条导出的透明模板，由系统适配明暗背景。Dark 仅保留为设计变体。

## 源稿与产物

[图标目录](./../Typair/Assets/Icons/README.md)保存两份 2048×2048 的 SVG，`viewBox="0 0 512 512"`，均为无圆角、满画幅的不透明方图。[Light](./../Typair/Assets/Icons/app-icon-light.svg) 用 `#F7F5EF` 底和 `#202125` 线条，[Dark](./../Typair/Assets/Icons/app-icon-dark.svg) 用 `#1B1C20` 底和 `#F3F0E8` 线条。常规平台图标从 Light 基准图导出，菜单栏模板直接取 Light SVG 的线条，只有预览板同时使用两版。

下表的图标尺寸为正方形边长，单位为像素。点击文件名可直接查看仓库中的产物或清单。

| 文件 | 规格与用途 |
| --- | --- |
| [app-icon-light.png](./../Typair/Assets/Icons/app-icon-light.png)、[app-icon-dark.png](./../Typair/Assets/Icons/app-icon-dark.png) | 各 1024×1024，RGBA，所有像素的 alpha 均为 255 |
| [app-icon-preview.png](./../Typair/Assets/Icons/app-icon-preview.png) | 1120×816；两种背景、两个版本，各展示 128、96、64、48、32、24、16 七档 |
| [app-icon.ico](./../Typair/Assets/app-icon.ico) | 桌面共用，7 个 PNG 条目：16、24、32、48、64、128、256 |
| [favicon.ico](./../Typair.Browser/wwwroot/favicon.ico) | Browser 和手机网页共用，3 个 PNG 条目：16、32、48 |
| [Icon.png](./../Typair.Android/Icon.png) | Android 启动器与启动页，512×512，RGBA |
| [AppIcon.appiconset/Contents.json](./../Typair.iOS/Assets.xcassets/AppIcon.appiconset/Contents.json) | iPhone（8 项）、iPad（9 项）、`ios-marketing`（1 项）；18 张独立的 8 位 RGB PNG，无 alpha 通道 |
| [app-icon.icns](./../Typair/Assets/Icons/app-icon.icns) | macOS 应用包；16、32、128、256、512 点各含 1× 和 2×，共 10 个 PNG 块，最大 1024×1024 |
| [tray-icon-macos-template.png](./../Typair/Assets/tray-icon-macos-template.png) | macOS 菜单栏；44×44 RGBA，黑色线条、透明背景，抗锯齿由 alpha 表达 |

同一像素尺寸可对应不同的 iOS 设备和倍率。18 张图的实际边长有 13 种：20、29、40、58、60、76、80、87、120、152、167、180、1024。保留清单中的每个文件名，不要按像素尺寸去重。

## 平台如何使用图标

### 桌面窗口、Windows 托盘与 EXE

三条路径共用 `Typair/Assets/app-icon.ico`，不维护第二份 ICO：

- [共享项目](./../Typair/Typair.csproj)通过 `AvaloniaResource` 包含 `Assets/**`，排除 `Assets/**/.DS_Store`。[主窗口](./../Typair/Views/MainWindow.axaml)、[配对窗口](./../Typair/Views/PairingWindow.axaml)和[设备管理窗口](./../Typair/Views/DevicesWindow.axaml)的 `Window.Icon` 均为 `/Assets/app-icon.ico`。
- [TrayController.cs](./../Typair/Views/TrayController.cs) 在非 macOS 平台用 `AssetLoader.Open` 打开 `avares://Typair/Assets/app-icon.ico`，构造 `WindowIcon` 交给 `TrayIcon.Icon`。
- [桌面项目](./../Typair.Desktop/Typair.Desktop.csproj)将 `ApplicationIcon` 指向 `../Typair/Assets/app-icon.ico`，由构建工具把图标嵌入 Windows EXE。窗口和托盘的运行时引用不能代替这一步。

### 手机网页与独立 Browser 工程

手机访问的是桌面端托管的 [Mobile.html](./../Typair.Desktop/Server/Mobile.html)，不是 Browser 工程。[桌面项目](./../Typair.Desktop/Typair.Desktop.csproj)直接将以下两份文件作为 `EmbeddedResource` 嵌入。[TypairServer.cs](./../Typair.Desktop/Server/TypairServer.cs) 从程序集读取它们，提供两个同源、无需鉴权的 GET 路由。

| 页头声明 | 请求路径 | 响应类型 | 复用文件 |
| --- | --- | --- | --- |
| `rel="icon"` | `/favicon.ico` | `image/x-icon` | [Browser favicon](./../Typair.Browser/wwwroot/favicon.ico) |
| `rel="apple-touch-icon" sizes="180x180"` | `/apple-touch-icon.png` | `image/png` | [iOS 180×180 PNG](./../Typair.iOS/Assets.xcassets/AppIcon.appiconset/AppIcon-60x60@3x.png) |

网页仍内联 CSS 和 JavaScript，不依赖外网；图标路由不改变 `/api/*` 的鉴权规则。即使不构建 Browser 和 iOS，构建桌面端也需要这两个源文件。替换后须重新构建桌面端，不能只替换运行目录中的文件。

独立 Browser 工程的 [wwwroot/index.html](./../Typair.Browser/wwwroot/index.html) 则通过 `href="./favicon.ico"` 引用同目录文件，不经过桌面服务。

### Android 与 iOS

[Android 项目](./../Typair.Android/Typair.Android.csproj)把 `Icon.png` 链接为 `Resources/drawable/Icon.png`。[MainActivity.cs](./../Typair.Android/MainActivity.cs) 使用 `@drawable/icon` 和 `MyTheme.NoActionBar`。[AndroidManifest.xml](./../Typair.Android/Properties/AndroidManifest.xml) 中为 `@drawable/Icon`，.NET Android 加载清单时将该资源名转为小写。

- API 31 以下：[默认主题](./../Typair.Android/Resources/values/styles.xml)的 `android:windowBackground` 指向 [splash_screen.xml](./../Typair.Android/Resources/drawable/splash_screen.xml)，其中居中绘制 `@drawable/icon`。
- API 31 及以上：[版本主题](./../Typair.Android/Resources/values-v31/styles.xml)的 `android:windowSplashScreenAnimatedIcon` 直接指向 `@drawable/icon`。日夜模式只更换启动背景色，不换图标。当前使用单张静态 drawable，不是自适应图标。

[iOS Info.plist](./../Typair.iOS/Info.plist) 的 `XSAppIconAssets` 指向 `Assets.xcassets/AppIcon.appiconset`。该目录的 `Contents.json` 指定每个槽位的设备、尺寸、倍率和文件名。

### macOS：应用包与菜单栏

[发布脚本](./../scripts/release-macos.sh)将 Light 版 ICNS 复制为 `Typair.app/Contents/Resources/app-icon.icns`，并把 `Contents/Info.plist` 中的 `CFBundleIconFile` 设为 `app-icon.icns`。该应用以 `LSUIElement = true` 常驻菜单栏，不在 Dock 显示图标。

[TrayController](./../Typair/Views/TrayController.cs) 从共享资源加载 `avares://Typair/Assets/tray-icon-macos-template.png`，调用 `MacOSProperties.SetIsTemplateIcon(tray, true)`。系统根据透明度绘制轮廓，不能直接使用带不透明方底的 Light 图，也不需要切换到 Dark 图。

## 从源稿更新图标

图标是随源码保存的静态文件，常规构建不会重新生成。Round 版原样采用两份 SVG，保留方形满底和圆头线条，左下竖线直收，不再回钩。各档图标均用 Python 内联脚本从基准图导出，未单独绘制小尺寸版本。以下命令只启动本次导出所用的 Python 环境，`--offline` 要求本机已缓存这两个包：

```shell
uv run --offline --no-project --with pillow==13.0.0 --with resvg-py==0.5.0 python -B
```

1. 编辑对应 SVG。用 `resvg_py.svg_to_bytes` 将 `width` 和 `height` 都设为 `1024`，以 Pillow 读取渲染结果，确认 alpha 范围为 `(255, 255)` 后保存 RGBA 基准。若只修改 Dark，只需更新 Dark 基准和预览板。
2. 修改 Light 后，使用 Pillow 的 `Image.Resampling.LANCZOS` 从 1024 基准分别缩放到表中每个尺寸，不从小图逐级缩放。直接保存 Android PNG。
3. 用 Python `struct` 分别封装桌面和 Browser ICO：小端目录头、每档的尺寸、字节数和偏移，随后写入对应 PNG。256 像素在 ICO 目录宽高字段中写为 0。
4. ICNS 使用 `icns` 文件头和大端总长度。按点数从小到大，1×/2× 块类型依次为 `icp4`/`ic11`、`icp5`/`ic12`、`ic07`/`ic13`、`ic08`/`ic14`、`ic09`/`ic10`。每块写入类型、含块头的长度及 PNG 内容。
5. 遍历 iOS `Contents.json` 的 `images`，按 `size` 乘 `scale` 得到像素尺寸，例如 `83.5 × 2 = 167`。对缩放结果执行 `convert("RGB")`，按 `filename` 保存，不加边框或异色底。手机网页无需另存副本。
6. 从 Light 和 Dark 基准分别用 LANCZOS 缩放出七档图像，按原布局更新明暗背景预览板。按原尺寸检查双线、右侧内外弧和四周留白，再核对二进制条目、iOS 清单并运行下节命令。

### 单独更新 macOS 菜单栏模板

修改 Light 的 `mark` 时，使用上面的 Python 环境，从仓库根目录按以下步骤更新。不要直接缩放带底色的 PNG。

1. 读取 `Typair/Assets/Icons/app-icon-light.svg`，只在内存副本中移除 `<rect id="surface">`，保留 `<g id="mark">` 内四条路径及原描边宽度、端点、连接方式。将描边改为 `#000000`，填充仍为 `none`。
2. 将副本根元素的 `viewBox` 设为 `39 48 440 440`，`width` 和 `height` 都设为 `352`。调用 `resvg_py.svg_to_bytes(svg_string=svg)`，其中 `svg` 是修改后的 SVG 字符串。不要仅在渲染时覆盖原 2048 的输出尺寸，以免边缘像素有舍入差异。
3. 用 Pillow 从返回的 PNG 字节读取 RGBA 图像，执行 `resize((44, 44), Image.Resampling.BOX)`，保存到 `Typair/Assets/tray-icon-macos-template.png`。确认 RGB 全为 0、背景完全透明、笔画内部不透明、四边有留白。当前非透明包围盒为 `(3, 6, 41, 38)`，右、下边界不含。
4. 运行 `dotnet build Typair/Typair.csproj`，再用 `dotnet run --project Typair.Desktop/Typair.Desktop.csproj` 检查浅、深菜单栏上的实际反色和轮廓。发布时重新运行 `./scripts/release-macos.sh`，不要直接替换已签名包内的文件。

## 验证结果与限制

以下是 Round 版在 Windows、.NET SDK 11.0.100 上的历史验证。从仓库根目录执行的命令和结果如下：

| 命令 | 结果 |
| --- | --- |
| `dotnet build Typair.Desktop/Typair.Desktop.csproj` | Debug 构建成功，未见告警 |
| `dotnet build Typair.Desktop/Typair.Desktop.csproj -c Release` | Release 构建成功，未见告警 |
| `dotnet test Typair.Tests/Typair.Tests.csproj --logger "console;verbosity=normal"` | 52 通过，0 失败，0 跳过，含两例匿名网页图标测试 |

- **静态文件**：两张 1024×1024 RGBA 基准与对应 SVG 重渲染结果逐像素一致，alpha 均为 255。逐档解码两份 ICO 和 ICNS，核对 Android PNG、iOS 清单及全部 18 张 RGB PNG，平台图像均与 Light 基准按相同尺寸缩放的像素一致。
- **预览来源**：设计预览中的 28 个样本均与实际缩放结果有像素差异。[正式预览板](./../Typair/Assets/Icons/app-icon-preview.png)沿用原布局，只替换这 28 个样本。逐一裁取后均与对应基准的缩放结果一致，样本外像素未变。
- **原尺寸观察**：明暗背景下两版均保留四周留白，未见缺笔或裁切。16 px 整体轮廓可辨，但双线和右弧内外线局部难以分开；24 px 双线可辨，弧间隙仍细；32 px 双线和内外弧较清晰。
- **Windows EXE**：解析 Debug 和 Release 的 PE 资源，两者各有 1 个 `RT_GROUP_ICON` 和 7 个 `RT_ICON`，按组内 ID 取出的七档图像逐字节匹配源 ICO。未目视验证托盘或窗口标题栏的实际显示。
- **手机网页**：[服务端集成测试](./../Typair.Tests/TypairServerTests.cs)核对页头链接，禁用重定向后匿名请求两项资源，均直接返回 200，响应类型分别为 `image/x-icon` 和 `image/png`，正文逐字节匹配源文件，主屏幕图标的 PNG 头标明尺寸为 180×180。未在手机上实测书签或添加到主屏幕的显示效果。
- **macOS**：模板按上节重绘后与仓库 PNG 逐像素一致；开发运行时已实测浅底暗线、深底亮线。已核对打包后的 ICNS 与源文件摘要一致，菜单栏有一个状态项、Dock 无应用图标；未据此认定 Finder 图标已目视验证。
- **其他平台**：仅核验 Android、iOS、Browser 的静态图标资源及 iOS 清单，未构建、发布或运行这些工程，未用 Xcode `actool` 编译图标目录。

## 官方依据

- Avalonia：[资源路径与 AssetLoader](https://github.com/AvaloniaUI/avalonia-docs/blob/main/docs/fundamentals/including-assets.md)、[Window.Icon 的平台行为](https://github.com/AvaloniaUI/avalonia-docs/blob/main/controls/primitives/window.md)、[TrayIcon.Icon](https://github.com/AvaloniaUI/avalonia-docs/blob/main/controls/navigation/trayicon.md)。
- Microsoft：[MSBuild ApplicationIcon](https://learn.microsoft.com/en-us/visualstudio/msbuild/common-msbuild-project-properties)、[iOS 图标目录键示例](https://learn.microsoft.com/en-us/dotnet/maui/user-interface/images/app-icons?view=net-maui-10.0&tabs=ios)。本项目直接维护图标目录，不用 MAUI 生成图片。
- Android：[启动页主题属性](https://developer.android.com/develop/ui/views/launch/splash-screen)；.NET Android 的 [ManifestDocument](https://github.com/dotnet/android/blob/main/src/Xamarin.Android.Build.Tasks/Utilities/ManifestDocument.cs) 和 [AndroidResource](https://github.com/dotnet/android/blob/main/src/Xamarin.Android.Build.Tasks/Utilities/AndroidResource.cs) 说明清单资源名的处理方式。
- 网页：[HTML 的 icon 链接关系](https://html.spec.whatwg.org/multipage/links.html#rel-icon)、[Apple 主屏幕图标声明](https://developer.apple.com/library/archive/documentation/AppleApplications/Reference/SafariWebContent/ConfiguringWebApplications/ConfiguringWebApplications.html)。
- macOS：[Apple 应用包目录结构](https://developer.apple.com/library/archive/documentation/CoreFoundation/Conceptual/CFBundles/BundleTypes/BundleTypes.html)、[Info.plist 图标键](https://developer.apple.com/library/archive/documentation/General/Reference/InfoPlistKeyReference/Articles/CoreFoundationKeys.html)。
