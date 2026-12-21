# Typair

Typair 的目标是让手机成为电脑的无线文字输入端。用户在手机上用系统输入法说话或打字，校对后点发送。电脑通过局域网接收纯文本，粘贴到当前光标位置，由用户检查并手动提交。

当前版本为 `0.1.0`，应用版本、程序集版本和文件版本在 [`Directory.Build.props`](./Directory.Build.props) 中统一维护。

> **当前状态**：Windows 桌面首版已完成本机验收，包括手机扫码配对、发送文字和粘贴到 Zed Agent。启动后不显示主窗口，请在系统托盘中找到 Typair。已验证仅复制降级及手机提示；受企业电脑权限限制，真实高权限窗口的 UIPI 验证延后，尚未实测。

开发约束见 [AGENTS.md](./AGENTS.md)；配对流程、设备管理、HTTP 接口与验收清单见[项目概览与首版设计](./typair-project-overview.md)。

---

## 项目架构

[解决方案](./Typair.slnx)包含六个工程。首版开发共享库、桌面入口及自动化测试，优先验证 Windows。

- [`Typair`](./Typair/Typair.csproj)（`net11.0`）：共享库，包含配对、设备凭证、文本处理、串行粘贴编排，以及 Avalonia 托盘和窗口。
- [`Typair.Desktop`](./Typair.Desktop/Typair.Desktop.csproj)（`net11.0`）：桌面入口，装配 Kestrel 与 Windows 原生剪贴板、`SendInput` 桥接。
- [`Typair.Tests`](./Typair.Tests/Typair.Tests.csproj)（`net11.0`）：核心单元测试和 HTTP 集成测试，使用替身桥接，不启动桌面 UI。
- `Typair.Android`、`Typair.iOS`、`Typair.Browser`：保留平台入口，当前均搁置。

桌面端通过 ASP.NET Core / Kestrel 托管手机网页和四个 HTTP 接口。手机使用浏览器访问桌面端，不需要启动 `Typair.Browser`。

---

## 在 Windows 上使用

1. 让电脑和手机接入同一可信局域网。启动桌面端后，右键单击 Typair 托盘图标，选择「配对」。若 Windows 防火墙询问是否允许访问，请只为可信网络手动放行。
2. 选择手机能访问的网卡 IP，用手机扫码。扫码即授权，成功后配对窗口自动关闭。二维码仅可使用一次，3 分钟后或关窗时失效。建议将配对后的页面加入书签。
3. 在电脑上放好光标，再从手机页面发送文字。Typair 会覆盖剪贴板并尝试粘贴一次，不追加回车。请检查结果后手动提交。
4. 「暂停接收」可临时停止文本写入。「管理设备」可逐台撤销配对，也可撤销全部。关闭窗口后应用仍常驻托盘，选择「退出」才会停止服务。

默认监听 `0.0.0.0:51900`。可在启动前设置环境变量 `TYPAIR_PORT` 指定固定端口。若 IP 或端口改变，浏览器可能需要重新扫码。Windows 默认将设备元数据和令牌哈希保存在 `%LocalAppData%/Typair/devices.json`；本机联调可用 `TYPAIR_DATA_DIR` 指向独立目录，避免影响已有配对。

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
