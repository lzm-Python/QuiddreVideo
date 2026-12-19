using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json.Serialization;

namespace Quiddre
{
    public enum ClipKind { Video, Image, Audio, Text }

    /// <summary>转场。这一版用"入场"的方式实现：片段开头 d 秒内完成过渡，
    /// 不做时间轴重叠，所以不会打乱后面片段的位置。
    /// 编号只往后加，旧工程里的数字含义不能变。</summary>
    public enum TransitionType
    {
        None = 0, Dissolve = 1, SlideLeft = 2, SlideUp = 3, SlideDown = 4, ZoomIn = 5,
        SlideRight = 6, Whip = 7, Bounce = 8, Diagonal = 9, FadeBlack = 10, FlashWhite = 11
    }

    /// <summary>滤镜预设。枚举值只往后加，别动已有编号，否则旧工程会串味。</summary>
    public enum ColorPreset
    {
        None = 0, Clear = 1, Warm = 2, Cool = 3, Cinema = 4,
        Mono = 5, Retro = 6, Vivid = 7, Fade = 8
    }

    public class MediaItem
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Path { get; set; }
        public string Name { get; set; }
        public double Duration { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public double Fps { get; set; }
        public bool HasVideo { get; set; }
        public bool HasAudio { get; set; }
        public string Thumb { get; set; }

        /// <summary>素材原始文件还在不在。不在的时候界面上要标出来，否则导出黑屏找不到原因。</summary>
        [JsonIgnore]
        public bool Missing => !string.IsNullOrWhiteSpace(Path) && !System.IO.File.Exists(Path);

        [JsonIgnore]
        public string MissingLabel => Missing ? "⚠ 文件缺失" : "";

        public ClipKind Kind
        {
            get
            {
                var ext = System.IO.Path.GetExtension(Path ?? "").ToLowerInvariant();
                if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp" || ext == ".webp" || ext == ".gif")
                    return ClipKind.Image;
                if (!HasVideo) return ClipKind.Audio;
                return ClipKind.Video;
            }
        }
    }

    public class ColorSpec
    {
        public double Brightness { get; set; } = 0;   // -1 ~ 1
        public double Contrast { get; set; } = 1;     // 0.3 ~ 2
        public double Saturation { get; set; } = 1;   // 0 ~ 2.5
        public double Temperature { get; set; } = 0;  // -1 冷 ~ 1 暖
        public double Highlight { get; set; } = 0;    // -1 压高光 ~ 1 提亮高光
        public double Shadow { get; set; } = 0;       // -1 提暗部 ~ 1 压暗部
        public double Sharpen { get; set; } = 0;      // 0 ~ 1
        public double Vignette { get; set; } = 0;     // 0 ~ 1
        public ColorPreset Preset { get; set; } = ColorPreset.None;

        public bool IsDefault => Preset == ColorPreset.None
            && Math.Abs(Brightness) < 0.001 && Math.Abs(Contrast - 1) < 0.001
            && Math.Abs(Saturation - 1) < 0.001 && Math.Abs(Temperature) < 0.001
            && Math.Abs(Highlight) < 0.001 && Math.Abs(Shadow) < 0.001
            && Math.Abs(Sharpen) < 0.001 && Math.Abs(Vignette) < 0.001;
    }

    public class TextSpec
    {
        public string Content { get; set; } = "文字";
        public double FontSize { get; set; } = 56;
        public string Color { get; set; } = "#FFFFFF";
        public double X { get; set; } = 0;
        public double Y { get; set; } = 380;
        public bool Shadow { get; set; } = true;
        public double Border { get; set; } = 0;          // 描边宽度，0 表示不描边
        public string BorderColor { get; set; } = "#000000";
        public string BgColor { get; set; } = "";        // 空表示不加底色条
        public double BgPad { get; set; } = 10;
        public bool Bold { get; set; }
    }

    public class TransitionSpec
    {
        public TransitionType Type { get; set; } = TransitionType.None;
        public double Duration { get; set; } = 0.5;
    }

    /// <summary>
    /// 去水印区域。X/Y/W/H 都是 0–1 的相对比例（相对画面左上角与宽高），
    /// 与素材分辨率无关，这样 Agnes 在预览图上框一下就能直接换算。
    /// </summary>
    public class DelogoSpec
    {
        public bool Enabled { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double W { get; set; }
        public double H { get; set; }
    }

    public class Clip
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string MaterialId { get; set; }
        public ClipKind Kind { get; set; } = ClipKind.Video;
        public string Name { get; set; } = "";
        public double Start { get; set; }
        public double In { get; set; }
        public double Duration { get; set; } = 1;
        public double Speed { get; set; } = 1;
        public double Volume { get; set; } = 1;
        public bool Muted { get; set; }
        public double Opacity { get; set; } = 1;
        public double X { get; set; }
        public double Y { get; set; }
        public double Scale { get; set; } = 1;
        public double Rotation { get; set; }
        public double FadeIn { get; set; }
        public double FadeOut { get; set; }
        /// <summary>声音自己的淡入淡出，跟画面色分开，剪映也是分开的两组。</summary>
        public double AudioFadeIn { get; set; }
        public double AudioFadeOut { get; set; }
        /// <summary>倒放：整段按倒序渲染。ffmpeg 会先把整段读进内存，超过 60 秒的片段会自动跳过。</summary>
        public bool Reverse { get; set; }
        public bool FlipH { get; set; }
        public bool FlipV { get; set; }
        /// <summary>叠加方式：normal / screen / multiply / overlay / softlight / difference / gray。
        /// 只在片段铺满整段渲染区间时生效，其余情况按普通叠加处理。</summary>
        public string Blend { get; set; } = "normal";
        public bool Denoise { get; set; }
        public double Pitch { get; set; } = 0;   // -1 低沉 ~ 1 尖细，0 原声
        public TransitionSpec Transition { get; set; } = new TransitionSpec();
        public ColorSpec Color { get; set; } = new ColorSpec();
        public TextSpec Text { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DelogoSpec Delogo { get; set; }

        [JsonIgnore] public double End => Start + Duration;
        [JsonIgnore] public bool HasVisual => Kind == ClipKind.Video || Kind == ClipKind.Image || Kind == ClipKind.Text;

        /// <summary>老工程反序列化后 Color/Transition 可能是 null，所有读写都走这里。</summary>
        public ColorSpec ColorOr() => Color ??= new ColorSpec();
        public TransitionSpec TransitionOr() => Transition ??= new TransitionSpec();
        public TextSpec TextOr() => Text ??= new TextSpec();

        public Clip Clone() => new Clip
        {
            Id = Guid.NewGuid().ToString("N"), MaterialId = MaterialId, Kind = Kind, Name = Name,
            Start = Start, In = In, Duration = Duration, Speed = Speed, Volume = Volume, Muted = Muted,
            Opacity = Opacity, X = X, Y = Y, Scale = Scale, Rotation = Rotation, FadeIn = FadeIn, FadeOut = FadeOut,
            AudioFadeIn = AudioFadeIn, AudioFadeOut = AudioFadeOut,
            Reverse = Reverse, FlipH = FlipH, FlipV = FlipV, Blend = Blend,
            Denoise = Denoise, Pitch = Pitch,
            Transition = new TransitionSpec { Type = Transition.Type, Duration = Transition.Duration },
            Color = new ColorSpec
            {
                Brightness = Color.Brightness, Contrast = Color.Contrast, Saturation = Color.Saturation,
                Temperature = Color.Temperature, Highlight = Color.Highlight, Shadow = Color.Shadow,
                Sharpen = Color.Sharpen, Vignette = Color.Vignette, Preset = Color.Preset
            },
            Text = Text == null ? null : new TextSpec
            {
                Content = Text.Content, FontSize = Text.FontSize, Color = Text.Color, X = Text.X, Y = Text.Y,
                Shadow = Text.Shadow, Border = Text.Border, BorderColor = Text.BorderColor,
                BgColor = Text.BgColor, BgPad = Text.BgPad, Bold = Text.Bold
            },
            Delogo = Delogo == null ? null : new DelogoSpec { Enabled = Delogo.Enabled, X = Delogo.X, Y = Delogo.Y, W = Delogo.W, H = Delogo.H }
        };
    }

    public enum TrackType { Video, Audio, Text }

    public class Track
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public TrackType Type { get; set; } = TrackType.Video;
        public string Name { get; set; } = "视频 1";
        public bool Muted { get; set; }
        public bool Hidden { get; set; }
        public List<Clip> Clips { get; set; } = new List<Clip>();
        public double Length => Clips.Count == 0 ? 0 : Clips.Max(c => c.End);
    }

    public class TimelineDoc
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "时间线 01";
        public int Width { get; set; } = 1920;
        public int Height { get; set; } = 1080;
        public double Fps { get; set; } = 30;
        public string Background { get; set; } = "#000000";
        public List<Track> Tracks { get; set; } = new List<Track>();
        public double Length => Tracks.Count == 0 ? 0 : Tracks.Max(t => t.Length);

        public static TimelineDoc CreateDefault()
        {
            var doc = new TimelineDoc();
            doc.Tracks.Add(new Track { Type = TrackType.Video, Name = "主轨" });
            doc.Tracks.Add(new Track { Type = TrackType.Video, Name = "叠加轨" });
            doc.Tracks.Add(new Track { Type = TrackType.Audio, Name = "音频" });
            doc.Tracks.Add(new Track { Type = TrackType.Text, Name = "文字" });
            return doc;
        }

        public Clip FindClip(string id)
        {
            foreach (var t in Tracks) foreach (var c in t.Clips) if (c.Id == id) return c;
            return null;
        }

        public Track FindTrackOf(Clip clip) => Tracks.FirstOrDefault(t => t.Clips.Contains(clip));

        /// <summary>把片段按起点重新排一遍，属性面板改数值后调用，防止时间线渲染顺序错乱。</summary>
        public void Normalize()
        {
            foreach (var t in Tracks) t.Clips.Sort((a, b) => a.Start.CompareTo(b.Start));
        }
    }

    public class ProjectDoc
    {
        public string Name { get; set; } = "未命名项目";
        public int Width { get; set; } = 1920;
        public int Height { get; set; } = 1080;
        public double Fps { get; set; } = 30;
        public string Background { get; set; } = "#000000";
        /// <summary>界面主题：dark / light，随工程走，换电脑打开同一工程也一致。</summary>
        public string UiTheme { get; set; }
        public string Created { get; set; } = DateTime.Now.ToString("s");
        public string Updated { get; set; } = DateTime.Now.ToString("s");
    }

    public class AppSettings
    {
        public string FfmpegPath { get; set; }
        public string FontPath { get; set; }
        public string WhisperModel { get; set; }
        public string LastProject { get; set; }
        public double PreviewVolume { get; set; } = 0.8;
        public int CacheDays { get; set; } = 7;
    }
}
