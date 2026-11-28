using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Quiddre
{
    public class PreviewController
    {
        readonly MediaElement _player;
        readonly ProjectContext _ctx;
        public double Playhead { get; private set; }
        public bool IsPlaying { get; private set; }

        const double ChunkSeconds = 8;
        double _chunkStart;
        double _chunkDur;
        string _chunkFile;
        CancellationTokenSource _cts;
        readonly DispatcherTimer _timer;

        public event Action<double> PlayheadChanged;
        public event Action<bool, string> BusyChanged;
        public event Action<string> Error;

        public PreviewController(MediaElement player, ProjectContext ctx)
        {
            _player = player;
            _ctx = ctx;
            _player.LoadedBehavior = MediaState.Manual;
            _player.UnloadedBehavior = MediaState.Manual;
            _player.ScrubbingEnabled = true;
            _player.MediaEnded += OnEnded;
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
            _timer.Tick += (s, e) =>
            {
                if (!IsPlaying) return;
                var t = _chunkStart + _player.Position.TotalSeconds;
                Playhead = t;
                PlayheadChanged?.Invoke(t);
            };
            _timer.Start();
        }

        public double Volume { get => _player.Volume; set => _player.Volume = value; }

        void OnEnded(object sender, RoutedEventArgs e)
        {
            if (!IsPlaying) return;
            var next = _chunkStart + _chunkDur;
            if (next >= _ctx.Timeline.Length - 0.05)
            {
                IsPlaying = false;
                Playhead = _ctx.Timeline.Length;
                PlayheadChanged?.Invoke(Playhead);
                return;
            }
            Playhead = next;
            _ = PlayFromCurrent();
        }

        public void Toggle()
        {
            if (IsPlaying) Pause(); else Play();
        }

        public void Play()
        {
            if (_ctx.Timeline.Length < 0.05) return;
            if (Playhead >= _ctx.Timeline.Length - 0.02) Playhead = 0;
            IsPlaying = true;
            _ = PlayFromCurrent();
        }

        public void Pause()
        {
            IsPlaying = false;
            try { _player.Pause(); } catch { }
        }

        public void Seek(double t)
        {
            Playhead = Math.Max(0, Math.Min(t, _ctx.Timeline.Length));
            PlayheadChanged?.Invoke(Playhead);
            if (IsPlaying) { _ = PlayFromCurrent(); return; }
            _ = ShowPausedFrame();
        }

        async Task ShowPausedFrame()
        {
            try
            {
                var idx = (int)Math.Floor(Playhead / ChunkSeconds);
                _chunkStart = idx * ChunkSeconds;
                _chunkDur = Math.Min(ChunkSeconds, Math.Max(0.2, _ctx.Timeline.Length - _chunkStart));
                var path = await EnsureChunk(_chunkStart, _chunkStart + _chunkDur, CancellationToken.None);
                if (path == null) return;
                await LoadAndPosition(path, Playhead - _chunkStart, false);
            }
            catch { }
        }

        async Task PlayFromCurrent()
        {
            try
            {
                var idx = (int)Math.Floor(Playhead / ChunkSeconds);
                _chunkStart = idx * ChunkSeconds;
                _chunkDur = Math.Min(ChunkSeconds, Math.Max(0.2, _ctx.Timeline.Length - _chunkStart));
                var path = await EnsureChunk(_chunkStart, _chunkStart + _chunkDur, CancellationToken.None);
                if (path == null) { IsPlaying = false; return; }
                if (!IsPlaying) return;
                await LoadAndPosition(path, Playhead - _chunkStart, true);
            }
            catch (Exception ex) { Error?.Invoke(ex.Message); IsPlaying = false; }
        }

        async Task LoadAndPosition(string path, double offset, bool play)
        {
            _chunkFile = path;
            _player.Source = new Uri(path);
            await WaitMediaOpened(4000);
            try
            {
                _player.Position = TimeSpan.FromSeconds(Math.Max(0, Math.Min(offset, _chunkDur - 0.05)));
            }
            catch { }
            if (play) _player.Play(); else _player.Pause();
        }

        async Task WaitMediaOpened(int timeoutMs)
        {
            var tcs = new TaskCompletionSource<bool>();
            void Handler(object s, RoutedEventArgs e) { tcs.TrySetResult(true); }
            _player.MediaOpened += Handler;
            try
            {
                await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs));
            }
            finally { _player.MediaOpened -= Handler; }
        }

        public void Invalidate()
        {
            // 缓存键随时间线内容变化，这里无需主动剔除
        }

        async Task<string> EnsureChunk(double t0, double t1, CancellationToken ct)
        {
            if (t1 - t0 < 0.05) return null;
            var w = 640;
            var h = (int)Math.Round(w * (double)_ctx.Timeline.Height / Math.Max(1, _ctx.Timeline.Width));
            if (h % 2 == 1) h++;
            var keySrc = JsonSerializer.Serialize(_ctx.Timeline) + $"|{t0:0.00}|{t1:0.00}|{w}x{h}";
            var key = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(keySrc))).Substring(0, 16);
            var file = Path.Combine(_ctx.PreviewDir, key + ".mp4");
            if (File.Exists(file) && new FileInfo(file).Length > 1024) return file;

            BusyChanged?.Invoke(true, "正在生成预览");
            try
            {
                var tmp = Path.Combine(_ctx.TmpDir, key + ".mp4");
                var plan = GraphBuilder.Build(_ctx, t0, t1, w, h, true, tmp, _ctx.CacheDir);
                var rc = await Ffmpeg.RunAsync(plan.Args, _ctx.CacheDir, t1 - t0, null, null, ct);
                if (rc != 0 || !File.Exists(tmp)) { Error?.Invoke("预览渲染失败"); return null; }
                if (File.Exists(file)) File.Delete(file);
                File.Move(tmp, file);
                return file;
            }
            catch (Exception ex) { Error?.Invoke(ex.Message); return null; }
            finally { BusyChanged?.Invoke(false, null); }
        }
    }
}
