# 构建、演示和测试

[项目首页](../README.md) · [用户手册](guide.md) · [图标恢复](recovery.md)

## 构建环境

Windows 11 x64、PowerShell、[.NET 10 SDK x64](https://dotnet.microsoft.com/download/dotnet/10.0)。项目目标是 `net10.0-windows10.0.19041.0`，启用 WPF 和 Windows Forms。首次还原需要 NuGet 包源。脚本使用锁定文件还原依赖，独立恢复程序使用 Windows 自带的 .NET Framework 4.x 编译器。

从仓库根目录按需运行：

```powershell
.\scripts\build.ps1 -Mode portable
.\scripts\build.ps1 -Mode lite
.\scripts\build.ps1 -Mode checks
```

| 模式 | 输出 | 运行条件 |
| --- | --- | --- |
| portable | `artifacts/portable/` | 自带 .NET 运行库 |
| lite | `artifacts/lite/` | 需要 .NET 10 Windows Desktop Runtime x64 |
| checks | `artifacts/checks/` | 测试开关与演示渲染；需要桌面运行库 |

两种正式构建都生成 `DeskZones.exe`、独立的 `DeskZones-Recover.exe`、LICENSE、EULA.md、THIRD-PARTY-NOTICES.md 和 licenses 目录，并执行恢复工具自检。主程序还内嵌这些许可文本，以便离线查阅。自 v1.4.37 起不再裁剪 Windows SDK 投影或运行库。单文件压缩仅改变存储方式，解包后的 Microsoft.Windows.SDK.NET.dll 和 WinRT.Runtime.dll 应与原始 NuGet 文件逐字节一致。

两种正式版构建完成后，可用 Python 3.10+ 执行 `python scripts/verify_release.py`，校验 SDK 两个程序集及随包声明。默认从 NUGET_PACKAGES 或用户目录下的 .nuget/packages 读取还原的组件。升级 Windows SDK 时须同步核对固定的版本、第三方声明和[微软再分发清单](https://learn.microsoft.com/en-us/legal/windows-sdk/redist#microsoftwindowssdknetref)。

## 隔离运行

使用 `--demo` 启动示例。无参数会读取实际桌面。测试需在有交互桌面的 Windows 会话中运行，逐个等待完成。

```powershell
$exe = Resolve-Path .\artifacts\checks\DeskZones.exe
foreach ($case in '--self-test','--check-licenses','--check-note-save','--check-icons','--check-gallery') {
    $job = Start-Process -FilePath $exe.Path -ArgumentList $case -WindowStyle Hidden -Wait -PassThru
    if ($job.ExitCode -ne 0) { throw "Failed: $case" }
}
```

每次运行生成独立的 `Sandbox-*` 目录，检查其中的结果文件和可能存在的 `error.txt`。部分原生窗口检查会短暂挂接演示分区。正式发布版不包含这些检查入口。

- `--self-test`：数据库、规则、文件冲突、取消与恢复。
- `--check-licenses`：首次启动前的拒绝、接受、协议变更提示、三种语言、离线许可原文与设置入口。
- `--check-startup`：模拟登录、托盘恢复、开关和路径更新。使用临时测试键与样例文件，不注册真实 Windows 启动项。
- `--check-gallery`：生成本仓库的九张演示图。只选用明确命名的 PNG，检查内容和元数据，不要复制整个样例目录。
- `--check-icons`、`--check-recovery`：图标显示互斥、暂停、守护与异常恢复。
- `--check-loose`、`--check-mapped-drop`、`--check-zone-delete`：新增文件、跨目录拖放、删除分区。
- `--check-note-save`、`--check-journal`、`--check-calendar`：长速记、记录库、日历和时钟。其他入口见 [RunnerChecks.cs](../src/RunnerChecks.cs)。

## 代码导航

| 模块 | 起点 |
| --- | --- |
| 界面和桌面嵌入 | [启动入口](../src/Program.cs)、[桌面分区](../src/Desktop.cs)、[嵌入](../src/Embedded.cs)、[窗口宿主](../src/ShellLayer.cs) |
| 图标与故障恢复 | [收纳状态](../src/DesktopIcons.cs)、[图标列表](../src/IconLease.cs)、[守护](../src/IconRecovery.cs)、[独立工具](../src/RecoveryTool.cs) |
| 分区与文件 | [吸附](../src/PlacementRules.cs)、[让位](../src/ZoneDrag.cs)、[标签](../src/FolderTabs.cs)、[拖放](../src/DesktopDrop.cs)、[原生菜单](../src/ShellMenuHost.cs) |
| 数据与检索 | [SQLite](../src/Data.cs)、[归档](../src/Archive.cs)、[校验](../src/Guard.cs)、[搜索](../src/Finder.cs) |
| 小组件与个性化 | [待办与速记](../src/Journal.cs)、[日历](../src/CalendarWidget.cs)、[主题](../src/Appearance.cs)、[设置](../src/SettingsHub.cs) |

[第三方声明](../licenses) 随项目提供。SQLite 引擎为公有领域；Microsoft.Data.Sqlite 和 .NET 使用 MIT 许可，SQLitePCLRaw 使用 Apache-2.0。`initials.bin` 取自 pypinyin 0.56.0 的汉字首字母数据（U+4E00 至 U+9FFF），附 MIT 许可。
