# Quiddre Video

一个参考剪映专业版架构思路做的视频剪辑软件，C# + FFmpeg，开源、非商用。

两种形态，同一套工程格式：

| | Windows 桌面版 | Linux 版 / 网页版 |
| --- | --- | --- |
| 界面 | C# WPF 原生窗口 | 浏览器里的编辑器（`pages/studio.*`） |
| 内核 | 同一个 `ApiServer` / `GraphBuilder` / `Ffmpeg` | `quiddre-core`（跨平台，剥掉界面） |
| 打开方式 | `QuiddreVideo.exe` | `./quiddre-video`（本地服务 + 浏览器应用窗口） |

> 内核与界面是分开的：时间线、渲染图、工程存盘全在 `quiddre-core` 里，
> 网页界面只是通过 `http://127.0.0.1:18923/api/*` 操作它。
> 所以 Windows 版也能用同一个网页界面，两边打开同一个工程目录即可互换。

## 下载

全部发行包在 [Releases](https://github.com/lzm-Python/QuiddreVideo/releases/latest) 里，一个版本八个文件。

**Windows 64 位**（绝大多数电脑）
- `QuiddreVideo-1.8.0-win-x64-setup.exe` 安装版 19.2 MB，双击装，可自选目录、建快捷方式、写卸载项
- `QuiddreVideo-1.8.0-win-x64-green.zip` 绿色版 19.2 MB，解压即用，不碰注册表，删文件夹就干净了

**Windows 32 位**（老机器 / 32 位系统）
- `QuiddreVideo-1.8.0-win-x86-setup.exe` 安装版 23.1 MB
- `QuiddreVideo-1.8.0-win-x86-green.zip` 绿色版 23.1 MB

32 位包内置的 ffmpeg 是 64 位版本，在 64 位 Windows 上跑 32 位程序时可以正常调用；如果系统本身是纯 32 位，请自备 32 位 `ffmpeg.exe` 放进 `tools` 覆盖。

**Linux**
- `QuiddreVideo-1.8.0-linux-x64.deb` 完整安装包 25.8 MB，自带 ffmpeg
- `QuiddreVideo-1.8.0-linux-x64-lite.deb` 轻量安装包 0.15 MB，用系统 ffmpeg
- `QuiddreVideo-1.8.0-linux-x64.tar.gz` 绿色版 30.3 MB
- `QuiddreVideo-1.8.0-linux-x64-lite.tar.gz` 轻量绿色版 0.16 MB

**运行时**
Windows 版依赖 .NET 8 桌面运行时，32 位和 64 位是两套独立的包，装错版本会起不来：
64 位包配 `Windows x64`，32 位包配 `Windows x86`。下载地址 <https://dotnet.microsoft.com/download/dotnet/8.0>。
安装程序启动时会先检测，缺了会提示并给出下载页。

## 它和剪映的关系

剪映专业版的运行逻辑大致分五层：启动器 + 差量热更新、Qt6/QML + CEF 壳、自研 VE 渲染引擎 + FFmpeg 媒体层、本地 AI 模型库、以及"一个草稿一个文件夹"的数据层。
Quiddre Video 复刻的是**工程结构与交互逻辑**，渲染不是自研 GPU 引擎，而是把整条时间线翻译成一条 FFmpeg filter graph，预览和导出共用同一套图。

| 剪映 | Quiddre Video |
| --- | --- |
| 程序目录与用户数据分离 | 程序、配置（`%APPDATA%\Quiddre Video`）、项目三处分离 |
| 一个草稿一个文件夹 | 一个项目一个 `.qvid` 文件夹 |
| 草稿内 timeline JSON | `timelines/timeline-01.json` 明文可读 |
| 分层时间线：主轨/叠加/音频/文字 | 四条默认轨道，逻辑一致 |
| 实时 GPU 合成 | FFmpeg filter graph，整条代理渲染后用 MediaPlayer 播放 |
| 云端 AI（抠像/字幕/配音） | 本地 AI：Whisper 语音转字幕、SAPI 离线配音、静音检测、镜头切分 |

## 功能

**剪辑**
- 多轨时间线：拖动移动、拖边缘裁剪、吸附（0.1s / 片段边缘 / 播放头）、滚轮平移、Ctrl+滚轮缩放
- 素材拖放或双击上轨，自动避让重叠
- 分割（`Ctrl+S`）、删除（`Delete`）、撤销（`Ctrl+Z`）
- 方向键 ±1 秒定位，`Shift` 精细 ±0.1 秒，空格播放/暂停

**画面**
- 位置 X/Y、缩放、旋转、不透明度
- 调色 8 项：亮度 / 对比度 / 饱和度 / 色温 / 高光 / 阴影 / 锐化 / 暗角
- 9 种滤镜预设：原片 / 清晰 / 暖阳 / 冷调 / 电影 / 黑白 / 复古 / 鲜亮 / 褪色
- 4 种转场：叠化 / 左滑 / 上滑 / 下滑（4.1 版 FFmpeg 没有 xfade，滑动用 overlay 位移 + alpha 渐入手写）
- 固定区域去水印（`delogo`，按 0–1 相对画面比例框选）
- 淡入淡出

**文字**
- 内容、字号、颜色、纵向位置、加粗、描边（宽度+颜色）、底色块（内边距），中文用系统黑体渲染

**音频**
- 音量、变速（自动 atempo 串联，支持 0.25x–4x）、淡入淡出、静音
- 降噪（`afftdn`）、变声（`asetrate` + `atempo` 回正时长）、多轨混音自动做音量补偿

**导出**
- 跟随项目 / 1080p / 720p / 4K，24/30/60fps，CRF 16/20/26
- 视频 H.264，音频 AAC，`+faststart`

**AI（本地，不联网）**
- 语音转字幕：Whisper.net + ggml 模型，识别结果直接铺到文字轨
- 离线配音：Windows SAPI 中文音色（Huihui / Kangkang / Yaoyao），生成 WAV 进音频轨
- 删除静音停顿：`silencedetect` 找空白段，ripple 重排（限原速片段）
- 按镜头切分：`select=gt(scene,...)` 找切点，自动分段

## 目录结构

```
QuiddreVideo/
├─ App.xaml / App.xaml.cs        全局样式、崩溃日志、自检入口
├─ MainWindow.xaml(.cs)          三栏界面 + 全部交互
├─ Models.cs                     数据模型（项目/时间线/轨道/片段/属性）
├─ ProjectStore.cs               .qvid 项目读写、素材导入、设置
├─ Ffmpeg.cs                     ffmpeg 调用、探测（解析 -i 文本）、静音/镜头检测
├─ GraphBuilder.cs               时间线 → FFmpeg filter graph（预览与导出共用）
├─ PreviewController.cs          整条代理渲染 + MediaPlayer 播放 + 缓存
├─ TimelineView.cs               自绘多轨时间线
├─ AiTools.cs                    Whisper 转写、SAPI 配音、模型下载
├─ Dialogs.cs                    导出/设置/配音/进度窗
├─ ApiServer.cs                  本地 HTTP 接口（给其它程序调用）
├─ SelfTest.cs                   无界面全链路自检
├─ pages/agnes.html              接口自带的操作页
├─ docs/agnes-api.md             对接文档：工程格式与接口说明
├─ assets/                       图标、演示素材
└─ tools/                        ffmpeg.exe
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

需要 .NET 8 SDK。

```powershell
dotnet build
dotnet run
```

## 发布两种形态

**完整版（自包含，约 187MB / 解压后）**：目标机什么都不用装，双击即用。

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -o publish
# 发完删掉这些用不到的目录，省约 23MB：
#   System.Windows.Forms*.dll、runtimes/win-arm64、runtimes/win-x86、*.pdb
```

**精简版（依赖运行时，约 67MB）**：体积只有完整版的三分之一，但目标机要先装 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)。

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -o publish-lite
# 同样删掉 runtimes 里的 arm64 / x86
```

两者功能完全一致，差别只是运行时由谁提供。压缩成 zip 后分别是 ~100MB 和 ~26MB。

**轻量版（1.2.0 起，约 21MB）**：在精简版基础上再瘦一遍，磁盘占用降到原来的三成。

```powershell
# 1. 先按上面的精简版发布
# 2. 用 UPX 压 ffmpeg —— 61.5MB 降到 18.2MB，这是唯一的大头
upx --best tools\ffmpeg.exe
# 3. 把演示素材换成小尺寸版本（3.3MB -> 0.22MB）
```

代价是 ffmpeg 每次启动多约 0.33 秒（体积换启动）。实测单次调用 326ms -> 655ms。

不要用 `--lzma`：体积只再省 3MB，启动却要慢到 1635ms，画质和体积都不划算。

已知风险：UPX 压缩过的 exe 可能被杀软误报（HackTool/UPX 一类）。真被拦了，把原版 ffmpeg 放回 `tools/` 即可，或在"设置"里指定外部 ffmpeg 路径，程序不校验文件哈希。

FFmpeg 放在 `tools/` 下即可，也可以在"设置"里指定外部路径。要求 ffmpeg 带 `libx264`、`drawtext`、`loudnorm/atempo` 等常用滤镜；本项目自带的是 4.1.0 静态版（约 61MB，是全包最大的一块）。不依赖 ffprobe：媒体探测直接解析 `ffmpeg -hide_banner -i <file>` 的文本输出。

## 安装器与打包

Windows 的安装程序不是 Inno Setup / NSIS 打的，是 `setup/Installer.cs` 用 `csc.exe` 直接编的自研安装器，产物 20~30KB + 内嵌 payload。

它同时是卸载器：带 `/uninstall` 参数运行就是卸载流程，装完会在程序目录放一个 22KB 的 `uninstall.exe`（同一份源码用 `/define:UNINSTALL_ONLY` 条件编译出来，避免把 20MB 的安装包复制一份进去）。

支持的命令行：

```
Setup.exe                 图形安装
Setup.exe /S              静默安装
Setup.exe /DIR=D:\Path    指定目录
Setup.exe /noshortcut     不建快捷方式
Setup.exe /uninstall      卸载
```

编译（64 位）：

```powershell
csc /target:winexe /win32icon:setup\quiddre.ico `
    /resource:payload-x64.zip,payload `
    /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll `
    /out:QuiddreVideo-1.7.0-win-x64-setup.exe setup\Installer.cs
```

32 位再加 `/define:X86BUILD`，它决定运行时检测查的是 x64 还是 x86 的 .NET，以及 payload 对应的架构。

`payload-*.zip` 就是把发布目录打成的 zip，安装器运行时解压到目标目录。绿色版就是同一个目录直接压 zip，不经过安装器。

## 对外接口

给别的程序（比如 Agnes 工作台）调用的一套本地服务，让外部程序可以"建工程 → 后台出片"，不必打开界面。

```powershell
QuiddreVideo.exe --serve              # 启动，默认 127.0.0.1:18923
QuiddreVideo.exe --serve --token abc  # 带口令，请求需带 X-Quiddre-Token
QuiddreVideo.exe --stop               # 停止
```

启动后在浏览器打开 `http://127.0.0.1:18923/` 就是一个操作页：填素材目录、勾选文件、设规格、一键建工程或导出。

| 接口 | 作用 |
| --- | --- |
| `GET /health` | 探活，返回版本与 ffmpeg 状态 |
| `POST /scan` | 列目录里的视频/图片/音频 |
| `POST /project` | 用素材清单直接生成 `.qvid` 工程，可自动首尾相接 |
| `POST /open` | 用界面打开指定工程 |
| `POST /render` | 导出成片，同步等待或异步返回 jobId |
| `GET /jobs/{id}` | 查导出进度 |
| `POST /shutdown` | 停止服务 |

端口只绑本机回环，`--serve` 重复启动会自动复用已有实例，不会起出第二个进程。完整字段说明与 `.qvid` 格式见 [docs/agnes-api.md](docs/agnes-api.md)。

## 自检

不打开界面，直接跑一遍"建项目 → 导入 → 排片 → 渲染预览 → 导出 → 抽帧 → AI"：

```powershell
QuiddreVideo.exe --selftest
```

结果写入 `%TEMP%\quiddre_selftest.log`，退出码 0 表示通过。

## 已知限制

- 预览是"渲染成代理块再播放"，不是实时 GPU 合成：改一下参数要等几秒重新出块
- 转场只有叠化 / 左滑 / 上滑 / 下滑 4 种，没有缩放、闪白、故障这些
- 不支持关键帧动画、蒙版、曲线变速、多时间线嵌套
- 素材文件被移动或删除后不会自动找回：素材库会标红"文件缺失"，导出前会提示
- 语音转字幕需要先下载 Whisper 模型（约 142MB），首次使用在 AI 工具里点下载
- 只做了中文界面、中文默认字体（黑体）

## 更新记录

### 1.8.0 — 补功能：12 种转场、混合模式、定格、多画幅、批量出片

这一版是把「剪映有、我们没有」的部分补上，另外加了四个剪映本身没有的。

**转场 6 → 12**：右滑、急速甩、弹入、斜切、黑场、闪白。放大重做成推近登场，
黑场改成先压黑再淡入，原来转场逻辑里靠 alpha 淡入一把梭的问题解决了。
12 种都在三秒素材上单独渲染验证过。

**混合模式**：滤色、正片叠底、叠加、柔光、差值、去色。片段铺满渲染区间时走真 blend，
其余情况退化成普通叠加。

**画面与声音**：倒放、水平/上下翻转；倍速从 0.25–4 放宽到 0.1–8 并加快捷档；
声音淡入淡出与画面淡入淡出拆成两组参数。

**定格**：工具条一键把当前画面做成 3 秒图片片段，不用先导出图片再导入。

**导出**：帧率、码率、编码速度可调，支持 GIF。

**四个剪映没有的**
- 一次出多画幅：勾 9:16 / 16:9 / 1:1 / 4:5，一次跑完各出一条
- 批量出片：工程当模板，粘表格，`{{标题}}` 逐行替换，一行一条，跑完还原模板
- 清理口播：按停顿切开、删静音段、后面片段自动左移
- 工程文本：project.json / timeline.json 直接改，写错会被拒

**其他**：预览画面可直接拖动定位；页面支持 `?sel=片段id&pane=fx` 定位。


**1.7.0**
- 换：界面整体重做，不再照着剪映的骨架抄。顶栏、素材库、画布、属性、播放条、时间线各自成块，靠圆角、边框和阴影浮起来，不再拿一条分割线硬切
- 加：深色 / 浅色两套主题，右上角一键切。主题写进工程的 project.json（uiTheme），换台电脑打开同一个工程还是同一个主题；地址后带 `?theme=light` 也能指定
- 加：`POST /api/ui/theme` 接口，桌面壳和网页都能改主题
- 修：属性滑杆初始化时右侧空着不显示数值，拖动时看不见具体数
- 修：超长的素材名（AI 生成的文件名一长串）把右侧面板撑爆，现在最多占 4 行
- 修：窗口窄到 1280 时顶栏挤成一团，项目名自动收起，导出和主题按钮不被压扁
- 修：浅色主题下片段文字压在缩略图上读不清，加了遮罩渐变
- Linux 版这版追平 Windows：内核挂同一套 `/api` 与同一个 studio 页面，不再是旧的那张 agnes 页

**1.5.1**
- 修：预览画面被挤在左边一小条、右边空一大块。承载画面的控件用错了拉伸方式，等比缩放被套了两层，第二次把画面又缩窄了一半。改成由画刷统一控制等比，画面现在居中且铺满可用高度
- 修：画布比例写死 1920×1080，竖屏素材进来只能缩成中间一条、两边全黑，而且事后没法改
- 加：顶栏「画布」按钮，可随时切换 竖屏 9:16 / 竖屏 4:5 / 方形 1:1 / 横屏 16:9 / 横屏 4:3，切换后预览与导出同步生效
- 加：空项目导入竖屏素材时自动把画布切成 1080×1920，导入方形素材切成 1080×1080

**1.5.0**
- 修：播放一会儿就卡住、然后画面突然跳到后面好几秒。原因是预览按 20 秒分段，每段结束都要重新打开一次播放器，而重开一次要等四秒以上，切得越勤卡得越多。现在整条时间线一次渲染成一个代理文件，播放全程不换源，实测 74 秒工程连播 22 秒零停顿零跳帧
- 换：预览内核从 `MediaElement` 改成 `MediaPlayer` + `VideoDrawing`。`MediaElement` 依赖控件自己的渲染表面，布局没铺开时（实测 `ActualWidth` 为 0）直接打不开文件、黑屏；改成离屏绘制后不再受布局影响
- 加：打开工程后台静默预渲染整条代理，点播放基本不用等
- 加：预览代理提升到 720 宽
- 加：`--playtest:<工程目录>` 命令行自测，自动播放并统计停顿/跳帧，结果写入 `%TEMP%\quiddre_playtest.log`

**1.4.0**
- 界面按剪映的布局重排：左上角分 媒体 / 音频 / 文字 / 特效 / 转场 / 滤镜 六个标签，点开就是可点即用的面板
- 时间线片段里平铺素材缩略图，不再只是色块
- 文字面板 5 种现成样式（标题 / 副标题 / 字幕条 / 大字强调 / 白边空心），点一下加到文字轨
- 滤镜面板 9 种，选中片段点一下就套用
- 转场面板 4 种，选中片段点一下就加在开头
- 特效面板 10 项：慢动作、快进、淡入淡出、放大缩小、旋转、静音、恢复画面
- 素材丢失后可以右键「重新定位这一个」或「按文件夹批量重新定位」，按文件名自动匹配
- 素材可以右键从项目移除（时间线有引用时会先提示）
- 项目里素材缺失时，预览区直接写明丢了多少个、怎么找回

**1.3.0**
- 修：拖属性滑块时整个属性面板被反复重建，导致界面卡死跳动
- 修：文字片段和旧工程缺字段时空引用崩溃
- 修：时间线吸附完全失效（比较逻辑写错，距离恒为 0）
- 修：拖片段左边缘只能缩短不能拉长、右边缘能拉出素材长度之外
- 修：拖动播放头每次重开 MediaElement，卡顿数秒；改参数后预览不刷新
- 修：多音轨混音被 `amix` 按路数摊薄，音量越来越小
- 修：导出改帧率后异常退出不恢复工程设置
- 修：素材文件丢失时静默跳过，导出成黑屏却不报错（现在标红 + 导出前确认）
- 修：输入框里按 Delete / 空格会误删片段、误触播放
- 加：滤镜预设 9 种、转场 4 种、调色 8 参数、文字描边与底色、音频降噪与变声
- 加：自检增加"效果矩阵"，9 预设 + 4 转场 + 全参数调色 + 降噪变声逐条渲染校验


## 1.6.0 Linux 版 / 网页版

- 加：跨平台内核 `QuiddreCore`（net8.0），复用全部纯逻辑源码，Windows / Linux 一次编译
- 加：网页版编辑器（`pages/studio.html` / `studio.css` / `studio.js`），素材库、多轨时间线、属性面板、导出、AI 工具全在里面
- 加：`/api/*` 编辑器接口（工程、素材、片段、轨道、预览、导出、抽帧、AI），桌面版与网页版共用
- 加：`/api/file` 支持 HTTP Range，浏览器里的 `<video>` 才能拖动播放
- 加：`/api/frame` 单帧抽图，改完时间线立刻能看到当前位置画面
- 修复：抽帧（局部渲染）时转场淡入被重新计时导致画面全黑；淡入淡出 st 为负值让 ffmpeg 报错
- 修复：`ffmpeg` 可执行名按平台区分，并在 PATH 里解析成绝对路径
- Linux 发行包：完整版（自带 .NET，30MB）与轻量版（依赖系统 .NET 8，0.7MB）
- Linux 里用 `espeak-ng` 代替 Windows 的 `System.Speech` 做离线配音

### Linux 用法

```bash
tar -xzf QuiddreVideo-1.7.0-linux-x64-green.tar.gz
cd QuiddreVideo-1.7.0-linux-x64
./quiddre-video       # 拉起内核，界面用浏览器打开
```

装成系统应用直接装 deb：`sudo apt install ./QuiddreVideo-1.7.0-linux-x64.deb`，之后从应用菜单打开。
完整版自带 ffmpeg；轻量版用系统的 ffmpeg（`sudo apt install ffmpeg`）。

## 许可

MIT，见 [LICENSE](LICENSE)。仅供学习与个人使用，作者不对商用后果负责。
