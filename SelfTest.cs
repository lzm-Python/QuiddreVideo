using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace Quiddre
{
    /// <summary>
    /// 无界面自检：建项目 → 导入素材 → 排片段/文字 → 渲染预览块 → 导出成片 → 校验。
    /// 用法：QuiddreVideo.exe --selftest
    /// </summary>
    public static class SelfTest
    {
        static readonly List<string> Lines = new List<string>();
        static string LogPath => Path.Combine(Path.GetTempPath(), "quiddre_selftest.log");

        static void W(string s)
        {
            Lines.Add(s);
            try { File.AppendAllText(LogPath, s + Environment.NewLine, new System.Text.UTF8Encoding(false)); } catch { }
        }

        public static bool Run()
        {
            var ok = true;
            var root = Path.Combine(Path.GetTempPath(), "qvid_selftest_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            string logPath = LogPath;
            try
            {
                File.WriteAllText(logPath, "", new System.Text.UTF8Encoding(false));
            }
            catch { }
            try
            {
                W("== Quiddre Video 自检 " + DateTime.Now.ToString("s") + " ==");
                W("ffmpeg: " + Ffmpeg.Exe + " 存在=" + File.Exists(Ffmpeg.Exe));
                W("ffprobe: " + Ffmpeg.Probe + " 存在=" + File.Exists(Ffmpeg.Probe));
                ok &= File.Exists(Ffmpeg.Exe);

                var demo = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "demo.mp4");
                W("demo素材存在=" + File.Exists(demo));

                var ctx = ProjectContext.Create(root, "自检项目", 1280, 720, 30);
                W("项目目录: " + root);

                var mat = ctx.Import(demo);
                W($"导入: {mat.Name} {mat.Width}x{mat.Height} {mat.Duration:0.0}s 音={mat.HasAudio} 缩略图={(mat.Thumb != null)}");
                ok &= mat.HasVideo && mat.Duration > 0;

                var main = ctx.Timeline.Tracks[0];
                var overlay = ctx.Timeline.Tracks[1];
                var txtTrack = ctx.Timeline.Tracks.First(t => t.Type == TrackType.Text);

                var c1 = new Clip { MaterialId = mat.Id, Kind = ClipKind.Video, Name = "镜头A", Start = 0, In = 0, Duration = 6 };
                main.Clips.Add(c1);
                var c2 = new Clip { MaterialId = mat.Id, Kind = ClipKind.Video, Name = "镜头B", Start = 6, In = 2, Duration = 5, FadeIn = 0.5, FadeOut = 0.5 };
                c2.Transition = new TransitionSpec { Type = TransitionType.Dissolve, Duration = 0.4 };
                main.Clips.Add(c2);

                var c3 = new Clip { MaterialId = mat.Id, Kind = ClipKind.Video, Name = "叠加", Start = 2, In = 0, Duration = 3, Scale = 0.4, X = 380, Y = -240, Opacity = 0.9 };
                overlay.Clips.Add(c3);

                var t1 = new Clip { Kind = ClipKind.Text, Name = "标题", Start = 1, Duration = 4, Text = new TextSpec { Content = "Quiddre Video 自检", FontSize = 64, Color = "#E8C25C", Y = 300 } };
                txtTrack.Clips.Add(t1);
                var t2 = new Clip { Kind = ClipKind.Text, Name = "副标题", Start = 5.5, Duration = 4, Text = new TextSpec { Content = "中文渲染测试 · 第 2 段", FontSize = 40, Color = "#FFFFFF", Y = -260 } };
                txtTrack.Clips.Add(t2);

                var audioTrack = ctx.Timeline.Tracks.First(t => t.Type == TrackType.Audio);
                var a1 = new Clip { MaterialId = mat.Id, Kind = ClipKind.Audio, Name = "原声", Start = 0, Duration = 11, Volume = 0.9 };
                audioTrack.Clips.Add(a1);

                ctx.Save();
                W($"时间线: 轨{ctx.Timeline.Tracks.Count} 片段{ctx.Timeline.Tracks.Sum(t => t.Clips.Count)} 总长{ctx.Timeline.Length:0.0}s");

                // 1) 预览块渲染（640 宽、8 秒块）
                var prevOut = Path.Combine(ctx.TmpDir, "selftest_preview.mp4");
                var plan1 = GraphBuilder.Build(ctx, 0, 8, 640, 360, true, prevOut, ctx.CacheDir);
                W("预览图参数: " + string.Join(" ", plan1.Args.Select((a, i) => a.Length > 200 ? "<filter>" : a)));
                var rc1 = Run(plan1.Args, ctx.CacheDir, plan1.Duration, "预览");
                ok &= rc1 == 0 && File.Exists(prevOut) && new FileInfo(prevOut).Length > 200 * 1024;
                if (File.Exists(prevOut))
                {
                    var p1 = Ffmpeg.ProbeMedia(prevOut, null);
                    W($"预览产物: {new FileInfo(prevOut).Length / 1024}KB {p1.Width}x{p1.Height} {p1.Duration:0.00}s 音={p1.HasAudio}");
                    ok &= Math.Abs(p1.Duration - 8) < 0.6;
                }

                // 2) 全片导出
                var expOut = Path.Combine(root, "selftest_export.mp4");
                var total = ctx.Timeline.Length;
                var plan2 = GraphBuilder.Build(ctx, 0, total, 1280, 720, false, expOut, ctx.CacheDir);
                var rc2 = Run(plan2.Args, ctx.CacheDir, plan2.Duration, "导出");
                ok &= rc2 == 0 && File.Exists(expOut);
                if (File.Exists(expOut))
                {
                    var p2 = Ffmpeg.ProbeMedia(expOut, null);
                    W($"导出产物: {new FileInfo(expOut).Length / 1024}KB {p2.Width}x{p2.Height} {p2.Duration:0.00}s 音={p2.HasAudio}");
                    ok &= Math.Abs(p2.Duration - total) < 0.8 && p2.Width == 1280 && p2.HasAudio;
                }
                else ok = false;

                // 3) 抽帧验证画面（含中文文字）
                foreach (var t in new[] { 2.0, 4.0, 7.0 })
                {
                    var frame = Path.Combine(root, $"frame_{t:0.0}.png");
                    Ffmpeg.RunCapture(Ffmpeg.Exe, new[] { "-hide_banner", "-y", "-ss", t.ToString(CultureInfo.InvariantCulture), "-i", expOut, "-frames:v", "1", frame }, 30000);
                    W($"抽帧 {t}s -> {(File.Exists(frame) ? "OK " + new FileInfo(frame).Length / 1024 + "KB" : "失败")}");
                }

                // 4) AI 能力：静音检测 + 镜头检测 + 中文配音
                try
                {
                    var sil = Ffmpeg.DetectSilence(demo);
                    W($"静音检测: 段数={sil.Count}");
                    var scenes = Ffmpeg.DetectScenes(demo);
                    W($"镜头检测: 切点={scenes.Count} ({string.Join(",", scenes.Take(6).Select(x => x.ToString("0.00")))}) ");
                    var wav = Path.Combine(ctx.TmpDir, "tts.wav");
                    AiTools.Synthesize("你好，这是 Quiddre Video 的语音合成测试。", wav, AiTools.DefaultVoice(), 0);
                    W($"语音合成: {(File.Exists(wav) ? (new FileInfo(wav).Length / 1024) + "KB" : "失败")}");
                }
                catch (Exception ex) { W("AI 步骤异常: " + ex.Message); }

                W(ok ? "== 结果: 通过 ==" : "== 结果: 有失败项 ==");
            }
            catch (Exception ex)
            {
                ok = false;
                W("自检异常: " + ex);
            }
            finally
            {
                W(ok ? "== 结束 ==" : "== 结束(失败) ==");
            }
            return ok;
        }

        static int Run(List<string> args, string workDir, double dur, string tag)
        {
            string tail = "";
            var rc = 0;
            try
            {
                rc = Ffmpeg.RunAsync(args, workDir, dur, l => { tail = l; }, _ => { }, CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (Exception ex) { W(tag + " 异常: " + ex.Message); return -1; }
            W($"{tag} ffmpeg 退出码={rc} 末行={tail}");
            if (rc != 0)
            {
                var full = Ffmpeg.RunCapture(Ffmpeg.Exe, args.ToArray(), 60000);
                var errLines = full.Split('\n').Where(l => l.Contains("Error") || l.Contains("Invalid") || l.Contains("No such") || l.Contains("not found")).Take(8);
                foreach (var e in errLines) W("   " + e.Trim());
            }
            return rc;
        }
    }
}
