# Genymotion 汉化助手源码

Windows x64，C# 5 / WPF / .NET Framework 4.8。使用本地安装的 Genymotion Desktop 3.12.0 原版英文资源重新构建。源码包不包含官方程序、英文翻译文件或用户配置。

## 构建

在解压后的源码目录中打开 PowerShell，确保可运行 Python 3.10 或更高版本。若安装目录不同，请将下方参数换成安装根目录。

```powershell
.\build.ps1 -Root 'D:\Genymotion'
```

输出为 `build\GenymotionZH.exe`。已附带 `App.ico`，需要重绘应用图标时可在 Windows 上执行 `.\icon.ps1`。使用系统自带的 Framework64 编译器。编译无需网络，未附带签名证书。

## 维护翻译

- `zh.json` 为 UTF-8 译表。按模块、上下文、消息键依次定位，只编辑最内层的译文。保留 %0、%1、%n 等参数、标签和快捷键。中文对不同数量使用同一译文。
- `catalog.py` 验证输入摘要，读取原版 .qm，复用消息标识与索引哈希，重新生成翻译内容和字节偏移。输出的两个 .qm 直接嵌入 EXE。
- `Installer.cs` 负责检测、无覆盖安装、事务记录与恢复。更新译表前，请先用此前的 EXE 恢复。不同版本的语言包摘要不同，新程序不会代为删除旧包。
- `App.cs` 与 `Window.xaml` 实现窗口与操作流程。应用程序清单使用当前用户权限。

## 测试

独立的 Qt 读取验证需要 PyQt5。可在 Python 虚拟环境内安装测试依赖后运行。

```powershell
python -m pip install PyQt5==5.15.11 PyQt5-Qt5==5.15.2
.\build.ps1 -Root 'D:\Genymotion' -Tests
```

`test_catalog.py` 和 `verify_qt.py` 检查翻译结构及 Qt 查找。测试请使用 Windows 11 x64、简体中文显示语言和区域格式、NTFS 本地磁盘。`TestUi.cs` 将窗口不同状态渲染至 build/previews。`TestInstaller.cs` 使用 build 下的隔离目录。`TestPackage.cs` 从交付的 EXE 加载实际窗口，在隔离目录触发安装按钮，比较语言包字节并调用恢复逻辑。测试用安装目录中的英文资源作为输入，不向真实安装目录写入。
