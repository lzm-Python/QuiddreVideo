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
    /// <summary>
    /// 预览用的是"分段预渲染 + MediaElement 播放"，不是实时解码整条时间线。
    /// 每 8 秒一段，段文件按时间线哈希缓存，改参数只让缓存失效、不会重算别的段。
    /// </summary>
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
        string _loadedFile;          // 当前 MediaElement 里真正装着哪个文件，用来避免重复设 Source
        CancellationTokenSource _renderCts;
        int _renderSeq;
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
                double t;
                try { t = _chunkStart + _player.Position.TotalSeconds; } catch { return; }
                // 播放到段落尾部就切下一段；等 MediaEnded 会有一帧黑屏
                if (t >= _chunkStart + _chunkDur - 0.08 && _chunkStart + _chunkDur < _ctx.Timeline.Length - 0.05)
                {
                    Playhead = _chunkStart + _chunkDur;
                    PlayheadChanged?.Invoke(Playhead);
                    _ = PlayFromCurrent();
                    return;
                }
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

        public void Toggle() { if (IsPlaying) Pause(); else Play(); }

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
            var seq = ++_renderSeq;
            try
            {
                var idx = (int)Math.Floor(Playhead / ChunkSeconds);
                _chunkStart = idx * ChunkSeconds;
                _chunkDur = Math.Min(ChunkSeconds, Math.Max(0.2, _ctx.Timeline.Length - _chunkStart));
                var path = await EnsureChunk(_chunkStart, _chunkStart + _chunkDur);
                if (path == null || seq != _renderSeq) return;
                await LoadAndPosition(path, Playhead - _chunkStart, false);
            }
            catch { }
        }

        async Task PlayFromCurrent()
        {
            var seq = ++_renderSeq;
            try
            {
                var idx = (int)Math.Floor(Playhead / ChunkSeconds);
                _chunkStart = idx * ChunkSeconds;
                _chunkDur = Math.Min(ChunkSeconds, Math.Max(0.2, _ctx.Timeline.Length - _chunkStart));
                var path = await EnsureChunk(_chunkStart, _chunkStart + _chunkDur);
                if (path == null) { IsPlaying = false; return; }
                if (seq != _renderSeq || !IsPlaying) return;
                await LoadAndPosition(path, Playhead - _chunkStart, true);
            }
            catch (Exception ex) { Error?.Invoke(ex.Message); IsPlaying = false; }
        }

        async Task LoadAndPosition(string path, double offset, bool play)
        {
            _chunkFile = path;
            // 同一个文件不重设 Source：重设等于重新打开，会白等一次 MediaOpened
            if (!string.Equals(_loadedFile, path, StringComparison.OrdinalIgnoreCase))
            {
                _loadedFile = path;
                _player.Source = new Uri(path);
                if (!await WaitMediaOpened(2500)) { _loadedFile = null; return; }
            }
            try
            {
                var max = Math.Max(0, _chunkDur - 0.05);
                _player.Position = TimeSpan.FromSeconds(Math.Max(0, Math.Min(offset, max)));
            }
            catch { }
            if (play) _player.Play(); else _player.Pause();
        }

        async Task<bool> WaitMediaOpened(int timeoutMs)
        {
            var tcs = new TaskCompletionSource<bool>();
            void Handler(object s, RoutedEventArgs e) { tcs.TrySetResult(true); }
            void Fail(object s, ExceptionRoutedEventArgs e) { tcs.TrySetResult(false); }
            _player.MediaOpened += Handler;
            _player.MediaFailed += Fail;
            try
            {
                var done = await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs));
                return done == tcs.Task && tcs.Task.Result;
            }
            finally { _player.MediaOpened -= Handler; _player.MediaFailed -= Fail; }
        }

        /// <summary>时间线内容变了（改参数、撤销、删除片段）时调用，强制重算当前这一段的预览。</summary>
        public void Invalidate()
        {
            _loadedFile = null;
            _chunkFile = null;
            try { _player.Stop(); _player.Source = null; } catch { }
            _ = ShowPausedFrame();
        }

        async Task<string> EnsureChunk(double t0, double t1)
        {
            if (t1 - t0 < 0.05) return null;
            var w = 640;
            var h = (int)Math.Round(w * (double)_ctx.Timeline.Height / Math.Max(1, _ctx.Timeline.Width));
            if (h % 2 == 1) h++;
            var keySrc = JsonSerializer.Serialize(_ctx.Timeline) + $"|{t0:0.00}|{t1:0.00}|{w}x{h}";
            var key = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(keySrc))).Substring(0, 16);
            var file = Path.Combine(_ctx.PreviewDir, key + ".mp4");
            if (File.Exists(file) && new FileInfo(file).Length > 1024) return file;

            _renderCts?.Cancel();
            var cts = new CancellationTokenSource();
            _renderCts = cts;
            BusyChanged?.Invoke(true, "正在生成预览");
            try
            {
                var tmp = Path.Combine(_ctx.TmpDir, key + ".mp4");
                var plan = GraphBuilder.Build(_ctx, t0, t1, w, h, true, tmp, _ctx.CacheDir);
                var rc = await Ffmpeg.RunAsync(plan.Args, _ctx.CacheDir, t1 - t0, null, null, cts.Token);
                if (rc != 0 || !File.Exists(tmp)) { Error?.Invoke("预览渲染失败"); return null; }
                if (File.Exists(file)) File.Delete(file);
                File.Move(tmp, file);
                return file;
            }
            catch (OperationCanceledException) { return null; }
            catch (Exception ex) { Error?.Invoke(ex.Message); return null; }
            finally { BusyChanged?.Invoke(false, null); }
        }
    }
}
