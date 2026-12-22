# Typair

Typair 让手机成为电脑的无线文字输入端。用手机输入法说话或打字，校对后点「发送」，电脑就会通过局域网接收纯文本并粘贴到当前光标位置。需要再按一次 Enter 时，可改点「发送并回车」。

当前版本为 `0.1.0`，应用版本、程序集版本和文件版本在 [`Directory.Build.props`](./Directory.Build.props) 中统一维护。

> **当前状态**：Windows 本机构建已通过手机扫码配对、发送文字、粘贴到 Zed Agent 和「发送并回车」实机验收。阶段三的 `0.1.0` 发布包尚未重新打包，不含「发送并回车」和下述端口设置功能。已验证仅复制降级及手机提示；受企业电脑权限限制，真实高权限窗口的 UIPI 验证延后，尚未实测。

开发约束见 [AGENTS.md](./AGENTS.md)；配对流程、设备管理、HTTP 接口与验收清单见[项目概览与首版设计](./typair-project-overview.md)。

---

## 项目架构

[解决方案](./Typair.slnx)包含六个工程。首版开发共享库、桌面入口及自动化测试，优先验证 Windows。

- [`Typair`](./Typair/Typair.csproj)（`net11.0`）：共享库，包含配对、设备凭证、文本处理、串行粘贴编排，以及 Avalonia 托盘和窗口。
- [`Typair.Desktop`](./Typair.Desktop/Typair.Desktop.csproj)（`net11.0`）：桌面入口，装配 Kestrel 与 Windows 原生剪贴板、`SendInput` 桥接。
- [`Typair.Tests`](./Typair.Tests/Typair.Tests.csproj)（`net11.0`）：核心单元测试和 HTTP 集成测试，使用替身桥接，不启动桌面 UI。
- `Typair.Android`、`Typair.iOS`、`Typair.Browser`：保留平台入口，当前均搁置。

桌面端通过 ASP.NET Core / Kestrel 提供手机网页、两项图标资源和三个 `/api/*` 接口。手机使用浏览器访问桌面端，不需要启动 `Typair.Browser`。图标来源、各平台接入方式与更新步骤见[应用图标与平台导出](./docs/app-icon.md)。

---

## 在 Windows 上使用

1. 让电脑和手机接入同一可信局域网。启动桌面端后，右键单击 Typair 托盘图标，选择「配对」。若 Windows 防火墙询问是否允许访问，请只为可信网络手动放行。
2. 选择手机能访问的网卡 IP，用手机扫码。扫码即授权，成功后配对窗口自动关闭。二维码仅可使用一次，3 分钟后或关窗时失效。建议将配对后的页面加入书签。
3. 在电脑上放好光标，保持目标窗口在前台。两种操作都会覆盖剪贴板：「发送」只粘贴，不追加回车；「发送并回车」在成功触发 `Ctrl+V` 后等待 120 ms，再尝试按一次 Enter。目标应用可能立即提交消息或换行，不确定时请用「发送」。
4. 「暂停接收」可临时停止文本写入。「管理设备」可逐台撤销配对，也可撤销全部。关闭窗口后应用仍常驻托盘，选择「退出」才会停止服务。

`POST /api/paste` 的可选布尔字段 `submit` 默认为 `false`，仅 `true` 请求回车。`submitted` 表示已触发粘贴并回车，不保证应用已提交。请求回车却收到 `pasted` 时，请先核对结果，必要时手动按回车。若仅复制（`copied_only`），请手动粘贴；未触发粘贴就不会发回车。

### 监听端口与数据目录

| 构建 | 默认监听地址 | 默认数据目录 |
| --- | --- | --- |
| Release | `0.0.0.0:51900` | `%LocalAppData%/Typair/` |
| Debug | `0.0.0.0:51901` | `%LocalAppData%/Typair-Dev/` |

两种构建默认可并行使用，各自保存配对和设置。`TYPAIR_DATA_DIR` 可覆盖当前实例的数据目录，同时决定 `devices.json`（设备元数据和令牌哈希）与 `settings.json`（例如 `{"port":52000}`）的位置。并行联调时请指定不同目录。

启动时依次采用有效的 `TYPAIR_PORT`、`settings.json` 中的 `port`、构建默认端口。文件缺失或损坏时使用默认值。仅环境变量可设为 `0`，让系统动态分配端口。若希望重启沿用窗口中保存的端口，请取消 `TYPAIR_PORT` 覆盖。

从托盘打开「配对」，输入 `1` 至 `65535` 的端口并点「应用」。成功后立即切换并保存，**手机需重新扫码**。新端口被占用时仍可使用原地址。若启动时端口被占用，程序会留在托盘并自动打开配对窗口；换用空闲端口并应用后才会显示二维码。

---

## 常用开发命令

安装 .NET 11 SDK 后，在仓库根目录执行以下命令。直接构建 `Typair.Desktop` 会自动构建 `Typair` 共享库，无需构建整个解决方案，也无需安装移动端或浏览器工作负载。

### Debug：构建与运行

```shell
dotnet build Typair.Desktop/Typair.Desktop.csproj
dotnet run --project Typair.Desktop/Typair.Desktop.csproj
```

### Release：构建与运行

```shell
dotnet build Typair.Desktop/Typair.Desktop.csproj -c Release
dotnet run --project Typair.Desktop/Typair.Desktop.csproj -c Release
```

### 自动化测试

默认运行 Debug 全量测试；第二条命令只构建 Release 测试项目。HTTP 集成测试使用回环动态端口和临时设备文件，不操作系统剪贴板。

```shell
dotnet test Typair.Tests/Typair.Tests.csproj
dotnet build Typair.Tests/Typair.Tests.csproj -c Release
```

### 发布 Windows x64 版本

在 Windows x64 上，从仓库根目录用 PowerShell 运行[发布脚本](./scripts/release-windows.ps1)。脚本只发布 `Typair.Desktop` 的 Release 版本，从 `Directory.Build.props` 读取版本号。每次发布前只清理本次选中的版本和模式对应的目录，不清理其他版本或未选模式。

- `framework-dependent`：框架依赖版。目标电脑需安装 x64 版 .NET 11 运行时和 ASP.NET Core 11 运行时，仅安装基础 .NET 运行时不够。
- `self-contained`：自包含版，自带运行时并启用单文件发布。原生 DLL 等文件可能仍在 EXE 外部，**两种模式都应分发整个发布目录**，不要只复制 `Typair.Desktop.exe`。
- `all`（默认）：依次发布上述两种版本。

```powershell
./scripts/release-windows.ps1 -Mode framework-dependent
./scripts/release-windows.ps1 -Mode self-contained
./scripts/release-windows.ps1 -Mode all
```

以 `0.1.0` 为例，两个目录均以 `Typair.Desktop.exe` 为启动入口：

```text
artifacts/win-x64/Typair-Desktop-0.1.0-win-x64-framework-dependent/
artifacts/win-x64/Typair-Desktop-0.1.0-win-x64-self-contained/
```

[桌面工程](./Typair.Desktop/Typair.Desktop.csproj)显式设置 `PublishTrimmed=false`，两种模式均不裁剪程序集。修改发布配置时，先清理对应的 Release 构建输出，再重新发布：

```powershell
dotnet clean Typair.Desktop/Typair.Desktop.csproj -c Release -r win-x64
```

---

## 目录结构

```text
Typair/                    # 共享库
├── Assets/                # 图标资源
├── Models/                # 设备与粘贴结果
├── Services/              # 配对、凭证、网卡、文本和粘贴编排
├── ViewModels/            # 配对与设备管理视图模型
├── Views/                 # 托盘控制器与窗口
├── App.axaml              # 应用主题与数据模板
└── App.axaml.cs           # 应用初始化与生命周期处理
Typair.Desktop/            # 桌面入口与 Windows 应用清单
├── Platform/              # Windows 原生桥接和其他平台占位实现
└── Server/                # Kestrel 服务与内嵌手机网页
Typair.Tests/              # 核心单元测试和 HTTP 集成测试
Typair.Android/            # Android 入口（搁置）
Typair.iOS/                # iOS 入口（搁置）
Typair.Browser/            # 浏览器入口（搁置）
scripts/                   # 发布脚本
└── release-windows.ps1     # Windows x64 桌面发布
Typair.slnx                # 解决方案
Directory.Build.props      # 应用、程序集和文件版本
Directory.Packages.props   # NuGet 包版本集中管理
```

---

## 技术栈

桌面入口与共享库均面向 .NET 11，语言基线为 C# 15。共享库将 `LangVersion` 设为 `latest`，使用 .NET 11 SDK 开发。

桌面端及共享库的 NuGet 包版本由 [`Directory.Packages.props`](./Directory.Packages.props) 统一管理：

- `Avalonia`、`Avalonia.Desktop`、`Avalonia.Themes.Fluent2`、`Avalonia.Fonts.Inter`：12.2.2。
- `CommunityToolkit.Mvvm`：8.4.2，用于视图模型。
- `QRCoder`：1.10.0，用于生成配对二维码。
- `AvaloniaUI.DiagnosticsSupport`：2.2.3，调试工具仅在 Debug 下挂载。

---

## 已知限制

- 原生剪贴板写入和自动粘贴仅实现 Windows 版本，其他桌面平台暂不支持。
- 仅面向可信局域网。HTTP 明文传输，配对 Token 用于鉴权，不加密文本。
- 单条纯文本按 UTF-8 计算，最多 64 KB。电脑会覆盖原剪贴板内容，不自动恢复。
- 不识别目标窗口或输入区域，也不复核焦点。发送前需自行确认光标位置；无自动粘贴权限时需手动粘贴。
