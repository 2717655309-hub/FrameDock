<div align="center">
  <img src="assets/icon.png" width="76" alt="FrameDock">
  <h1>FrameDock v1.0.1</h1>
  <p>给视频剪辑师的 Windows 工具箱 · 在本地处理素材</p>
  <p>Six offline media tools for Windows editors · Chinese interface</p>
  <a href="https://github.com/2717655309-hub/FrameDock/releases/latest/download/FrameDock_1.0.1_Win64.zip">下载 Windows 64 位版 · Download for Windows</a>
  <p>Windows 10 / 11 x64　·　.NET Framework 4.8　·　<a href="#english">English guide</a></p>
</div>

> **下载提示**　进入 Releases 后，在 Assets 中选择 `FrameDock_1.0.1_Win64.zip`（首次在线配置约 114 MiB，已有组件可离线导入）。如果页面显示 **No releases published**，说明安装包尚未发布。GitHub 自动生成的 Source code 压缩包只含源码。

![FrameDock v1.0.0 主界面参考（早期实机截图）截图，透明 MOV 合成页面，默认 24 FPS](assets/framedock.webp)

## 第一次使用，先合成一段透明动画

1. 完整解压，双击 **FrameDock.exe**。若弹出配置窗口，点击「下载并安装」，或选择旧版 bin 文件夹或原版 FFmpeg 9.1 Essentials ZIP。请保留旁边的 `bin` 文件夹，里面有 FFmpeg 和 FFprobe。
2. 将随附的 **Sample_PNG** 文件夹拖到「透明 MOV 合成」页面。保留 **24 FPS** 和「原始尺寸」，点击「开始处理」。
3. 点击「打开结果目录」，把 **Alpha.mov** 放在剪映中另一段视频的上方。你会看到一个移动的圆和半透明外圈，底层视频透过背景可见。整段共 48 帧，时长 2 秒。

换成自己的素材时，请把同尺寸的 PNG 放进单独的文件夹。文件名按数字排序，例如 1、2、10。缺号会直接跳到下一张。

## 按任务选工具

| 想做什么 | 选择 | 输出与设置 |
| --- | --- | --- |
| 把动效叠到视频上 | 透明 MOV 合成 | PNG → QTRLE MOV，保留 Alpha，可调帧率和尺寸 |
| 从视频里挑画面 | 导出序列帧 | PNG 或 JPG，逐帧导出或每秒抽取指定张数 |
| 转成常用视频格式 | 视频转码 | MP4、MOV、MKV，H.264 视频与 AAC 音频 |
| 单独取出声音 | 提取音频 | 第一条音轨，导出 MP3、WAV 或 M4A |
| 缩小审片文件 | 压缩视频 | MP4，选择画质档位或估算目标大小 |
| 排查素材参数 | 媒体信息 | 查看编码、尺寸、帧率、时长和码率 |

**输出位置**　默认在 PNG 文件夹内或源视频所在目录新建独立文件夹。也可手动选择输出位置。逐帧导出和无损 MOV 可能占用较多磁盘空间。

**注意**　普通转码与压缩会丢失透明通道。压缩结果可能超过目标大小。中途取消可能留下不完整的输出文件。

## English

Open [Releases](https://github.com/2717655309-hub/FrameDock/releases) and look for **FrameDock_1.0.1_Win64.zip** under Assets. Once available, extract the archive, launch **FrameDock.exe** and choose the first button to download and verify FFmpeg (114 MiB), or import the earlier bundled bin folder or the original Gyan 9.1 Essentials ZIP. Keep the resulting `bin` folder beside it.

Drag **Sample_PNG** into the first tool and click **开始处理** (Start). At 24 fps, the 48 images produce a two-second transparent MOV. Click **打开结果目录** (Open output folder) to find it.

The six tools, in sidebar order, are PNG-to-MOV with alpha, frame export, video conversion, audio extraction, compression and media inspection. Only the first preserves transparency. Target file sizes are approximate.

## 从源码构建 · Build

在安装了 .NET Framework 4.8 开发工具的 Visual Studio 开发者命令提示符中，从仓库根目录执行以下命令。

```bat
cd Source
csc /r:System.IO.Compression.dll /target:winexe /platform:x64 /win32icon:Dock.ico /resource:Window.ico,Window.ico /out:..\FrameDock.exe FrameDock.cs
```

Create a `bin` folder next to the resulting executable and place Windows x64 builds of `ffmpeg.exe` and `ffprobe.exe` inside. 也可从 [Gyan 构建页](https://www.gyan.dev/ffmpeg/builds/) 获取这两个组件。

## 反馈与计划 · Feedback

[提交问题或建议 / Open an issue](https://github.com/2717655309-hub/FrameDock/issues) · 请附上 Windows 版本、工具名称、输入格式和复现步骤。截图前请遮住个人路径及客户信息。

后续考虑批量任务和常用参数预设，欢迎分享你最常重复的操作。

## 许可 · License

FrameDock 源代码采用 [MIT License](LICENSE)。FFmpeg 和 FFprobe 是独立的第三方程序，首次配置下载的构建的许可及构建信息见在线配置后的 `bin/LICENSE` 和 `bin/README.txt`。

FrameDock source is MIT licensed. The separately downloaded FFmpeg and FFprobe builds are separately licensed under GPLv3.
