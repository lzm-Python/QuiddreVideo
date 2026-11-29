# Quiddre Video

参考剪映专业版的架构思路做的 Windows 视频剪辑软件。C# WPF + FFmpeg，非商用、MIT 开源。

## 它和剪映的关系

剪映的运行逻辑大致分五层：启动器 + 差量热更新、Qt6/QML + CEF 外壳、自研 VE 渲染引擎 + FFmpeg 媒体层、本地 AI 模型库、以及"一个草稿一个文件夹"的数据层。

Quiddre Video 复刻的是**工程结构与交互逻辑**，不是自研 GPU 引擎：整条时间线被翻译成一条 FFmpeg filter graph，预览和导出共用同一套图。

| 剪映 | Quiddre Video |
| --- | --- |
| 程序目录与用户数据分离 | 程序、配置（`%APPDATA%\Quiddre Video`）、项目三处分离 |
| 一个草稿一个文件夹 | 一个项目一个 `.qvid` 文件夹 |
| 草稿内 timeline JSON | `timelines/timeline-01.json` 明文可读 |
| 分层时间线：主轨/叠加/音频/文字 | 四条默认轨道，逻辑一致 |
| 实时 GPU 合成 | FFmpeg filter graph，分块代理预览 |
| 云端 AI（抠像/字幕/配音） | 本地 AI：Whisper 语音转字幕、SAPI 离线配音、静音检测、镜头切分 |

## 只管一个二进制

这个版本把外部依赖压到了最小：**只需要 `ffmpeg.exe`**。素材探测直接用 `ffmpeg -i` 的输出解析（时长、分辨率、帧率、有无音轨），不再需要 ffprobe，少了一个 77MB 的二进制。

界面里除了应用图标（ICO，Windows 要求光栅位图）之外，**没有一张位图**：标题栏的 Q logo 是 XAML 矢量（Ellipse + Polygon），进度条、时间线、片段块、按钮都是矢量的。素材列表里的缩略图是运行时用 ffmpeg 从素材里抽的帧，属于素材内容、不是界面素材。

## 体积

- 自包含发布目录：190MB（旧版 308MB）
- 绿色版 zip：101MB（旧版 157MB）

省下来的部分：去掉 ffprobe（-77MB）、去掉 WPF 用不上的 WinForms 程序集（-21MB）、去掉多余语言的卫星程序集（-15MB）、去掉界面用的 PNG（-2.3MB）、去掉 arm64/x86 的 whisper 原生库（-1.7MB）。

## 功能

剪辑：多轨时间线（拖动移动、拖边缘裁剪、0.1s/片段边缘/播放头吸附、滚轮平移、Ctrl+滚轮缩放），素材拖放或双击上轨并自动避让重叠，分割 `Ctrl+S`、删除 `Delete`、撤销 `Ctrl+Z`，方向键 ±1 秒定位（Shift 精细 ±0.1 秒），空格播放/暂停。

画面：X/Y 偏移、缩放、旋转、不透明度，亮度/对比度/饱和度/色温，淡入淡出与叠化转场。

文字：内容、字号、颜色、纵向位置，中文用系统黑体渲染。

音频：音量、变速（atempo 串联，0.25x–4x）、淡入淡出。

导出：跟随项目 / 1080p / 720p / 4K，24/30/60fps，CRF 16/20/26；H.264 + AAC，`+faststart`。

AI（纯本地，不联网）：
- 语音转字幕：Whisper.net + ggml 模型，结果直接铺到文字轨
- 离线配音：Windows SAPI 中文音色（Huihui / Kangkang / Yaoyao），WAV 进音频轨
- 删除静音停顿：`silencedetect` 找空白段并 ripple 重排（限原速片段）
- 按镜头切分：`select=gt(scene,...)` 找切点自动分段

## 目录结构

```
QuiddreVideo/
├─ App.xaml / App.xaml.cs        全局样式、崩溃日志、自检入口
├─ MainWindow.xaml(.cs)          三栏界面 + 全部交互（logo 为矢量绘制）
├─ Models.cs                     数据模型（项目/时间线/轨道/片段/属性）
├─ ProjectStore.cs               .qvid 项目读写、素材导入、设置
├─ Ffmpeg.cs                     ffmpeg 调用、ffmpeg -i 解析探测、静音/镜头检测
├─ GraphBuilder.cs               时间线 → FFmpeg filter graph（预览与导出共用）
├─ PreviewController.cs          8 秒分块代理预览 + MediaElement 续播 + 缓存
├─ TimelineView.cs               自绘多轨时间线
├─ AiTools.cs                    Whisper 转写、SAPI 配音、模型下载
├─ Dialogs.cs                    导出/设置/配音/进度窗
└─ SelfTest.cs                   无界面全链路自检
```

## 项目文件格式

```
我的项目.qvid/
├─ project.json                  名称、分辨率、帧率
├─ timelines/timeline-01.json    轨道与片段（明文，可手改）
├─ materials/materials.json      素材索引
└─ cache/
   ├─ preview/                   代理预览块
   ├─ thumb/                     缩略图
   └─ tmp/txt/                   字幕 textfile（供 drawtext 读取）
```

## 构建

需要 .NET 8 SDK。仓库只放源码，不含二进制：`assets/`（图标、演示素材）与 `tools/`（ffmpeg.exe）请自行放入工程根目录，csproj 按存在性条件包含，缺失也能编译。

```powershell
dotnet build
dotnet run
```

发布自包含版本：

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -o publish
```

发布后可以手动再删三类不用的东西（这一版就是这样瘦下来的）：`System.Windows.Forms*.dll`、`runtimes/win-arm64` 与 `runtimes/win-x86`。

FFmpeg 要求带 `libx264`、`aac`、`drawtext`、`overlay`、`eq`、`fade`、`amix`、`silencedetect`；本项目自带的是 4.1.0 静态版（该版本没有 `xfade`，所以叠化用叠层 alpha 渐入实现）。

## 自检

不开界面直接跑一遍"建项目 → 导入 → 排片 → 渲染预览 → 导出 → 抽帧 → AI"：

```powershell
QuiddreVideo.exe --selftest
```

结果写入 `%TEMP%\quiddre_selftest.log`，退出码 0 表示通过。另有 `--open <项目目录>` 可直接指定项目启动。

## 已知限制

- 预览是"先渲染代理块再播放"，不是实时 GPU 合成，改参数要等几秒重新出块
- 转场只有叠化；FFmpeg 4.1 没有 `xfade`
- 不支持关键帧动画、蒙版、曲线变速、多时间线嵌套
- 语音转字幕需先下载 Whisper 模型（约 142MB），在"AI 工具 → 下载语音模型"里下
- 只做了中文界面，默认字体系统黑体
- 素材探测靠解析 `ffmpeg -i` 的文本，极个别畸形文件可能识别不到时长

## 许可

MIT，见 [LICENSE](LICENSE)。仅供学习与个人使用。
