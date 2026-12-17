# Tail2 录像帧率检测

Windows 图形工具和 PowerShell 脚本，用于批量检测录像文件的帧率及显示时间戳（PTS）。视频在本地读取，原片不会被修改。

## 快速开始

1. 下载并解压仓库，或运行 `git clone https://github.com/nicojiong/fps-test.git`。
2. 从 [FFmpeg 下载页](https://ffmpeg.org/download.html) 获取包含 FFprobe 的 Windows 构建。将 `bin` 目录加入 PATH，重新打开 PowerShell，运行 `ffprobe -version` 确认可以调用。
3. 在仓库根目录运行以下命令，给图形工具准备同目录的 FFprobe 并启动。

```powershell
Copy-Item -LiteralPath (Get-Command ffprobe.exe).Source -Destination .\Tail2\ffprobe.exe
.\Tail2\Tail2.exe
```

拖入视频或文件夹，保持「自动识别」和「逐帧检测」，点击「开始检测」。对已知拍摄设置的文件，可手动选档后点击「重测选中」。悬停查看公式，双击结果查看详情和图表。可导出 Excel、单条检测日志和完整逐帧 CSV。

## 纯命令行

安装 FFprobe 后，在仓库根目录运行。命令行脚本不依赖图形程序。

```powershell
# 使用合成样例测试固定 30 fps
.\Test-Fps.ps1 .\tests\samples -Target 30 -Tolerance 0.005

# 混合帧率，替换为实际目录
.\Test-Fps.ps1 'E:\DCIM\100MEDIA' -AutoTarget | Format-Table 文件,目标,时间戳FPS,绝对误差,判定,说明 -AutoSize
```

支持 23.98、25、29.97、30、48、50、59.94、60、120 fps。三个分数档按 24000/1001、30000/1001、60000/1001 计算。默认容差为 ±0.005 fps，包含边界。自动分档依赖文件平均帧率，无法验证相机原始设置。

逐帧模式计算全片帧率 `(有效帧数 − 1) ÷ 首末帧时间差（秒）`，并检查相邻 PTS 是否重复、倒退或间隔异常。文件时间轴无法单独证明多机采集时钟同步。

## 构建与测试

在 Windows x64 上准备 .NET Framework 4.x 编译器和上述同目录 FFprobe，关闭运行中的 Tail2.exe，运行 `.\src\build.ps1`。脚本重新编译图形程序并用 8 个合成视频进行回归测试。预期 4 个 PASS、3 个 FAIL、1 个待复核。测试会更新 tests 下的报告。

- [图形工具与判定原理](Tail2帧率检测方法.md)
- [PowerShell 命令行指南](Tail2纯命令行检测.md)
- [C# 源码](src/App.cs)
- [合成测试样例](tests/samples/)

仓库未包含 FFprobe 二进制文件。Tail2 目录中的 FFmpeg 许可文本适用于本地工具使用的第三方构建。
