using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Quiddre
{
    public partial class MainWindow : Window
    {
        ProjectContext _ctx;
        PreviewController _preview;
        Clip _selected;
        readonly Stack<string> _undo = new Stack<string>();
        System.Windows.Threading.DispatcherTimer _saveTimer;
        DateTime _lastUndoPush = DateTime.MinValue;
        Point _dragStart;

        public MainWindow()
        {
            InitializeComponent();
            try { Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/assets/quiddre-q.png")); } catch { }
            Loaded += OnLoaded;
            Closing += (s, e) => { try { _ctx?.Save(); } catch { } };
        }

        void OnLoaded(object sender, RoutedEventArgs e)
        {
            _saveTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
            _saveTimer.Tick += (s, a) => { _saveTimer.Stop(); try { _ctx.Save(); } catch { } Status("已保存"); };

            Timeline.SeekRequested += t => { if (_preview != null) _preview.Seek(t); };
            Timeline.SelectionChanged += c => { _selected = c; BuildProps(c); };
            Timeline.Changed += () => MarkDirty();
            Timeline.MediaDropped += (item, t) => AddClip(item, t);
            Timeline.Status += s => Status(s);

            FfmpegLabel.Text = Ffmpeg.Exe;
            if (!Ffmpeg.Available()) Status("未找到 FFmpeg，请在设置里指定路径");

            var last = Settings.Current.LastProject;
            if (last != null && Directory.Exists(last) && File.Exists(Path.Combine(last, "project.json")))
            {
                try { LoadProject(ProjectContext.Open(last)); return; } catch { }
            }
            LoadProject(NewProject());
        }

        ProjectContext NewProject()
        {
            var baseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Quiddre Projects");
            var name = "我的项目";
            var root = Path.Combine(baseDir, name + ".qvid");
            var i = 2;
            while (File.Exists(Path.Combine(root, "project.json")))
            {
                root = Path.Combine(baseDir, $"{name} {i}.qvid");
                i++;
            }
            var ctx = ProjectContext.Create(root, name, 1920, 1080, 30);
            Settings.Current.LastProject = root;
            Settings.Save();
            return ctx;
        }

        void LoadProject(ProjectContext ctx)
        {
            _ctx = ctx;
            _selected = null;
            _undo.Clear();
            Timeline.Doc = ctx.Timeline;
            Timeline.Selected = null;
            Timeline.Playhead = 0;
            MediaList.ItemsSource = ctx.Materials;
            RefreshMediaCount();
            Title = "Quiddre Video — " + ctx.Project.Name;

            _preview = new PreviewController(Player, ctx);
            _preview.Volume = VolumeSlider.Value;
            _preview.PlayheadChanged += t =>
            {
                TimeLabel.Text = Timeline.TimeText(t) + " / " + Timeline.TimeText(ctx.Timeline.Length);
                Timeline.SetPlayhead(t);
                BtnPlay.Content = _preview.IsPlaying ? "暂停" : "播放";
                PreviewHint.Visibility = ctx.Timeline.Length > 0.1 ? Visibility.Collapsed : Visibility.Visible;
            };
            _preview.BusyChanged += (busy, msg) =>
            {
                BusyPanel.Visibility = busy && !(_preview?.IsPlaying ?? false) ? Visibility.Visible : Visibility.Collapsed;
                if (msg != null) BusyText.Text = msg;
                if (busy) Status(msg ?? "渲染中");
            };
            _preview.Error += m => Status("预览失败：" + m);
            ctx.CleanCache(Settings.Current.CacheDays);
            Timeline.ZoomFit();
            BuildProps(null);
            UpdateTimelineInfo();
            Status("项目已载入：" + ctx.Root);
            BtnPlay.Content = "播放";
        }

        void RefreshMediaCount() => MediaCount.Text = $"共 {_ctx.Materials.Count} 项";

        void Status(string msg) => StatusText.Text = msg;

        void MarkDirty()
        {
            UpdateTimelineInfo();
            _saveTimer?.Stop();
            _saveTimer?.Start();
            Timeline.InvalidateVisual();
            PreviewHint.Visibility = _ctx.Timeline.Length > 0.1 ? Visibility.Collapsed : Visibility.Visible;
            if (_selected != null) BuildProps(_selected);
        }

        void UpdateTimelineInfo()
        {
            var len = _ctx?.Timeline?.Length ?? 0;
            TimelineInfo.Text = $"时长 {Timeline.TimeText(len)}   片段 {_ctx?.Timeline?.Tracks.Sum(t => t.Clips.Count) ?? 0}";
        }

        void PushUndo(bool force = false)
        {
            if (_ctx == null) return;
            if (!force && (DateTime.Now - _lastUndoPush).TotalMilliseconds < 600) return;
            _lastUndoPush = DateTime.Now;
            _undo.Push(JsonSerializer.Serialize(_ctx.Timeline));
            while (_undo.Count > 60) { var arr = _undo.ToArray(); _undo.Clear(); foreach (var x in arr.Take(59).Reverse()) _undo.Push(x); }
            BtnUndo.IsEnabled = _undo.Count > 0;
        }

        void OnUndo(object sender, RoutedEventArgs e)
        {
            if (_undo.Count == 0) return;
            var json = _undo.Pop();
            var doc = JsonSerializer.Deserialize<TimelineDoc>(json);
            _ctx.Timeline = doc;
            Timeline.Doc = doc;
            Timeline.Selected = null;
            _selected = null;
            BuildProps(null);
            BtnUndo.IsEnabled = _undo.Count > 0;
            MarkDirty();
            Status("已撤销");
        }

        // ---------- 项目 ----------
        void OnNewProject(object sender, RoutedEventArgs e)
        {
            var dlg = new TextInputDialog("新建项目", "项目名称", "未命名项目") { Owner = this };
            if (dlg.ShowDialog() != true) return;
            var baseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Quiddre Projects");
            var root = Path.Combine(baseDir, dlg.Value.Trim() + ".qvid");
            if (File.Exists(Path.Combine(root, "project.json"))
                && MessageBox.Show(this, "同名项目已存在，是否覆盖？", "Quiddre Video", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;
            var ctx = ProjectContext.Create(root, dlg.Value.Trim(), 1920, 1080, 30);
            Settings.Current.LastProject = root;
            Settings.Save();
            LoadProject(ctx);
        }

        void OnOpenProject(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Title = "选择 project.json", Filter = "Quiddre 项目 (project.json)|project.json" };
            if (dlg.ShowDialog() != true) return;
            try
            {
                var ctx = ProjectContext.Open(Path.GetDirectoryName(dlg.FileName));
                Settings.Current.LastProject = ctx.Root;
                Settings.Save();
                LoadProject(ctx);
            }
            catch (Exception ex) { MessageBox.Show(this, "打开失败：" + ex.Message); }
        }

        // ---------- 素材 ----------
        void OnImport(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "导入素材",
                Multiselect = true,
                Filter = "媒体文件|*.mp4;*.mov;*.mkv;*.avi;*.webm;*.m4v;*.mp3;*.wav;*.m4a;*.aac;*.flac;*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.gif|所有文件|*.*"
            };
            if (dlg.ShowDialog() != true) return;
            ImportFiles(dlg.FileNames);
        }

        void ImportFiles(IEnumerable<string> files)
        {
            var list = files.ToList();
            Status($"正在解析 {list.Count} 个素材…");
            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                foreach (var f in list)
                {
                    try { _ctx.Import(f); }
                    catch (Exception ex) { Status("导入失败：" + Path.GetFileName(f)); }
                }
            }
            finally { Mouse.OverrideCursor = null; }
            MediaList.ItemsSource = null;
            MediaList.ItemsSource = _ctx.Materials;
            RefreshMediaCount();
            Status($"已导入 {list.Count} 个素材");
        }

        void OnMediaDragStart(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;
            if (MediaList.SelectedItem is not MediaItem item) return;
            var p = e.GetPosition(this);
            if ((p - _dragStart).Length < 12) return;
            var data = new DataObject("QuiddreMedia", item);
            DragDrop.DoDragDrop(MediaList, data, DragDropEffects.Copy);
        }

        void OnMediaDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (MediaList.SelectedItem is not MediaItem item) return;
            var end = 0.0;
            var track = item.Kind == ClipKind.Audio
                ? _ctx.Timeline.Tracks.First(t => t.Type == TrackType.Audio)
                : _ctx.Timeline.Tracks.First(t => t.Type == TrackType.Video);
            if (item.Kind != ClipKind.Audio)
            {
                track = _ctx.Timeline.Tracks.Where(t => t.Type == TrackType.Video).OrderBy(t => t.Length).First();
            }
            end = track.Length;
            AddClip(item, end);
        }

        void AddClip(MediaItem item, double at)
        {
            if (_ctx == null) return;
            PushUndo(true);
            Track track;
            if (item.Kind == ClipKind.Audio)
                track = _ctx.Timeline.Tracks.FirstOrDefault(t => t.Type == TrackType.Audio) ?? _ctx.Timeline.Tracks.Last();
            else
            {
                var vids = _ctx.Timeline.Tracks.Where(t => t.Type == TrackType.Video).ToList();
                var free = vids.FirstOrDefault(t => !t.Clips.Any(c => at > c.Start - 0.05 && at < c.End - 0.05));
                track = free ?? vids.Last();
            }
            var clip = new Clip
            {
                MaterialId = item.Id,
                Kind = item.Kind,
                Name = item.Name,
                Start = Math.Max(0, at),
                In = 0,
                Duration = item.Kind == ClipKind.Image ? 5 : Math.Max(0.2, item.Duration),
                Speed = 1
            };
            var before = track.Clips.LastOrDefault(c => c.Start <= clip.Start);
            if (before != null)
            {
                // 避免重叠，直接顺延
                if (clip.Start < before.End) clip.Start = before.End;
            }
            track.Clips.Add(clip);
            track.Clips.Sort((a, b) => a.Start.CompareTo(b.Start));
            Timeline.Selected = clip;
            _selected = clip;
            BuildProps(clip);
            MarkDirty();
            Status("已加入时间线：" + item.Name);
        }

        // ---------- 播放 ----------
        void OnPlayPause(object sender, RoutedEventArgs e)
        {
            if (_preview == null) return;
            if (_ctx.Timeline.Length < 0.1) { Status("时间线为空"); return; }
            _preview.Toggle();
            BtnPlay.Content = _preview.IsPlaying ? "暂停" : "播放";
        }

        void OnVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_preview != null) _preview.Volume = e.NewValue;
            Settings.Current.PreviewVolume = e.NewValue;
        }

        void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Space) { OnPlayPause(null, null); e.Handled = true; }
            else if (e.Key == Key.Delete) { DeleteSelected(); e.Handled = true; }
            else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) { SplitSelected(); e.Handled = true; }
            else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control) { OnUndo(null, null); e.Handled = true; }
            else if (e.Key == Key.Left || e.Key == Key.Right)
            {
                if (_preview == null) return;
                var step = Keyboard.Modifiers == ModifierKeys.Shift ? 0.1 : 1.0;
                _preview.Seek(_preview.Playhead + (e.Key == Key.Left ? -step : step));
                e.Handled = true;
            }
        }

        // ---------- 时间线操作 ----------
        void OnSplit(object sender, RoutedEventArgs e) => SplitSelected();

        void SplitSelected()
        {
            if (_selected == null || _preview == null) { Status("未选中片段"); return; }
            var t = _preview.Playhead;
            if (t <= _selected.Start + 0.05 || t >= _selected.End - 0.05) { Status("播放头需在片段内部"); return; }
            PushUndo(true);
            var track = _ctx.Timeline.FindTrackOf(_selected);
            var clip = _selected;
            var right = clip.Clone();
            right.Start = t;
            right.In = clip.In + (t - clip.Start) * clip.Speed;
            right.Duration = clip.End - t;
            clip.Duration = t - clip.Start;
            track.Clips.Add(right);
            track.Clips.Sort((a, b) => a.Start.CompareTo(b.Start));
            Timeline.Selected = right;
            _selected = right;
            BuildProps(right);
            MarkDirty();
            Status("已分割");
        }

        void OnDeleteClip(object sender, RoutedEventArgs e) => DeleteSelected();

        void DeleteSelected()
        {
            if (_selected == null) return;
            PushUndo(true);
            var track = _ctx.Timeline.FindTrackOf(_selected);
            if (track != null) track.Clips.Remove(_selected);
            Timeline.Selected = null;
            _selected = null;
            BuildProps(null);
            MarkDirty();
        }

        void OnZoomFit(object sender, RoutedEventArgs e) => Timeline.ZoomFit();
