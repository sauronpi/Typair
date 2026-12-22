# Typair 图标源稿

**Light 是所有平台的主图标。** Dark 仅保留为暗色变体，系统或应用切换主题时不替换图标。修改设计时编辑 SVG，不直接修改导出文件。

两份源稿均为 2048×2048，`viewBox="0 0 512 512"`。底色铺满方形画布，无圆角、无透明留边。

| 版本 | 源稿 | 底色 / 线条 | 1024×1024 基准图 |
| --- | --- | --- | --- |
| Light | [app-icon-light.svg](./app-icon-light.svg) | `#F7F5EF` / `#202125` | [app-icon-light.png](./app-icon-light.png) |
| Dark | [app-icon-dark.svg](./app-icon-dark.svg) | `#1B1C20` / `#F3F0E8` | [app-icon-dark.png](./app-icon-dark.png) |

用下方预览板检查两种背景下的双线轮廓与留白，尤其注意 16、24、32 px 的小图标。

![Light 和 Dark 在明暗背景上从 128 到 16 px 的七档对比](./app-icon-preview.png)

桌面窗口、托盘和 Windows EXE 共用[上级目录的 ICO](./../app-icon.ico)。[macOS ICNS](./app-icon.icns) 仅为预生成文件，尚未接入 `.app`。完整产物清单、更新方法和验证范围见[应用图标与平台导出](./../../../docs/app-icon.md)。
