using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json.Serialization;

namespace Quiddre
{
    public enum ClipKind { Video, Image, Audio, Text }

    public enum TransitionType { None, Dissolve }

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
        public double Brightness { get; set; } = 0;
        public double Contrast { get; set; } = 1;
        public double Saturation { get; set; } = 1;
        public double Temperature { get; set; } = 0;

        public bool IsDefault => Math.Abs(Brightness) < 0.001 && Math.Abs(Contrast - 1) < 0.001
            && Math.Abs(Saturation - 1) < 0.001 && Math.Abs(Temperature) < 0.001;
    }

    public class TextSpec
    {
        public string Content { get; set; } = "文字";
        public double FontSize { get; set; } = 56;
        public string Color { get; set; } = "#FFFFFF";
        public double X { get; set; } = 0;
        public double Y { get; set; } = 380;
        public bool Shadow { get; set; } = true;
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
        public TransitionSpec Transition { get; set; } = new TransitionSpec();
        public ColorSpec Color { get; set; } = new ColorSpec();
        public TextSpec Text { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DelogoSpec Delogo { get; set; }

        [JsonIgnore] public double End => Start + Duration;
        [JsonIgnore] public bool HasVisual => Kind == ClipKind.Video || Kind == ClipKind.Image || Kind == ClipKind.Text;
        public Clip Clone() => new Clip
        {
            Id = Guid.NewGuid().ToString("N"), MaterialId = MaterialId, Kind = Kind, Name = Name,
            Start = Start, In = In, Duration = Duration, Speed = Speed, Volume = Volume, Muted = Muted,
            Opacity = Opacity, X = X, Y = Y, Scale = Scale, Rotation = Rotation, FadeIn = FadeIn, FadeOut = FadeOut,
            Transition = new TransitionSpec { Type = Transition.Type, Duration = Transition.Duration },
            Color = new ColorSpec { Brightness = Color.Brightness, Contrast = Color.Contrast, Saturation = Color.Saturation, Temperature = Color.Temperature },
            Text = Text == null ? null : new TextSpec { Content = Text.Content, FontSize = Text.FontSize, Color = Text.Color, X = Text.X, Y = Text.Y, Shadow = Text.Shadow },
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
    }

    public class ProjectDoc
    {
        public string Name { get; set; } = "未命名项目";
        public int Width { get; set; } = 1920;
        public int Height { get; set; } = 1080;
        public double Fps { get; set; } = 30;
        public string Background { get; set; } = "#000000";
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
