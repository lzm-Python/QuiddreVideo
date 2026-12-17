using System;
using System.Collections.Generic;

namespace Quiddre
{
    /// <summary>左侧面板里"点一下就生效"的条目。文字样式、特效、转场、滤镜共用这一个结构。</summary>
    public class PresetEntry
    {
        public string Name { get; set; }
        public string Desc { get; set; }
        public object Tag { get; set; }
    }

    public static class Presets
    {
        /// <summary>文字样式。Y 是 1080p 下的像素坐标，导出时按时间线分辨率等比换算。</summary>
        public static List<PresetEntry> Texts() => new List<PresetEntry>
        {
            new PresetEntry { Name = "标题", Desc = "大号加粗，居中偏上",
                Tag = new TextSpec { Content = "标题", FontSize = 76, Bold = true, Y = 240, Border = 4, BorderColor = "#000000" } },
            new PresetEntry { Name = "副标题", Desc = "中号字，标题下方",
                Tag = new TextSpec { Content = "副标题", FontSize = 44, Y = 400, Border = 3, BorderColor = "#000000" } },
            new PresetEntry { Name = "字幕条", Desc = "底部小字，带半透明黑底",
                Tag = new TextSpec { Content = "这里打上字幕", FontSize = 32, Y = 900, BgColor = "#000000AA", BgPad = 12 } },
            new PresetEntry { Name = "大字强调", Desc = "超大金字 + 描边",
                Tag = new TextSpec { Content = "重点", FontSize = 118, Bold = true, Y = 430, Color = "#FFD24A", Border = 6, BorderColor = "#000000" } },
            new PresetEntry { Name = "白边空心", Desc = "细字白描边，贴画面左下",
                Tag = new TextSpec { Content = "说明文字", FontSize = 38, X = 60, Y = 940, Border = 2, BorderColor = "#FFFFFF", Color = "#101010" } },
        };

        public static List<PresetEntry> Filters() => new List<PresetEntry>
        {
            new PresetEntry { Name = "原片", Desc = "不加任何调色", Tag = ColorPreset.None },
            new PresetEntry { Name = "清晰", Desc = "对比和锐度略提", Tag = ColorPreset.Clear },
            new PresetEntry { Name = "暖阳", Desc = "偏黄偏暖，肤色讨喜", Tag = ColorPreset.Warm },
            new PresetEntry { Name = "冷调", Desc = "偏青偏蓝，适合夜景", Tag = ColorPreset.Cool },
            new PresetEntry { Name = "电影", Desc = "压高光、降饱和、加反差", Tag = ColorPreset.Cinema },
            new PresetEntry { Name = "黑白", Desc = "去色 + 提对比", Tag = ColorPreset.Mono },
            new PresetEntry { Name = "复古", Desc = "褪色偏黄，老照片感", Tag = ColorPreset.Retro },
            new PresetEntry { Name = "鲜亮", Desc = "高饱和高反差", Tag = ColorPreset.Vivid },
            new PresetEntry { Name = "褪色", Desc = "低饱和、抬黑位", Tag = ColorPreset.Fade },
        };

        public static List<PresetEntry> Transitions() => new List<PresetEntry>
        {
            new PresetEntry { Name = "叠化", Desc = "前后画面互相溶", Tag = TransitionType.Dissolve },
            new PresetEntry { Name = "左滑", Desc = "从右往左推进", Tag = TransitionType.SlideLeft },
            new PresetEntry { Name = "上滑", Desc = "从下往上推进", Tag = TransitionType.SlideUp },
            new PresetEntry { Name = "下滑", Desc = "从上往下推进", Tag = TransitionType.SlideDown },
        };

        /// <summary>特效 = 对选中片段做一次参数改动，所以 Tag 是 Action&lt;Clip&gt;。</summary>
        public static List<PresetEntry> Effects() => new List<PresetEntry>
        {
            new PresetEntry { Name = "慢动作 0.5x", Desc = "时长不变，画面放慢一半", Tag = (Action<Clip>)(c => c.Speed = 0.5) },
            new PresetEntry { Name = "快进 2x", Desc = "时长不变，画面加速一倍", Tag = (Action<Clip>)(c => c.Speed = 2.0) },
            new PresetEntry { Name = "恢复原速", Desc = "速度改回 1x", Tag = (Action<Clip>)(c => c.Speed = 1.0) },
            new PresetEntry { Name = "淡入 0.5s", Desc = "开头 0.5 秒从黑出来", Tag = (Action<Clip>)(c => c.FadeIn = 0.5) },
            new PresetEntry { Name = "淡出 0.5s", Desc = "结尾 0.5 秒到黑", Tag = (Action<Clip>)(c => c.FadeOut = 0.5) },
            new PresetEntry { Name = "放大 1.2x", Desc = "画面放大，可切画中画", Tag = (Action<Clip>)(c => c.Scale = 1.2) },
            new PresetEntry { Name = "缩小 0.85x", Desc = "画面缩小，露出底色", Tag = (Action<Clip>)(c => c.Scale = 0.85) },
            new PresetEntry { Name = "旋转 90°", Desc = "顺时针转 90 度", Tag = (Action<Clip>)(c => c.Rotation = 90) },
            new PresetEntry { Name = "静音", Desc = "这条片段不出声", Tag = (Action<Clip>)(c => c.Muted = true) },
            new PresetEntry { Name = "恢复画面", Desc = "位置、缩放、旋转全部归位", Tag = (Action<Clip>)(c => { c.Scale = 1; c.Rotation = 0; c.X = 0; c.Y = 0; c.Opacity = 1; }) },
        };
    }
}
