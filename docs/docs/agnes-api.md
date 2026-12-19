# Quiddre Video 与 Agnes 对接说明

适用版本：Quiddre Video v1.1.0 及以上
本文是两边唯一的接口依据。字段、端口、行为有冲突时，以本文为准；本文没写的，不要自行假设。

## 一、谁负责什么

- Agnes：生成图片、视频，负责界面和用户交互，**不内置 ffmpeg**。
- Quiddre：唯一持有 ffmpeg 的一方，负责解码、合成、导出、去水印。
- 两边并行，不做代码合并。衔接只有两条通道：`.qvid` 工程文件，以及本机 HTTP 接口。

## 二、两条接法，先用哪条

**接法一：工程文件 + `--open`（保底，不依赖服务）**

Agnes 按本文第三节写一个 `.qvid` 目录，然后执行：

```
QuiddreVideo.exe --open "D:\某个工程.qvid"
```

界面打开，用户自己继续剪。这条路只要 exe 在就能用，不需要 18923 端口。

**接法二：HTTP 接口（推荐，能后台出片）**

Agnes 拉起 `QuiddreVideo.exe --serve`，然后走第四节的接口。整条链路不需要用户看见剪辑窗口。

建议顺序：先通接法一，再接接法二。接法一当天能通。

## 三、`.qvid` 工程格式

一个工程就是一个文件夹，后缀 `.qvid`，里面三层：

```
我的项目.qvid/
├─ project.json
├─ timelines/timeline-01.json
└─ materials/materials.json
```

三个文件都用 UTF-8、`System.Text.Json` 默认风格、缩进无所谓。

**未知字段一律忽略，不得报错。** Quiddre 侧用默认反序列化，多出来的字段会被丢掉；Agnes 侧写工程时也不要把多余字段当成错误。

### 3.1 project.json

```json
{
  "Name": "项目名",
  "Width": 1920,
  "Height": 1080,
  "Fps": 30,
  "Background": "#000000",
  "Created": "2026-12-04T22:30:00",
  "Updated": "2026-12-04T22:30:00"
}
```

`Width/Height/Fps` 决定成片规格。`Created/Updated` 是字符串，随便写，不影响渲染。

### 3.2 timelines/timeline-01.json

```json
{
  "Id": "任意唯一串",
  "Name": "时间线 01",
  "Width": 1920,
  "Height": 1080,
  "Fps": 30,
  "Background": "#000000",
  "Tracks": [ ... ]
}
```

`Tracks` 是轨道数组。最少给一条 Video 轨，否则没有画面。

轨道对象：

```json
{
  "Id": "任意唯一串",
  "Type": "Video",
  "Name": "主轨",
  "Muted": false,
  "Hidden": false,
  "Clips": [ ... ]
}
```

`Type` 取值只有三个字符串：`Video`、`Audio`、`Text`。枚举按字符串写，不要写数字。

片段对象（四个关键字段：`Kind`、`Start`、`Duration`、`MaterialId`）：

```json
{
  "Id": "任意唯一串",
  "MaterialId": "对应 materials.json 里的 Id",
  "Kind": "Video",
  "Name": "镜头A",
  "Start": 0,
  "In": 0,
  "Duration": 6,
  "Speed": 1,
  "Volume": 1,
  "Muted": false,
  "Opacity": 1,
  "X": 0,
  "Y": 0,
  "Scale": 1,
  "Rotation": 0,
  "FadeIn": 0,
  "FadeOut": 0,
  "Transition": { "Type": "None", "Duration": 0.5 },
  "Color": { "Brightness": 0, "Contrast": 1, "Saturation": 1, "Temperature": 0 },
  "Text": null,
  "Delogo": null
}
```

字段含义，容易踩坑的几个单独标出来：

- `Kind`：`Video`、`Image`、`Audio`、`Text`。文字片段必须是 `Text`，并且 `MaterialId` 留空。
- `Start`：这条片段在时间线上的起点，单位秒，从 0 开始。
- `In`：从素材内部第几秒开始取。剪头就是把它设成 3。
- `Duration`：这条片段在时间线上占多长，秒。
- `Speed`：倍速，1 为原速，0.25 到 4。改它不会自动改 `Duration`，两个都要自己算对。
- `X`、`Y`：画面偏移，**单位是 1080p 基准像素**，不是当前分辨率像素，也不是比例。内部会按成片高度除以 1080 再换算。
- `Scale`：缩放，1 为原始大小。
- `Rotation`：旋转角度，单位度。
- `Color`：`Brightness` 0 为不变，`Contrast/Saturation` 1 为不变，`Temperature` 0 为不变，范围约 -1 到 1。
- `Transition.Type`：只有 `None` 和 `Dissolve` 两种。
- `Text`：只有文字片段才填，见 3.4。
- `Delogo`：去水印，见 3.5，不需要就写 `null` 或整个字段不写。

### 3.3 materials/materials.json

数组，每个元素是一条素材：

```json
[
  {
    "Id": "素材唯一串",
    "Path": "D:\\素材\\a.mp4",
    "Name": "a.mp4",
    "Duration": 12.5,
    "Width": 1920,
    "Height": 1080,
    "Fps": 30,
    "HasVideo": true,
    "HasAudio": true,
    "Thumb": null
  }
]
```

- `Path`：**绝对路径**，反斜杠要转义成 `\\`。两端必须同机同盘，不支持网络路径。
- `Duration`：素材总时长，秒。片段 `In + Duration` 不能超过它。
- `Width/Height`：素材原始尺寸，画面适配要用。
- `HasVideo/HasAudio`：决定这条素材能不能出画面、有没有声音。图片写 `HasVideo: true`、`HasAudio: false`。
- `Thumb`：可以写 `null`，界面会自己补。

`Id` 只要在同一工程里唯一即可，建议用 32 位十六进制串。

### 3.4 文字片段

```json
"Text": {
  "Content": "标题文字",
  "FontSize": 56,
  "Color": "#FFFFFF",
  "X": 0,
  "Y": 380,
  "Shadow": true
}
```

`FontSize` 按 1080p 基准，`X/Y` 同样是 1080p 基准像素，`Y` 正数往下。中文用系统黑体渲染，不要传字体文件路径。

### 3.5 去水印 Delogo

```json
"Delogo": { "Enabled": true, "X": 0.72, "Y": 0.04, "W": 0.24, "H": 0.12 }
```

**注意：这里的 X/Y/W/H 是 0 到 1 的相对比例，不是像素，和上面的 `Clip.X` 完全不同。**

- `X`、`Y`：水印区域左上角，占画面宽高的比例。
- `W`、`H`：区域宽高，占画面宽高的比例。
- 换算方式：在预览图上量出的像素坐标除以预览图宽高即可。
- 只能做固定区域，水印在画面里移动的做不了。
- 越界会被自动夹到画面内，不会报错。

### 3.6 最小可用工程

只有一条主轨、一个视频片段、4 秒，复制改路径就能跑：

`project.json`

```json
{ "Name": "最小工程", "Width": 1280, "Height": 720, "Fps": 30, "Background": "#000000", "Created": "2026-12-04T22:30:00", "Updated": "2026-12-04T22:30:00" }
```

`timelines/timeline-01.json`

```json
{
  "Id": "tl1", "Name": "时间线 01", "Width": 1280, "Height": 720, "Fps": 30, "Background": "#000000",
  "Tracks": [
    { "Id": "t1", "Type": "Video", "Name": "主轨", "Muted": false, "Hidden": false,
      "Clips": [
        { "Id": "c1", "MaterialId": "m1", "Kind": "Video", "Name": "a", "Start": 0, "In": 0, "Duration": 4,
          "Speed": 1, "Volume": 1, "Muted": false, "Opacity": 1, "X": 0, "Y": 0, "Scale": 1, "Rotation": 0,
          "FadeIn": 0, "FadeOut": 0,
          "Transition": { "Type": "None", "Duration": 0.5 },
          "Color": { "Brightness": 0, "Contrast": 1, "Saturation": 1, "Temperature": 0 },
          "Text": null, "Delogo": null }
      ] }
  ]
}
```

`materials/materials.json`

```json
[ { "Id": "m1", "Path": "D:\\素材\\a.mp4", "Name": "a.mp4", "Duration": 12.5, "Width": 1920, "Height": 1080, "Fps": 30, "HasVideo": true, "HasAudio": true, "Thumb": null } ]
```

## 四、HTTP 接口

### 4.1 启动与端口

```
QuiddreVideo.exe --serve [--port 18923] [--token 口令]
```

- 只监听 `127.0.0.1`，同一个局域网的其他机器访问不到。
- 默认端口 **18923**。端口被占且不是 Quiddre 自己，启动失败，退出码 2。
- `--token` 可选。设了之后所有请求必须带 `X-Quiddre-Token: 口令` 或 `?token=口令`，否则返回 401。
- 停止：`QuiddreVideo.exe --stop`，或调 `POST /shutdown`。

**单实例规则（重要）**：`--serve` 启动时会先探 `/health`。如果端口上已经是 Quiddre，就直接退出，退出码 0，不重复起第二个进程。所以 Agnes 放心地每次启动前都拉一次 `--serve`，不会起出一堆。

**谁开谁关**：Agnes 拉起的，Agnes 退出时调一次 `/shutdown`。用户自己双击打开的界面程序不占这个端口，两者互不影响。

### 4.2 找到 exe

优先级从高到低，命中即用：

1. Agnes 设置里用户手动指定的路径
2. 注册表 `HKCU\Software\Quiddre Video` 的 `ExePath`（Quiddre 每次启动都会写）
3. `%LOCALAPPDATA%\Programs\Quiddre Video\QuiddreVideo.exe`
4. `C:\Program Files\Quiddre Video\QuiddreVideo.exe`
5. `D:\Quiddre Video\QuiddreVideo.exe`

全都找不到，让用户手动指一次，别静默失败。

### 4.3 `GET /health`

```json
{ "ok": true, "name": "Quiddre Video", "version": "1.1.0", "port": 18923,
  "ffmpeg": "D:\\Quiddre Video\\tools\\ffmpeg.exe", "ffmpegOk": true, "uptimeSec": 12, "jobs": 0 }
```

`name` 固定是 `Quiddre Video`，用来确认端口上跑的是自己人。`ffmpegOk` 为 false 说明安装不完整，别往下走。

### 4.4 `POST /scan`

扫描一个目录里的素材，绕过浏览器拿不到本地路径的限制。

```json
{ "dir": "D:\\Agnes\\output", "limit": 200 }
```

返回：

```json
{ "ok": true, "dir": "D:\\Agnes\\output", "count": 2,
  "files": [ { "path": "D:\\Agnes\\output\\a.mp4", "name": "a.mp4", "size": 10485760,
               "modified": "2026-12-04 22:20:11", "kind": "video" } ] }
```

`kind` 取 `video`、`image`、`audio`。按修改时间倒序，只扫当前层，不进子目录。

### 4.5 `POST /project`

一次把素材摆成时间线，不用自己拼 JSON。

```json
{
  "name": "Agnes 剪辑",
  "root": "D:\\工程\\我的.qvid",
  "width": 1920, "height": 1080, "fps": 30,
  "clips": [
    { "path": "D:\\素材\\a.mp4", "start": 0, "duration": 6 },
    { "path": "D:\\素材\\b.jpg", "start": 6, "duration": 4, "track": "main" },
    { "path": "D:\\素材\\c.mp4", "start": 6, "duration": 4, "track": "overlay", "scale": 0.4, "x": 380, "y": -240 },
    { "text": "标题", "start": 1, "duration": 4, "fontSize": 64, "color": "#E8C25C", "y": 300 },
    { "path": "D:\\素材\\a.mp4", "type": "audio", "start": 0, "duration": 10, "volume": 0.8,
      "delogo": { "enabled": true, "x": 0.72, "y": 0.04, "w": 0.24, "h": 0.12 } }
  ]
}
```

`clips` 元素字段都是可选的，规则：

- 有 `path` 就是素材，没 `path` 有 `text` 就是文字。
- `duration` 不写或为 0：视频用素材全长，图片默认 5 秒。
- `track`：`main`（默认）、`overlay`、`audio`、`text`。不写按类型自动放。
- `type`：强制指定 `video`、`image`、`audio`，一般不写。
- `delogo`：见 3.5，比例制。
- `autoLayout`：顶层布尔值。为 `true` 时忽略每个元素的 `start`，按数组顺序首尾相接排到主轨（视频用素材真实时长，图片和文字用各自 `duration`）。不确定素材时长就用它，最省事。
- 其余 `volume`、`speed`、`opacity`、`scale`、`x`、`y`、`rotation`、`fadeIn`、`fadeOut`、`muted` 与工程字段同义。

返回：

```json
{ "ok": true, "projectPath": "D:\\工程\\我的.qvid", "name": "Agnes 剪辑",
  "width": 1920, "height": 1080, "fps": 30, "clips": 5, "length": 12.4,
  "materials": 3, "warnings": [] }
```

`root` 不写就在临时目录建；`root` 已有工程则自动加时间戳后缀，不覆盖。

### 4.6 `POST /open`

```json
{ "projectPath": "D:\\工程\\我的.qvid" }
```

用界面程序打开这个工程，用户接着手动剪。

### 4.7 `POST /render`

```json
{ "projectPath": "D:\\工程\\我的.qvid", "out": "D:\\成片\\我的.mp4",
  "width": 1920, "height": 1080, "sync": false }
```

- `out` 不写就写到临时目录，返回值里给路径。
- `width/height` 不写用工程规格。
- `sync: false`（默认）立即返回 `jobId`，用 `/jobs/{id}` 查进度。
- `sync: true` 一直等到渲染完再返回，适合脚本，最长等 30 分钟。

异步返回：

```json
{ "ok": true, "jobId": "j1_223010", "state": "queued" }
```

### 4.8 `GET /jobs/{id}`

```json
{ "ok": true, "job": { "id": "j1_223010", "state": "running", "progress": 0.37,
  "file": null, "error": null, "total": 12.4, "elapsed": 3.2 } }
```

`state`：`queued`、`running`、`done`、`failed`。`failed` 时看 `error`。
`progress` 是 ffmpeg 实际进度，不是估算。

导出过程中会吃满 CPU，建议 Agnes 在这期间把预览降级或禁用。

### 4.9 `POST /shutdown`

无参数，服务体面退出。Agnes 退出时调一次。

## 五、约束与注意事项

- 两端必须同机同盘，接口只接受绝对路径。
- 同一时刻只建议跑一个导出任务，多个会抢 CPU，进度也会互相拖慢。
- 工程里的素材路径必须是有效的本地文件，缺了会跳过并在 `warnings` 里提示。
- 去水印只支持固定矩形区域。
- ffmpeg 只有 Quiddre 这一份，Agnes 包里不要再打包。