# Genymotion Desktop 汉化助手

适用于 **Genymotion Desktop 3.12.0** 的非官方简体中文工具。在 Windows 上检查安装目录与原版语言资源，一键添加中文语言包，也可以恢复原状。助手离线运行，无须常驻。

[下载 Windows x64 版](https://github.com/rosecat2359/genymotion-desktop-zh-cn/releases/download/v1.0.0/GenymotionZH.exe) · [版本说明与校验文件](https://github.com/rosecat2359/genymotion-desktop-zh-cn/releases/tag/v1.0.0) · [使用与恢复](docs/usage.md) · [源码构建](src/README.md)

> **适用环境**　Windows 11 x64，.NET Framework 4.8 或更高的 4.x 版本，Windows 显示语言及区域格式均为简体中文（中国）。EXE 尚未签名。语言包已通过 Qt 加载和隔离安装测试，主程序与模拟器内的最终显示效果仍待实机验证。

![汉化助手的安装界面](docs/preview.png)

## 快速使用

1. 退出 Genymotion 主程序和所有运行中的模拟器。
2. 打开 `GenymotionZH.exe`，检查自动识别的版本和目录。必要时点击「更改」选择安装文件夹。
3. 点击「一键汉化」，完成后从原快捷方式重新启动 Genymotion。

如需撤销，退出程序后用同一 Windows 账号打开原版助手，点击「恢复原状」。请保留助手和 `%LOCALAPPDATA%\GenymotionZH` 下的安装记录。升级 Genymotion 前建议先恢复。

## 翻译范围

| 模块 | 条目数 | 内容 |
| --- | ---: | --- |
| 设备管理器 | 840 | 登录、设备管理、创建向导、设置及错误提示 |
| 模拟器 | 702 | 工具栏、网络、电池、摄像头及其他小组件 |

1,542 条资源包含重复用语和保留原文的技术标识。嵌入网页、系统通用弹窗和虚拟设备中的 Android 语言不在汉化范围内。

助手只向 `translations` 添加两份中文文件，保留 EXE、DLL 和现有语言包。检测到同名文件或版本不兼容时会停止安装。恢复时会核对文件身份与内容。

## 校验与反馈

下载后可用 PowerShell 计算文件摘要，与发布页上的 `SHA256SUMS.txt` 比对。

```powershell
Get-FileHash .\GenymotionZH.exe -Algorithm SHA256
```

译文位于 [src/zh.json](src/zh.json)。如遇翻译错误或显示问题，请在 [Issues](https://github.com/rosecat2359/genymotion-desktop-zh-cn/issues) 提供软件版本、界面位置和复现步骤。上传截图前请遮挡账号、设备编号和许可证信息。

本项目由社区独立制作，与 Genymobile 无隶属关系。仓库未包含 Genymotion 主程序或原版英文语言包。
