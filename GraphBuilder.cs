using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Quiddre
{
    public class RenderPlan
    {
        public List<string> Args = new List<string>();
        public bool HasAudio;
        public double Duration;
    }

    public static class GraphBuilder
    {
        static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary>滤镜预设，返回接在调色链里的片段。都为 yuv 域可用的滤镜。</summary>
        static string PresetChain(ColorPreset p)
        {
            switch (p)
            {
                case ColorPreset.Clear:  return ",eq=contrast=1.06:saturation=1.10,unsharp=5:5:0.5";
                case ColorPreset.Warm:   return ",colorbalance=rs=0.10:gs=0.02:bs=-0.10,eq=saturation=1.08";
                case ColorPreset.Cool:   return ",colorbalance=rs=-0.10:gs=0.00:bs=0.12,eq=saturation=1.05";
                case ColorPreset.Cinema: return ",curves=master='0/0 0.25/0.20 0.75/0.80 1/1',eq=contrast=1.12:saturation=0.92";
                case ColorPreset.Mono:   return ",hue=s=0,eq=contrast=1.10";
                case ColorPreset.Retro:  return ",curves=master='0/0.06 0.5/0.52 1/0.94',eq=saturation=0.78:contrast=1.04,colorbalance=rs=0.06:bs=-0.05";
                case ColorPreset.Vivid:  return ",eq=saturation=1.35:contrast=1.12";
                case ColorPreset.Fade:   return ",curves=master='0/0.10 1/0.92',eq=saturation=0.85";
                default: return "";
            }
        }

        /// <summary>高光/阴影用一条 master 曲线做，两端各拉一点，比 eq 单点调亮自然。</summary>
        static string ToneCurve(double hi, double sh)
        {
            if (Math.Abs(hi) < 0.01 && Math.Abs(sh) < 0.01) return "";
            double y0  = Math.Max(0, Math.Min(1, 0 + sh * 0.10));
            double y25 = Math.Max(0, Math.Min(1, 0.25 + sh * 0.09 + hi * 0.02));
            double y50 = Math.Max(0, Math.Min(1, 0.50 + hi * 0.03));
            double y75 = Math.Max(0, Math.Min(1, 0.75 + hi * 0.09));
            double y100 = Math.Max(0, Math.Min(1, 1 + hi * 0.05));
            return $",curves=master='0/{N(y0)} 0.25/{N(y25)} 0.5/{N(y50)} 0.75/{N(y75)} 1/{N(y100)}'";
        }

        public static RenderPlan Build(ProjectContext ctx, double t0, double t1, int outW, int outH,
            bool preview, string outputPath, string workDir, bool still = false)
        {
            var doc = ctx.Timeline;
            var plan = new RenderPlan { Duration = Math.Max(0.05, t1 - t0) };
            var args = plan.Args;
            var filters = new List<string>();
            int idx = 0;

            // 记录轨道序号：轨道越靠后越在上层，排序必须带上它，否则跨轨片的叠放次序会被开始时间打乱
            var videoClips = new List<(int input, Clip clip, double vs, double ve, int layer)>();
            var audioClips = new List<(int input, Clip clip, double vs, double ve)>();
            var textClips = new List<(Clip clip, double vs, double ve, int layer)>();
            var scaleFactor = outH / 1080.0;

            int layer = 0;
            foreach (var track in doc.Tracks)
            {
                int myLayer = layer++;
                if (track.Hidden) continue;
                foreach (var clip in track.Clips.OrderBy(c => c.Start))
                {
                    var vs = Math.Max(clip.Start, t0);
                    var ve = Math.Min(clip.End, t1);
                    if (ve <= vs + 0.001) continue;
                    if (clip.Kind == ClipKind.Text)
                    {
                        if (track.Type == TrackType.Text || track.Type == TrackType.Video)
                            textClips.Add((clip, vs, ve, myLayer));
                        continue;
                    }
                    var mat = ctx.FindMaterial(clip.MaterialId);
                    if (mat == null || !File.Exists(mat.Path)) continue;
                    var srcOffset = clip.In + (vs - clip.Start) * Math.Max(0.1, clip.Speed);
                    var srcDur = Math.Max(0.05, (ve - vs) * Math.Max(0.1, clip.Speed));
                    if (mat.Kind == ClipKind.Image)
                    {
                        args.Add("-loop"); args.Add("1");
                        args.Add("-framerate"); args.Add(N(doc.Fps));
                        args.Add("-t"); args.Add(N(ve - vs));
                        args.Add("-i"); args.Add(mat.Path);
                    }
                    else
                    {
                        args.Add("-ss"); args.Add(N(srcOffset));
                        args.Add("-t"); args.Add(N(srcDur));
                        args.Add("-i"); args.Add(mat.Path);
                    }
                    if (clip.HasVisual && mat.HasVideo) videoClips.Add((idx, clip, vs, ve, myLayer));
                    if (mat.HasAudio && !clip.Muted && track.Type != TrackType.Text && clip.Volume > 0.001
                        && !(track.Type == TrackType.Video && clip.Muted))
                        audioClips.Add((idx, clip, vs, ve));
                    idx++;
                }
            }

            var dur = plan.Duration;
            filters.Add($"color=c={doc.Background.Replace("#", "0x")}:s={outW}x{outH}:r={N(doc.Fps)}:d={N(dur)},format=rgba[base0]");
            var cur = "base0";

            // ---- 画面：按 (轨道层级, 开始时间) 叠放 ----
            var overlayIndex = 0;
            foreach (var vc in videoClips.OrderBy(v => v.layer).ThenBy(v => v.clip.Start))
            {
                var clip = vc.clip;
                var mat = ctx.FindMaterial(clip.MaterialId);
                var mw = mat.Width > 0 ? mat.Width : outW;
                var mh = mat.Height > 0 ? mat.Height : outH;
                var fit = Math.Min((double)outW / mw, (double)outH / mh) * Math.Max(0.01, clip.Scale);
                var tw = Math.Max(2, (int)Math.Round(mw * fit));
                var th = Math.Max(2, (int)Math.Round(mh * fit));
                if (tw % 2 == 1) tw++;
                if (th % 2 == 1) th++;

                var sb = new StringBuilder();
                sb.Append($"[{vc.input}:v]fps={N(doc.Fps)},scale={tw}:{th}:flags=bicubic");

                var dl = clip.Delogo;
                if (dl != null && dl.Enabled && dl.W > 0.001 && dl.H > 0.001)
                {
                    // delogo 要求整块区域落在画面内侧：x、y 至少为 1，右边和下边至少留 1 像素，
                    // 否则 ffmpeg 报 "Logo area is outside of the frame" 并整条命令失败。
                    int dx = (int)Math.Round(Math.Max(0, Math.Min(1, dl.X)) * tw);
                    int dy = (int)Math.Round(Math.Max(0, Math.Min(1, dl.Y)) * th);
                    int dw = (int)Math.Round(Math.Max(0.002, Math.Min(1, dl.W)) * tw);
                    int dh = (int)Math.Round(Math.Max(0.002, Math.Min(1, dl.H)) * th);
                    if (dx < 1) dx = 1;
                    if (dy < 1) dy = 1;
                    if (dx > tw - 3) dx = Math.Max(1, tw - 3);
                    if (dy > th - 3) dy = Math.Max(1, th - 3);
                    if (dw < 2) dw = 2;
                    if (dh < 2) dh = 2;
                    if (dx + dw > tw - 1) dw = tw - 1 - dx;
                    if (dy + dh > th - 1) dh = th - 1 - dy;
                    if (dw < 2) dw = 2;
                    if (dh < 2) dh = 2;
                    sb.Append($",delogo=x={dx}:y={dy}:w={dw}:h={dh}");
                }

                var c = clip.ColorOr();
                sb.Append(PresetChain(c.Preset));
                if (Math.Abs(c.Brightness) > 0.001 || Math.Abs(c.Contrast - 1) > 0.001 || Math.Abs(c.Saturation - 1) > 0.001)
                    sb.Append($",eq=brightness={N(c.Brightness)}:contrast={N(c.Contrast)}:saturation={N(c.Saturation)}");
                if (Math.Abs(c.Temperature) > 0.001)
                    sb.Append($",colorbalance=rs={N(c.Temperature * 0.3)}:bs={N(-c.Temperature * 0.3)}");
                sb.Append(ToneCurve(c.Highlight, c.Shadow));
                if (c.Sharpen > 0.01)
                    sb.Append($",unsharp=5:5:{N(Math.Min(1.5, c.Sharpen * 1.5))}");
                if (c.Vignette > 0.01)
                    sb.Append($",vignette=angle={N(0.628 + Math.Min(1, c.Vignette) * 0.55)}");

                sb.Append(",format=rgba");
                if (Math.Abs(clip.Rotation) > 0.01)
                    sb.Append($",rotate={N(clip.Rotation)}*PI/180:fillcolor=black@0");
                sb.Append($",setpts=(PTS-STARTPTS)/{N(Math.Max(0.1, clip.Speed))}+{N(vc.vs - t0)}/TB");

                var tr = clip.TransitionOr();
                var transDur = 0.0;
                if (tr.Type != TransitionType.None) transDur = Math.Max(0, Math.Min(tr.Duration, (vc.ve - vc.vs) * 0.9));

                var fadeIn = Math.Max(clip.FadeIn, tr.Type == TransitionType.Dissolve ? transDur : 0);
                // 滑动类转场也带一个短淡入，避免边缘硬切时露出黑底
                if (tr.Type == TransitionType.SlideLeft || tr.Type == TransitionType.SlideUp || tr.Type == TransitionType.SlideDown)
                    fadeIn = Math.Max(fadeIn, transDur * 0.45);
                if (tr.Type == TransitionType.ZoomIn)
                    fadeIn = Math.Max(fadeIn, transDur);
                // 抽帧/局部渲染时 t0 > 0，淡入淡出要按"还剩多少"重算，st 不能给负数
                // 单帧图不套淡入淡出：静帧是用来定位画面的，全黑没法看
                if (still) fadeIn = 0;
                if (fadeIn > 0.01)
                {
                    var st = clip.Start - t0;
                    var d = fadeIn;
                    if (st < 0) { d += st; st = 0; }
                    if (d > 0.01) sb.Append($",fade=t=in:st={N(st)}:d={N(d)}:alpha=1");
                }
                if (!still && clip.FadeOut > 0.01)
                {
                    var st = clip.End - t0 - clip.FadeOut;
                    var d = clip.FadeOut;
                    if (st < 0) { d += st; st = 0; }
                    if (d > 0.01) sb.Append($",fade=t=out:st={N(st)}:d={N(d)}:alpha=1");
                }
                var op = Math.Max(0.0, Math.Min(1.0, clip.Opacity));
                if (op < 0.999) sb.Append($",colorchannelmixer=aa={N(op)}");

                var label = $"v{vc.input}";
                sb.Append($"[{label}]");
                filters.Add(sb.ToString());

                // overlay 位置：基础居中偏移 + 转场位移（表达式随时间衰减到 0）
                var ox = (int)Math.Round(clip.X * scaleFactor);
                var oy = (int)Math.Round(clip.Y * scaleFactor);
                string xExpr = $"(main_w-overlay_w)/2+{ox}";
                string yExpr = $"(main_h-overlay_h)/2+{oy}";
                if (transDur > 0.02)
                {
                    var ts = clip.Start - t0;
                    switch (tr.Type)
                    {
                        case TransitionType.SlideLeft:
                            xExpr += $"+if(lt(t,{N(ts + transDur)}),{outW}*(1-(t-{N(ts)})/{N(transDur)}),0)";
                            break;
                        case TransitionType.SlideUp:
                            yExpr += $"+if(lt(t,{N(ts + transDur)}),{outH}*(1-(t-{N(ts)})/{N(transDur)}),0)";
                            break;
                        case TransitionType.SlideDown:
                            yExpr += $"-if(lt(t,{N(ts + transDur)}),{outH}*(1-(t-{N(ts)})/{N(transDur)}),0)";
                            break;
                    }
                }

                var outLabel = $"base{++overlayIndex}";
                filters.Add($"[{cur}][{label}]overlay=x='{xExpr}':y='{yExpr}':enable='between(t,{N(vc.vs - t0)},{N(vc.ve - t0)})':eof_action=pass[{outLabel}]");
                cur = outLabel;
            }

            // ---- 文字：上层轨道的字压在下面轨道的字之上 ----
            foreach (var tc in textClips.OrderBy(t => t.layer).ThenBy(t => t.clip.Start))
            {
                var clip = tc.clip;
                var spec = clip.TextOr();
                var txtFile = Path.Combine(ctx.TxtDir, clip.Id + ".txt");
                Directory.CreateDirectory(ctx.TxtDir);
                File.WriteAllText(txtFile, spec.Content ?? "", new UTF8Encoding(false));
                var rel = Path.Combine("tmp", "txt", clip.Id + ".txt").Replace('\\', '/');

                var fontPart = string.IsNullOrWhiteSpace(Settings.Current.FontPath)
                    ? "font='Microsoft YaHei'"
                    : $"fontfile='{EscPath(Settings.Current.FontPath)}'";
                var size = Math.Max(8, (int)Math.Round(spec.FontSize * scaleFactor));
                var color = (spec.Color ?? "#FFFFFF").Replace("#", "0x");
                var x = (int)Math.Round(spec.X * scaleFactor);
                var y = (int)Math.Round(spec.Y * scaleFactor);

                var extras = new StringBuilder();
                if (spec.Shadow) extras.Append(":shadowx=2:shadowy=2:shadowcolor=black@0.55");
                if (spec.Border > 0.01)
                    extras.Append($":borderw={(int)Math.Max(1, Math.Round(spec.Border * scaleFactor))}:bordercolor={(spec.BorderColor ?? "#000000").Replace("#", "0x")}");
                else if (spec.Bold)
                    extras.Append($":borderw={(int)Math.Max(1, Math.Round(2 * scaleFactor))}:bordercolor={(spec.Color ?? "#FFFFFF").Replace("#", "0x")}");
                if (!string.IsNullOrWhiteSpace(spec.BgColor))
                    extras.Append($":box=1:boxcolor={spec.BgColor.Replace("#", "0x")}@0.72:boxborderw={(int)Math.Max(2, Math.Round(spec.BgPad * scaleFactor))}");

                var outLabel = $"txt{clip.Id.Substring(0, 6)}";
                filters.Add($"[{cur}]drawtext=textfile='{rel}':{fontPart}:fontsize={size}:fontcolor={color}{extras}" +
                            $":x='(w-text_w)/2+{x}':y='(h-text_h)/2+{y}':enable='between(t,{N(tc.vs - t0)},{N(tc.ve - t0)})'[{outLabel}]");
                cur = outLabel;
            }

            // ---- 音频 ----
            var audioLabels = new List<string>();
            // 只出单帧图时（still）完全不做音频链，否则 ffmpeg 会报 "unconnected output"
            foreach (var ac in still ? Enumerable.Empty<(int input, Clip clip, double vs, double ve)>() : audioClips.OrderBy(a => a.clip.Start))
            {
                var clip = ac.clip;
                var sb = new StringBuilder();
                sb.Append($"[{ac.input}:a]aresample=48000,aformat=sample_fmts=fltp:channel_layouts=stereo");

                if (clip.Denoise)
                    sb.Append(",afftdn=nf=-25");

                if (Math.Abs(clip.Pitch) > 0.01)
                {
                    // 变声：改采样率让音调变化，再用 atempo 把时长拉回来
                    var p = Math.Pow(2, Math.Max(-1, Math.Min(1, clip.Pitch)));
                    sb.Append($",asetrate={N(48000 * p)},aresample=48000,atempo={N(1 / p)}");
                }

                var sp = Math.Max(0.1, clip.Speed);
                if (Math.Abs(sp - 1) > 0.01)
                {
                    if (sp >= 0.5 && sp <= 2.0) sb.Append($",atempo={N(sp)}");
                    else if (sp < 0.5) sb.Append($",atempo=0.5,atempo={N(sp / 0.5)}");
                    else sb.Append($",atempo=2.0,atempo={N(sp / 2.0)}");
                }

                sb.Append($",volume={N(Math.Max(0, Math.Min(4, clip.Volume)))}");
                if (clip.FadeIn > 0.01) sb.Append($",afade=t=in:st=0:d={N(clip.FadeIn)}");
                if (clip.FadeOut > 0.01) sb.Append($",afade=t=out:st={N(Math.Max(0, ac.ve - ac.vs - clip.FadeOut))}:d={N(clip.FadeOut)}");

                var delayMs = Math.Max(0, (int)Math.Round((ac.vs - t0) * 1000));
                sb.Append($",adelay={delayMs}|{delayMs}");
                // 补静音到无限长，让每一路的长度都一致，amix 就不会中途重算权重
                sb.Append(",apad");

                var label = $"a{ac.input}";
                sb.Append($"[{label}]");
                filters.Add(sb.ToString());
                audioLabels.Add(label);
            }

            if (audioLabels.Count == 1)
            {
                filters.Add($"[{audioLabels[0]}]aresample=48000[aout]");
                plan.HasAudio = true;
            }
            else if (audioLabels.Count > 1)
            {
                // 这版 ffmpeg 的 amix 没有 normalize 参数，默认会把每路除以输入数；
                // 所以后面统一乘回来，保证多轨不比单轨小声。
                filters.Add($"{string.Concat(audioLabels.Select(l => "[" + l + "]"))}amix=inputs={audioLabels.Count}" +
                            $":duration=longest:dropout_transition=0,volume={audioLabels.Count},aresample=48000[aout]");
                plan.HasAudio = true;
            }

            args.Add("-filter_complex");
            args.Add(string.Join(";", filters));
            args.Add("-map"); args.Add("[" + cur + "]");
            if (plan.HasAudio && !still) { args.Add("-map"); args.Add("[aout]"); }

            if (still)
            {
                // 只出一张图（预览抽帧用），编码器交给 ffmpeg 按扩展名自动选
                args.AddRange(new[] { "-frames:v", "1", "-update", "1", "-y", outputPath });
                return plan;
            }

            if (preview)
                args.AddRange(new[] { "-c:v", "libx264", "-preset", "ultrafast", "-crf", "30", "-pix_fmt", "yuv420p", "-g", "60" });
            else
                args.AddRange(new[] { "-c:v", "libx264", "-preset", "medium", "-crf", "18", "-pix_fmt", "yuv420p" });

            if (plan.HasAudio) args.AddRange(new[] { "-c:a", "aac", "-b:a", preview ? "96k" : "192k" });
            args.AddRange(new[] { "-movflags", "+faststart", "-t", N(dur), "-y", outputPath });
            return plan;
        }

        static string EscPath(string p)
        {
            if (string.IsNullOrWhiteSpace(p)) return "";
            return p.Replace("\\", "/").Replace(":", "\\:");
        }
    }
}
