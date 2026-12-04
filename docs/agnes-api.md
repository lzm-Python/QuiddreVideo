# Agnes × Quiddre 对接规格

状态：由 Agnes 侧起草，待 Quiddre 侧确认字段与实现。
版本：草案 v1，2026-12-04。

本文件是对接的唯一依据。两边按这份写，不靠猜源码。

---

## 一、定位

- Agnes 工作台：负责生成（图片、视频、剧本），不打包 ffmpeg，不做剪辑。
- Quiddre Video：唯一持有 ffmpeg 与剪辑内核的一方，负责时间线、渲染、导出、去水印。
- 两边是独立进程，不合并 UI，不做代码层耦合。

对接分两级，按顺序推进：

1. **最小通路（先做）**：Agnes 写 `.qvid` 工程目录 → 启动 `QuiddreVideo.exe --open <目录>`。
2. **HTTP 通路（后做）**：`--serve` 后台监听 `127.0.0.1:18923`，Agnes 直接提交任务并拿结果。

只要第 1 级通了，用户就能用；第 2 级是体验优化，不是前置条件。

---

## 二、最小通路

### 2.1 调用方式

```
QuiddreVideo.exe --open "<工程目录绝对路径>"
```

Quiddre 侧现有逻辑（`App.xaml.cs`）：`args[1] == "--open"` 且目录存在时，把该目录写入 `LastProject`，随后主窗口加载它。

Agnes 侧要求：**该行为不得更改**。允许增加其他参数，但 `--open` 的语义和参数顺序保持原样。

### 2.2 工程目录结构

```
<名字>.qvid/
├─ project.json
├─ timelines/timeline-01.json
├─ materials/materials.json
└─ cache/
   ├─ preview/
   ├─ thumb/
   └─ tmp/txt/
```

`cache/` 三子目录允许为空，Quiddre 打开时会自行 `EnsureDirs()`。Agnes 只需保证三个 JSON 存在且合法。

### 2.3 编码与格式

- 全部 UTF-8 无 BOM。
- JSON 缩进与否不限。
- 枚举一律写字符串，因为 Quiddre 使用 `JsonStringEnumConverter`。写数字会导致反序列化失败。

---

## 三、字段表

### 3.1 project.json

| 字段 | 类型 | 必填 | 说明 |
| --- | --- | --- | --- |
| Name | string | 是 | 工程名，Agnes 用「提示词前 20 字」 |
| Width | int | 是 | 画布宽，与 timeline 一致 |
| Height | int | 是 | 画布高 |
| Fps | double | 是 | 帧率，默认 30 |
| Background | string | 否 | 十六进制色，默认 `#000000` |
| Created | string | 否 | ISO 时间，可空 |
| Updated | string | 否 | ISO 时间，可空 |

### 3.2 materials/materials.json

顶层是数组，元素为 MediaItem：

| 字段 | 类型 | 必填 | 说明 |
| --- | --- | --- | --- |
| Id | string | 是 | 32 位无连字符 GUID，clip 靠它关联 |
| Path | string | 是 | 素材绝对路径，可含中文 |
| Name | string | 否 | 显示名 |
| Duration | double | 是 | 秒。图片给 5，视频给真实时长 |
| Width | int | 否 | 像素 |
| Height | int | 否 | 像素 |
| Fps | double | 否 | 视频帧率 |
| HasVideo | bool | 是 | 图片为 false，视频为 true |
| HasAudio | bool | 否 | 无音轨写 false |
| Thumb | string | 否 | 缩略图路径，可空；空则界面不显示小图，不影响功能 |

**不要写 `Kind`。** 它是只读计算属性，由 `Path` 扩展名与 `HasVideo` 推导；写进去会被忽略，但会误导后续维护者。

### 3.3 timelines/timeline-01.json

TimelineDoc：

| 字段 | 类型 | 必填 | 说明 |
| --- | --- | --- | --- |
| Id | string | 是 | GUID |
| Name | string | 否 | 默认「时间线 01」 |
| Width / Height | int | 是 | 与 project.json 一致 |
| Fps | double | 是 | 与 project.json 一致 |
| Background | string | 否 | 默认 `#000000` |
| Tracks | array | 是 | 至少一条视频轨 |

Track：

| 字段 | 类型 | 必填 | 说明 |
| --- | --- | --- | --- |
| Id | string | 是 | GUID |
| Type | string | 是 | `Video` / `Audio` / `Text`，只这三个值 |
| Name | string | 否 | 如「主轨」 |
| Muted | bool | 否 | 默认 false |
| Hidden | bool | 否 | 默认 false |
| Clips | array | 是 | 可为空数组 |

Clip：

| 字段 | 类型 | 必填 | 说明 |
| --- | --- | --- | --- |
| Id | string | 是 | GUID |
| MaterialId | string | 是 | 指向 materials 里的 Id；文字片段可空 |
| Kind | string | 是 | `Video` / `Image` / `Audio` / `Text` |
| Name | string | 否 | 显示名 |
| Start | double | 是 | 在时间线上的起点，秒 |
| In | double | 否 | 素材内起点，秒，默认 0 |
| Duration | double | 是 | 片段时长，秒 |
| Speed | double | 否 | 默认 1 |
| Volume | double | 否 | 默认 1 |
| Muted | bool | 否 | 默认 false |
| Opacity | double | 否 | 默认 1 |
| X / Y | double | 否 | 平移，像素，默认 0 |
| Scale | double | 否 | 默认 1 |
| Rotation | double | 否 | 角度，默认 0 |
| FadeIn / FadeOut | double | 否 | 秒，默认 0 |
| Transition | object | 否 | `{Type,Duration}`，Type 为 `None`/`Dissolve` |
| Color | object | 否 | `{Brightness,Contrast,Saturation,Temperature}`，默认 0/1/1/0 |
| Text | object | 否 | 仅文字片段需要，`{Content,FontSize,Color,X,Y,Shadow}` |
| Delogo | object | 否 | 去水印，见第四节 |

**不要写 `End`。** 它是 `[JsonIgnore]` 计算属性。

---

## 四、Delogo（去水印）

Clip 增加一个可选对象：

```json
"Delogo": { "Enabled": true, "X": 120, "Y": 40, "W": 200, "H": 80 }
```

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| Enabled | bool | 关掉时其余值保留但不生效 |
| X / Y | int | 左上角，像素，相对画面左上 |
| W / H | int | 宽高，像素 |

约束：

- 坐标以**画布分辨率**为准，不是素材原始分辨率。素材缩放后再换算。
- W、H 小于 4 视为无效，忽略该 Delogo。
- 只支持静止矩形。画面里移动的水印不在支持范围，Agnes 侧不提供「自动跟踪」入口。
- 实现走 ffmpeg `delogo` 滤镜，`x`/`y`/`w`/`h` 直接映射。ffmpeg 4.1 已内置，不需要升级。

**版本要求：`Delogo` 从 Quiddre `v1.1.0` 起生效。** `v1.0.0` 不认这个字段，Agnes 在检测到低版本时不显示去水印入口。

---

## 五、容忍度（必须写进实现）

1. **未知字段一律忽略，不得抛异常。** 两端都要保证。C# 侧 `JsonSerializerOptions` 不要开 `UnmappedMemberHandling.Disallow`。
2. 缺省字段用默认值补齐，不得因为缺 `Thumb`、`Background` 就拒绝打开。
3. `Tracks` 为空时按 `TimelineDoc.CreateDefault()` 补四条轨，而不是崩溃。
4. `Duration <= 0` 的素材按 5 秒处理。

这条是硬约束。Agnes 会先写 `Delogo`、以后还会写新字段；任何一个新字段导致工程打不开，都是不可接受的回归。

---

## 六、exe 定位优先级

Agnes 找 `QuiddreVideo.exe` 按下列顺序，命中即停：

1. Agnes 设置里用户手动指定的路径。
2. 注册表 `HKCU\Software\Quiddre\Video` 的 `InstallPath`（Quiddre 安装版写入）。
3. 固定目录 `%LOCALAPPDATA%\Quiddre Video\QuiddreVideo.exe`。
4. 兼容老路径 `D:\Quiddre Video\QuiddreVideo.exe`。
5. 全找不到：Agnes 显示「未安装剪辑组件」，给下载链接 `https://github.com/lzm-Python/QuiddreVideo/releases/latest`，不报错。

Quiddre 侧需要做的：安装版写入上述注册表键；绿色版至少保证落在第 3 或第 4 条路径之一。

---

## 七、HTTP 通路（后置）

端口 `127.0.0.1:18923`，仅本机。启动参数 `--serve` 进入无界面模式。

### 7.1 接口

`GET /health`

```json
{ "ok": true, "version": "1.1.0", "ffmpeg": true }
```

`POST /project`

请求：

```json
{ "name": "猫咪做饭", "width": 1080, "height": 1920, "fps": 30,
  "files": [ { "path": "C:\\...\\a.mp4", "duration": 5.0, "kind": "Video" } ] }
```

响应：

```json
{ "projectPath": "C:\\...\\猫咪做饭.qvid" }
```

`POST /render`

请求：

```json
{ "projectPath": "C:\\...\\猫咪做饭.qvid", "width": 1080, "height": 1920, "fps": 30, "crf": 20 }
```

响应：

```json
{ "jobId": "a1b2c3" }
```

`GET /jobs/{jobId}`

```json
{ "state": "running", "progress": 37, "output": null, "error": null }
```

`state` 取 `running` / `done` / `failed`。`progress` 取 0–100 整数，来源必须是 ffmpeg 的 `-progress` 输出，不得自行估算。

### 7.2 错误格式

所有非 2xx 统一：

```json
{ "error": { "code": "PROJECT_NOT_FOUND", "message": "工程目录不存在" } }
```

不得只回状态码。

### 7.3 端口单实例规则

1. `--serve` 启动时先探 `GET /health`。已有实例在跑，则本进程不监听，直接退出码 0，并把已有实例的窗口叫出来。
2. 用户双击打开界面（非 `--serve`）时，同样先探。已被占用则不重复绑定，正常显示界面，渲染走本进程自己的 filter graph，不受影响。
3. 后台进程的生命周期归**启动它的一方**。Agnes 拉起的，Agnes 退出时关闭；用户手动启动的，用户关。
4. 后台进程空闲 30 分钟自动退出，避免长期驻留。

### 7.4 鉴权

可选头部 `X-Agnes-Token`。默认不校验；开启后在首次配对时生成随机串，存在 `%APPDATA%\Quiddre Video\agnes.token`，Agnes 读取同文件。

---

## 八、分工与顺序

| 步骤 | 负责 | 产出 |
| --- | --- | --- |
| 1 | Quiddre | 出 `v1.1.0`：Delogo 渲染 + 注册表写入 + 未知字段忽略 |
| 2 | Agnes | 「去剪辑」按钮 + `.qvid` 生成器 + exe 定位探测 |
| 3 | 双方 | 用最小通路联调，确认工程能打开、能导出 |
| 4 | Quiddre | `/health` `/project` `/render` `/jobs` 上线 |
| 5 | Agnes | 切到 HTTP 通路，保留 `--open` 兜底 |

第 1 步不做完，Agnes 5.0 不显示去水印入口。
