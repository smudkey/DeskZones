# DeskZones

Windows 11 桌面分区工具。把常用应用、文件夹、日历和待办放在桌面两侧，让中间留给壁纸。**拖进普通分区只改变显示位置**，需要整理磁盘文件时再预览并确认归档。

**v1.4.39** · 开发者：Dong Kuifeng · Windows 11 x64 · WPF / .NET 10 · 简体中文 / 繁體中文 / English

[下载 Windows 版](https://github.com/smudkey/DeskZones/releases/latest) · [用户协议](EULA.md) · [第三方声明](THIRD-PARTY-NOTICES.md)

个人非商业使用免费。企业或组织部署、商业使用、重新打包和分发需要事先取得书面许可。

[使用手册](docs/guide.md) · [主题与界面图集](docs/gallery.md) · [构建与测试](docs/build.md) · [隐私与图标恢复](docs/recovery.md)

![星夜壁纸上的透明分区，左侧为应用、收件区和多标签文件夹，右侧为农历日历和待办](docs/images/transparent.png)

*透明背景 · 星夜*　分区直接透出壁纸，图标和文字保持清晰。以下截图均用程序自带的演示样本与内置图片生成。

## 从一次拖放开始

| 你想做什么 | 操作 | 文件会怎样 |
| --- | --- | --- |
| 整理桌面但保留原路径 | 拖到普通图标分区的空白处 | 只改分组，可用 Ctrl+Z 撤销上次分组 |
| 把项目目录放到手边 | 新建文件夹分区，或在原分区添加文件夹标签 | 直接查看目录，不生成副本 |
| 把文件放进实际目录 | 拖到文件夹图标或目标标签 | 核对路径，选择复制或移动 |
| 把散落的文档归档 | 打开归档预览，核对每项的去向 | 确认后移动，归档记录可发起恢复 |

## 日常使用

- **开机启动**：在「设置 → 通用」按需开启，默认关闭。登录 Windows 后自动运行；关闭「启动时自动收纳」时仅驻留托盘。
- **原生桌面**：收纳已有图标，保留指定系统入口。新文件默认留在桌面。暂停或退出时恢复原来的 Windows 图标显示状态。
- **分区布局**：拖动吸附桌面边缘，邻区自动让位；双击标题折叠。可锁定单个或全部分区，保存多套布局。
- **文件操作**：多选、跨区拖放、文件夹标签、Windows 经典右键菜单、中文拼音首字母搜索、图片和 PDF 首页预览。
- **桌面小组件**：公历与农历、带秒时钟、到期待办、关联文件、可搜索的速记与归档记录。
- **外观**：软件主题和分区外观分开设置，支持透明、毛玻璃、自选图片、标题字体、统一文字颜色和桌面预览。

![湖光壁纸和毛玻璃分区](docs/images/glass.png)

*毛玻璃 · 湖光*　壁纸明暗变化大时，毛玻璃和底色能改善文字辨识度。[查看同一布局的其他效果](docs/gallery.md)

## 运行

在 [Releases](https://github.com/smudkey/DeskZones/releases/latest) 下载一个 ZIP 并完整解压。选 **portable-with-dotnet** 可直接运行，**lite-requires-dotnet10** 需要 .NET 10 Windows 桌面运行库。首次运行请阅读用户协议。使用源码构建请按以下步骤操作。

在 Windows 11 x64 安装 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)，从仓库根目录执行：

```powershell
.\scripts\build.ps1 -Mode portable
.\artifacts\portable\DeskZones.exe --demo
```

演示模式使用独立样例。退出演示后，不带参数运行 `DeskZones.exe` 即可整理自己的桌面。首次使用建议先在「设置 → 桌面图标」检查系统图标位置和新文件分类选项。需要恢复时，右键托盘选择「临时显示原图标」或退出程序。

桌面嵌入依赖 Explorer 窗口结构，目前所有嵌入分区共用一台选定显示器。应用使用静态壁纸。详见[兼容性与恢复](docs/recovery.md)。

## 项目结构

| 路径 | 内容 |
| --- | --- |
| [src](src) | WPF 程序、独立恢复工具、资源与隔离检查 |
| [scripts](scripts) | 便携版、轻量版和测试版构建入口 |
| [docs](docs) | 用户手册、图集、维护与构建说明 |
| [licenses](licenses) | 第三方组件的许可与声明 |

## 使用与授权

本项目采用[源码可见许可](LICENSE)，不是 OSI 开源许可证。可为个人非商业学习与研究查看和私下修改源码。使用软件请阅读[最终用户许可协议](EULA.md)。[第三方组件](THIRD-PARTY-NOTICES.md)各自的授权不受影响。

商业授权可通过 [GitHub Issues](https://github.com/smudkey/DeskZones/issues) 咨询。请勿在公开页面提交个人联系方式、内部文件或商业机密。
