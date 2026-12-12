# windows任务栏小工具-CPU/GPU状态显示仪表盘

在 Windows 任务栏右侧，一眼看清 CPU 和 NVIDIA 显卡的温度、占用率和核心频率。想看下一项时点一下仪表，也可以让它每 5 秒自动切换。

![任务栏实拍，CPU 温度为 55°C，GPU 温度为 72°C](docs/taskbar.png)

**[下载 Windows x64 便携版](https://github.com/hsu3642/Windows-Taskbar-CPU-GPU-Dashboard/releases/latest/download/TaskbarTemps-Portable-x64.zip)**　·　[版本记录和文件校验](https://github.com/hsu3642/Windows-Taskbar-CPU-GPU-Dashboard/releases)　·　[详细使用说明](使用说明.txt)

## 三种读数，两种样式

下图从上到下依次为温度、占用率和核心频率。左侧是带图标的普通模式，右侧是简洁模式。仪表跟随 Windows 任务栏的深浅色设置。

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/modes-dark.png">
  <img src="docs/modes-light.png" alt="普通和简洁模式下的 CPU、GPU 温度、占用率和核心频率" width="584">
</picture>

## 开始使用

1. 下载并完整解压便携包，放在当前账户可写入的文件夹里。双击 TaskbarTemps.exe。
2. 第一次使用时，如果还没有 CPU 传感器，仪表会先显示占用率。第一个有效读数需要等待一次刷新。
3. 要看 CPU 温度和频率，右键选择 **启用 CPU 温度和频率…**。确认后，程序会从 [Core Temp 官网](https://www.alcpu.com/CoreTemp/) 下载并校验独立组件，再请求管理员权限。若已有 Core Temp 正在提供共享数据，仪表会自动连接。
4. 左键切到想看的读数，或在右键菜单中启用 **轮播模式**。

## 常用操作

| 想做什么 | 操作 |
| --- | --- |
| 临时看下一项 | 左键单击仪表，轮播开启时也可以用 |
| 只看温度、占用率或频率 | 右键 → 显示模式 → 选择一项，会停止轮播 |
| 自动切换 | 右键 → 轮播模式，每项 5 秒，一轮 15 秒 |
| 看指定 CPU 核心 | 切到核心频率后，右键 → CPU 核心，可选择当前最高或某个核心 |
| 改变采样速度 | 右键 → 刷新间隔，可选 1、2 或 5 秒，独立于轮播计时 |
| 节省空间 | 右键 → 简洁模式，隐藏芯片和显卡图标 |
| 登录后自动运行 | 右键 → 开机自启动，默认关闭 |

仪表会在全屏时隐藏。任务栏空位不足时先自动收窄，仍放不下时退到托盘。把鼠标停在托盘图标上可以查看读数，空间恢复后仪表会自动回来。

## 兼容性

| 项目 | 当前支持范围 |
| --- | --- |
| 系统 | Windows 10、11 x64，建议使用 .NET Framework 4.8 和主屏的系统横向任务栏 |
| CPU 占用率 | 通过 Windows 统计整机 CPU 忙碌时间 |
| CPU 温度和频率 | 依赖 Core Temp 提供的传感器数据。显示可用核心的最高温度，频率默认取当前最高值 |
| GPU | 通过 NVIDIA 驱动的 NVML 读取第一块受支持的 NVIDIA 显卡。暂不支持 AMD 和 Intel 显卡 |
| 缺失读数 | 显示横线。可用指标取决于处理器、传感器及显卡驱动 |

Windows 11 已在 2560 × 1440、100% 缩放下实测。Windows 10 目前完成了模拟布局测试，尚未真机验证。[查看兼容性测试范围](docs/compatibility.md)

## 配置与排查

- 双击便携包里的 **兼容性自检.cmd**，打开生成的 **自检结果** 文件夹查看报告和深浅色预览。报告含硬件型号和读数，公开分享前请先检查内容。
- 显示模式、核心选择和轮播偏好保存在程序旁的 display-mode.txt。移动或删除程序前，请先关闭开机自启动。
- 便携包未附带 Core Temp。需要离线准备或官网下载包已更新时，请看[使用说明](使用说明.txt)。第三方组件按各自的许可条款使用。

## 从源码构建

在 Windows x64 上安装 .NET Framework 4.8，使用 PowerShell 7 在项目根目录运行以下脚本。构建使用系统的 C# 编译器，无需 NuGet。

| 脚本 | 用途 |
| --- | --- |
| .\Package.ps1 | 编译并生成 release 目录下的便携 ZIP |
| .\tests\Run.ps1 | 测试任务栏布局、边界和 GDI+ 渲染 |
| .\tests\TestMenu.ps1 | 在隔离桌面检查右键菜单、设置保存和托盘回退 |
