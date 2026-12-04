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

        public static RenderPlan Build(ProjectContext ctx, double t0, double t1, int outW, int outH, bool preview, string outputPath, string workDir)
        {
            var doc = ctx.Timeline;
            var plan = new RenderPlan { Duration = Math.Max(0.05, t1 - t0) };
            var args = plan.Args;
            var filters = new List<string>();
            var inputs = new StringBuilder();
            int idx = 0;
            var videoClips = new List<(int input, Clip clip, double vs, double ve)>();
            var audioClips = new List<(int input, Clip clip, double vs, double ve)>();
            var textClips = new List<(Clip clip, double vs, double ve)>();
            var scaleFactor = outH / 1080.0;

            foreach (var track in doc.Tracks)
            {
                if (track.Hidden) continue;
                foreach (var clip in track.Clips.OrderBy(c => c.Start))
                {
                    var vs = Math.Max(clip.Start, t0);
                    var ve = Math.Min(clip.End, t1);
                    if (ve <= vs + 0.001) continue;
                    if (clip.Kind == ClipKind.Text)
                    {
                        if (track.Type == TrackType.Text || track.Type == TrackType.Video) textClips.Add((clip, vs, ve));
                        continue;
                    }
                    var mat = ctx.FindMaterial(clip.MaterialId);
                    if (mat == null || !File.Exists(mat.Path)) continue;
                    if (preview && mat.Kind == ClipKind.Video && mat.Path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)) { }
                    var srcOffset = clip.In + (vs - clip.Start) * Math.Max(0.1, clip.Speed);
                    var srcDur = (ve - vs) * Math.Max(0.1, clip.Speed);
                    srcDur = Math.Max(0.05, srcDur);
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
                    if (clip.HasVisual && mat.HasVideo) videoClips.Add((idx, clip, vs, ve));
                    if (mat.HasAudio && !clip.Muted && track.Type != TrackType.Text && clip.Volume > 0.001) audioClips.Add((idx, clip, vs, ve));
                    idx++;
                }
            }

            var dur = plan.Duration;
            filters.Add($"color=c={doc.Background.Replace("#", "0x")}:s={outW}x{outH}:r={N(doc.Fps)}:d={N(dur)},format=rgba[base0]");
            var cur = "base0";

            foreach (var vc in videoClips.OrderBy(v => v.clip.Start))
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
                sb.Append(",format=rgba");
                var c = clip.Color ?? new ColorSpec();
                if (!c.IsDefault)
                {
                    sb.Append($",eq=brightness={N(c.Brightness)}:contrast={N(c.Contrast)}:saturation={N(c.Saturation)}");
                }
                if (Math.Abs(clip.Color.Temperature) > 0.001)
                {
                    var warm = clip.Color?.Temperature ?? 0;
                    sb.Append($",colorbalance=rs={N(warm * 0.3)}:bs={N(-warm * 0.3)}");
                }
                if (Math.Abs(clip.Rotation) > 0.01)
                    sb.Append($",rotate={N(clip.Rotation)}*PI/180:fillcolor=black@0");
                sb.Append($",setpts=(PTS-STARTPTS)/{N(Math.Max(0.1, clip.Speed))}+{N(vc.vs - t0)}/TB");
                var fadeIn = Math.Max(clip.FadeIn, clip.Transition?.Type == TransitionType.Dissolve ? clip.Transition.Duration : 0);
                if (fadeIn > 0.01)
                    sb.Append($",fade=t=in:st={N(vc.vs - t0)}:d={N(fadeIn)}:alpha=1");
                if (clip.FadeOut > 0.01)
                    sb.Append($",fade=t=out:st={N(vc.ve - t0 - clip.FadeOut)}:d={N(clip.FadeOut)}:alpha=1");
                var op = Math.Max(0.0, Math.Min(1.0, clip.Opacity));
                if (op < 0.999) sb.Append($",colorchannelmixer=aa={N(op)}");
                var label = $"v{vc.input}";
                sb.Append($"[{label}]");
                filters.Add(sb.ToString());

                var ox = (int)Math.Round(clip.X * scaleFactor);
                var oy = (int)Math.Round(clip.Y * scaleFactor);
                var outLabel = $"base{vc.input + 1}";
                filters.Add($"[{cur}][{label}]overlay=x='(main_w-overlay_w)/2+{ox}':y='(main_h-overlay_h)/2+{oy}':enable='between(t,{N(vc.vs - t0)},{N(vc.ve - t0)})':eof_action=pass[{outLabel}]");
                cur = outLabel;
            }

            foreach (var tc in textClips.OrderByDescending(t => t.clip.Start))
            {
                var clip = tc.clip;
                var spec = clip.Text ?? new TextSpec();
                var txtFile = Path.Combine(ctx.TxtDir, clip.Id + ".txt");
                File.WriteAllText(txtFile, spec.Content ?? "", new UTF8Encoding(false));
                var rel = Path.Combine("tmp", "txt", clip.Id + ".txt").Replace('\\', '/');
                var font = EscPath(Settings.Current.FontPath);
                var size = Math.Max(8, (int)Math.Round(spec.FontSize * scaleFactor));
                var color = (spec.Color ?? "#FFFFFF").Replace("#", "0x");
                var x = (int)Math.Round(spec.X * scaleFactor);
                var y = (int)Math.Round(spec.Y * scaleFactor);
                var shadow = spec.Shadow ? ":borderw=2:bordercolor=black@0.55" : "";
                var outLabel = $"txt{clip.Id.Substring(0, 6)}";
                filters.Add($"[{cur}]drawtext=textfile='{rel}':fontfile='{font}':fontsize={size}:fontcolor={color}{shadow}:x='(w-text_w)/2+{x}':y='(h-text_h)/2+{y}':enable='between(t,{N(tc.vs - t0)},{N(tc.ve - t0)})'[{outLabel}]");
                cur = outLabel;
            }

            var audioLabels = new List<string>();
            foreach (var ac in audioClips.OrderBy(a => a.clip.Start))
            {
                var clip = ac.clip;
                var sb = new StringBuilder();
                sb.Append($"[{ac.input}:a]aresample=48000,aformat=sample_fmts=fltp:channel_layouts=stereo");
                var sp = Math.Max(0.1, clip.Speed);
                if (Math.Abs(sp - 1) > 0.01)
                {
                    if (sp >= 0.5 && sp <= 2.0) sb.Append($",atempo={N(sp)}");
                    else if (sp < 0.5) sb.Append($",atempo=0.5,atempo={N(sp / 0.5)}");
                    else sb.Append($",atempo=2.0,atempo={N(sp / 2.0)}");
                }
                sb.Append($",volume={N(Math.Max(0, Math.Min(4, clip.Volume)))}");
                if (clip.FadeIn > 0.01) sb.Append($",afade=t=in:st=0:d={N(clip.FadeIn)}");
                if (clip.FadeOut > 0.01) sb.Append($",afade=t=out:st={N(ac.ve - ac.vs - clip.FadeOut)}:d={N(clip.FadeOut)}");
                var delayMs = (int)Math.Round((ac.vs - t0) * 1000);
                if (delayMs < 0) delayMs = 0;
                sb.Append($",adelay={delayMs}|{delayMs}");
                var label = $"a{ac.input}";
                sb.Append($"[{label}]");
                filters.Add(sb.ToString());
                audioLabels.Add(label);
            }

            if (audioLabels.Count > 0)
            {
                filters.Add($"{string.Concat(audioLabels.Select(l => "[" + l + "]"))}amix=inputs={audioLabels.Count}:duration=longest:dropout_transition=0,aresample=48000[aout]");
                plan.HasAudio = true;
            }

            args.Add("-filter_complex");
            args.Add(string.Join(";", filters));
            args.Add("-map"); args.Add("[" + cur + "]");
            if (plan.HasAudio) { args.Add("-map"); args.Add("[aout]"); }

            if (preview)
            {
                args.AddRange(new[] { "-c:v", "libx264", "-preset", "ultrafast", "-crf", "30", "-pix_fmt", "yuv420p", "-g", "60" });
            }
            else
            {
                args.AddRange(new[] { "-c:v", "libx264", "-preset", "medium", "-crf", "18", "-pix_fmt", "yuv420p" });
            }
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
