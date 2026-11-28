using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Quiddre
{
    public static class Ffmpeg
    {
        public static string Exe = "ffmpeg.exe";
        public static string Probe = "ffprobe.exe";
        static readonly Regex TimeRe = new Regex(@"time=(\d+):(\d+):(\d+(?:\.\d+)?)", RegexOptions.Compiled);

        public static void Init(AppSettings st)
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            Exe = Resolve(st?.FfmpegPath, "ffmpeg.exe", baseDir);
            Probe = Resolve(st?.FfprobePath, "ffprobe.exe", baseDir);
        }

        static string Resolve(string configured, string fileName, string baseDir)
        {
            if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured)) return configured;
            var local = Path.Combine(baseDir, "tools", fileName);
            if (File.Exists(local)) return local;
            var local2 = Path.Combine(baseDir, fileName);
            if (File.Exists(local2)) return local2;
            return fileName;
        }

        public static bool Available()
        {
            try
            {
                var psi = new ProcessStartInfo(Exe, "-hide_banner -version")
                { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
                using var p = Process.Start(psi);
                p.WaitForExit(4000);
                return p.HasExited && p.ExitCode == 0;
            }
            catch { return false; }
        }

        public static MediaItem ProbeMedia(string path, string thumbPath)
        {
            var args = new[] { "-v", "error", "-show_streams", "-show_format", "-of", "json", path };
            var outp = RunCapture(Probe, args, 20000);
            var item = new MediaItem { Path = path, Name = Path.GetFileName(path) };
            try
            {
                using var doc = JsonDocument.Parse(outp);
                var root = doc.RootElement;
                if (root.TryGetProperty("format", out var fmt))
                {
                    if (fmt.TryGetProperty("duration", out var d) && double.TryParse(d.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var dur))
                        item.Duration = dur;
                }
                if (root.TryGetProperty("streams", out var streams))
                {
                    foreach (var s in streams.EnumerateArray())
                    {
                        var type = s.GetProperty("codec_type").GetString();
                        if (type == "video" && !item.HasVideo)
                        {
                            item.HasVideo = true;
                            if (s.TryGetProperty("width", out var w)) item.Width = w.GetInt32();
                            if (s.TryGetProperty("height", out var h)) item.Height = h.GetInt32();
                            if (s.TryGetProperty("avg_frame_rate", out var fr))
                            {
                                var parts = fr.GetString().Split('/');
                                if (parts.Length == 2 && double.TryParse(parts[1], out var den) && den > 0)
                                    item.Fps = double.Parse(parts[0], CultureInfo.InvariantCulture) / den;
                            }
                        }
                        else if (type == "audio")
                        {
                            item.HasAudio = true;
                        }
                    }
                }
            }
            catch { }
            if (item.Kind == ClipKind.Image && item.Duration <= 0) item.Duration = 5;
            if (thumbPath != null && item.HasVideo)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(thumbPath));
                    var ss = Math.Min(1.0, Math.Max(0.1, item.Duration / 2));
                    RunCapture(Exe, new[] { "-hide_banner", "-y", "-ss", ss.ToString(CultureInfo.InvariantCulture), "-i", path,
                        "-frames:v", "1", "-vf", "scale=320:-2", "-q:v", "3", thumbPath }, 20000);
                    if (File.Exists(thumbPath)) item.Thumb = thumbPath;
                }
                catch { }
            }
            return item;
        }

        public static string RunCapture(string exe, string[] args, int timeoutMs = 60000)
        {
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            var sb = new StringBuilder();
            p.OutputDataReceived += (s, e) => { if (e.Data != null) sb.AppendLine(e.Data); };
            p.ErrorDataReceived += (s, e) => { if (e.Data != null) sb.AppendLine(e.Data); };
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            if (!p.WaitForExit(timeoutMs))
            {
                try { p.Kill(); } catch { }
                return sb.ToString();
            }
            p.WaitForExit();
            return sb.ToString();
        }

        public static async Task<int> RunAsync(IEnumerable<string> args, string workingDir, double totalSeconds,
            Action<string> onLog, Action<double> onProgress, CancellationToken ct)
        {
            var psi = new ProcessStartInfo(Exe)
            {
                UseShellExecute = false,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = workingDir ?? Environment.CurrentDirectory
            };
            foreach (var a in args) psi.ArgumentList.Add(a);

            using var p = new Process();
            p.StartInfo = psi;
            p.Start();
            var log = new StringBuilder();
            using var reg = ct.Register(() => { try { if (!p.HasExited) p.Kill(); } catch { } });

            while (!p.StandardError.EndOfStream)
            {
                var line = await p.StandardError.ReadLineAsync().ConfigureAwait(false);
                if (line == null) break;
                log.AppendLine(line);
                onLog?.Invoke(line);
                var m = TimeRe.Match(line);
                if (m.Success && totalSeconds > 0)
                {
                    var sec = int.Parse(m.Groups[1].Value) * 3600 + int.Parse(m.Groups[2].Value) * 60
                              + double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                    onProgress?.Invoke(Math.Min(1, sec / totalSeconds));
                }
            }
            await p.WaitForExitAsync(ct).ConfigureAwait(false);
            return p.ExitCode;
        }

        public static List<(double start, double end)> DetectSilence(string path, double noiseDb = -32, double minDur = 0.35)
        {
            var res = new List<(double, double)>();
            var log = RunCapture(Exe, new[] { "-hide_banner", "-i", path, "-af",
                $"silencedetect=noise={noiseDb.ToString(CultureInfo.InvariantCulture)}dB:d={minDur.ToString(CultureInfo.InvariantCulture)}",
                "-f", "null", "-" }, 120000);
            double? cur = null;
            foreach (var line in log.Split('\n'))
            {
                var m1 = Regex.Match(line, @"silence_start:\s*(-?[\d\.]+)");
                if (m1.Success) cur = double.Parse(m1.Groups[1].Value, CultureInfo.InvariantCulture);
                var m2 = Regex.Match(line, @"silence_end:\s*(-?[\d\.]+)");
                if (m2.Success && cur.HasValue)
                {
                    var e = double.Parse(m2.Groups[1].Value, CultureInfo.InvariantCulture);
                    if (e > cur.Value) res.Add((Math.Max(0, cur.Value), e));
                    cur = null;
                }
            }
            return res;
        }

        public static List<double> DetectScenes(string path, double threshold = 0.35)
        {
            var res = new List<double>();
            var log = RunCapture(Exe, new[] { "-hide_banner", "-i", path, "-vf",
                $"select='gt(scene,{threshold.ToString(CultureInfo.InvariantCulture)})',showinfo", "-f", "null", "-" }, 180000);
            foreach (var line in log.Split('\n'))
            {
                var m = Regex.Match(line, @"pts_time:([\d\.]+)");
                if (m.Success) res.Add(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
            }
            return res;
        }

        public static void ExtractWav(string path, string outWav, double maxSeconds = 0)
        {
            var args = new List<string> { "-hide_banner", "-y", "-i", path };
            if (maxSeconds > 0) { args.Add("-t"); args.Add(maxSeconds.ToString(CultureInfo.InvariantCulture)); }
            args.AddRange(new[] { "-vn", "-ac", "1", "-ar", "16000", "-f", "wav", outWav });
            RunCapture(Exe, args.ToArray(), 300000);
        }
    }
}
