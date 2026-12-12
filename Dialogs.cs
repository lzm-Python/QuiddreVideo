using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Quiddre
{
    static class Ui
    {
        public static Brush Bg = new SolidColorBrush(Color.FromRgb(0x1B, 0x1B, 0x1F));
        public static Brush Panel = new SolidColorBrush(Color.FromRgb(0x23, 0x23, 0x28));
        public static Brush Fg = new SolidColorBrush(Color.FromRgb(0xE8, 0xE8, 0xEC));
        public static Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0xA4));
        public static Brush Accent = new SolidColorBrush(Color.FromRgb(0xE8, 0xC2, 0x5C));

        public static TextBlock Text(string s, double size = 12, Brush brush = null, bool bold = false)
        {
            return new TextBlock
            {
                Text = s,
                FontSize = size,
                Foreground = brush ?? Fg,
                FontFamily = new FontFamily("Microsoft YaHei"),
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        public static TextBox Box(string value)
        {
            return new TextBox
            {
                Text = value,
                Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x31)),
                Foreground = Fg,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x42)),
                Padding = new Thickness(6, 4, 6, 4),
                FontFamily = new FontFamily("Microsoft YaHei"),
                CaretBrush = Fg
            };
        }

        public static Button Btn(string text, bool accent = false)
        {
            var b = new Button
            {
                Content = text,
                Foreground = accent ? Bg : Fg,
                Background = accent ? new SolidColorBrush(Color.FromRgb(0xC9, 0xA2, 0x27)) : new SolidColorBrush(Color.FromRgb(0x2F, 0x2F, 0x37)),
                Padding = new Thickness(16, 7, 16, 7),
                Margin = new Thickness(0, 0, 8, 0),
                BorderThickness = new Thickness(0),
                FontFamily = new FontFamily("Microsoft YaHei"),
                Cursor = System.Windows.Input.Cursors.Hand,
                Template = ButtonTemplate()
            };
            return b;
        }

        static ControlTemplate ButtonTemplate()
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);
            template.VisualTree = border;
            return template;
        }

        public static void Field(StackPanel panel, string label, FrameworkElement control)
        {
            panel.Children.Add(new TextBlock
            {
                Text = label,
                Foreground = Muted,
                FontSize = 11,
                FontFamily = new FontFamily("Microsoft YaHei"),
                Margin = new Thickness(0, 8, 0, 4)
            });
            panel.Children.Add(control);
        }

        public static Window Window(string title, double w, double h, Window owner)
        {
            return new Window
            {
                Title = title,
                Width = w,
                Height = h,
                Background = Bg,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = owner,
                ResizeMode = ResizeMode.NoResize,
                FontFamily = new FontFamily("Microsoft YaHei"),
                ShowInTaskbar = false
            };
        }

        public static Grid Root(Window win, out StackPanel body, out StackPanel buttons)
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(20, 16, 20, 0) };
            body = new StackPanel();
            scroll.Content = body;
            Grid.SetRow(scroll, 0);
            buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(20, 12, 12, 16) };
            Grid.SetRow(buttons, 1);
            grid.Children.Add(scroll);
            grid.Children.Add(buttons);
            win.Content = grid;
            return grid;
        }
    }

    public class TextInputDialog : Window
    {
        public string Value => _box.Text;
        readonly TextBox _box;

        public TextInputDialog(string title, string label, string initial)
        {
            Title = title; Width = 420; Height = 190; Background = Ui.Bg;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
            FontFamily = new FontFamily("Microsoft YaHei");
            var root = Ui.Root(this, out var body, out var buttons);
            body.Children.Add(Ui.Text(label, 12, Ui.Muted));
            _box = Ui.Box(initial);
            _box.Margin = new Thickness(0, 8, 0, 0);
            body.Children.Add(_box);
            var ok = Ui.Btn("确定", true); ok.IsDefault = true; ok.Click += (s, e) => { DialogResult = true; };
            var cancel = Ui.Btn("取消"); cancel.Click += (s, e) => { DialogResult = false; };
            buttons.Children.Add(ok); buttons.Children.Add(cancel);
            Loaded += (s, e) => { _box.Focus(); _box.SelectAll(); };
        }
    }

    public class ExportDialog : Window
    {
        public string OutputPath { get; private set; }
        public int OutWidth => _w;
        public int OutHeight => _h;
        public double OutFps => _fps;
        public int Quality => _crf;

        readonly TextBox _path;
        int _w, _h; double _fps; int _crf;
        ComboBox _res, _rate, _quality;

        public ExportDialog(string name, int projW, int projH, double projFps)
        {
            _ctxW = projW; _ctxH = projH; _ctxFps = projFps;
            Title = "导出视频"; Width = 520; Height = 420; Background = Ui.Bg;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
            FontFamily = new FontFamily("Microsoft YaHei");
            var root = Ui.Root(this, out var body, out var buttons);

            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Quiddre Exports");
            Directory.CreateDirectory(dir);
            OutputPath = Path.Combine(dir, $"{name}_{DateTime.Now:yyyyMMdd_HHmm}.mp4");

            var pathPanel = new Grid();
            pathPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pathPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _path = Ui.Box(OutputPath);
            var browse = Ui.Btn("浏览"); browse.Click += (s, e) =>
            {
                var d = new Microsoft.Win32.SaveFileDialog { Filter = "MP4 视频|*.mp4", FileName = Path.GetFileName(_path.Text) };
                if (d.ShowDialog() == true) _path.Text = d.FileName;
            };
            Grid.SetColumn(_path, 0); Grid.SetColumn(browse, 1);
            pathPanel.Children.Add(_path); pathPanel.Children.Add(browse);
            Ui.Field(body, "输出文件", pathPanel);

            _res = new ComboBox { Background = Ui.Panel, Foreground = Ui.Fg, Height = 28 };
            _res.Items.Add($"跟随项目 ({projW} × {projH})");
            _res.Items.Add("1080p (1920 × 1080)");
            _res.Items.Add("720p (1280 × 720)");
            _res.Items.Add("4K (3840 × 2160)");
            _res.SelectedIndex = 0;
            Ui.Field(body, "分辨率", _res);

            _rate = new ComboBox { Background = Ui.Panel, Foreground = Ui.Fg, Height = 28 };
            _rate.Items.Add($"跟随项目 ({projFps:0.##} fps)");
            _rate.Items.Add("24 fps");
            _rate.Items.Add("30 fps");
            _rate.Items.Add("60 fps");
            _rate.SelectedIndex = 0;
            Ui.Field(body, "帧率", _rate);

            _quality = new ComboBox { Background = Ui.Panel, Foreground = Ui.Fg, Height = 28 };
            _quality.Items.Add("高质量（CRF 16）");
            _quality.Items.Add("标准（CRF 20）");
            _quality.Items.Add("小体积（CRF 26）");
            _quality.SelectedIndex = 1;
            Ui.Field(body, "质量", _quality);

            body.Children.Add(Ui.Text("导出使用 CPU 编码，8 GB 内存的机器建议优先 1080p。", 11, Ui.Muted));

            var ok = Ui.Btn("开始导出", true); ok.Click += (s, e) => { if (Collect()) DialogResult = true; };
            var cancel = Ui.Btn("取消"); cancel.Click += (s, e) => DialogResult = false;
            buttons.Children.Add(ok); buttons.Children.Add(cancel);
        }

        bool Collect()
        {
            OutputPath = _path.Text.Trim();
            if (string.IsNullOrWhiteSpace(OutputPath)) { MessageBox.Show(this, "请填写输出路径"); return false; }
            if (!Directory.Exists(Path.GetDirectoryName(OutputPath))) Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
            switch (_res.SelectedIndex)
            {
                case 1: _w = 1920; _h = 1080; break;
                case 2: _w = 1280; _h = 720; break;
                case 3: _w = 3840; _h = 2160; break;
                default: _w = _ctxW; _h = _ctxH; break;
            }
            _fps = _rate.SelectedIndex switch { 1 => 24, 2 => 30, 3 => 60, _ => _ctxFps };
            _crf = _quality.SelectedIndex switch { 0 => 16, 2 => 26, _ => 20 };
            return true;
        }

        int _ctxW = 1920, _ctxH = 1080; double _ctxFps = 30;
        public void SetProject(int w, int h, double fps) { _ctxW = w; _ctxH = h; _ctxFps = fps; }
    }

    public class SettingsDialog : Window
    {
        TextBox _ff, _font, _model, _cache;

        public SettingsDialog()
        {
            Title = "设置"; Width = 620; Height = 540; Background = Ui.Bg;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; FontFamily = new FontFamily("Microsoft YaHei");
            var root = Ui.Root(this, out var body, out var buttons);

            body.Children.Add(Ui.Text("路径", 13, Ui.Accent, true));
            _ff = Ui.Box(Settings.Current.FfmpegPath ?? "");
            _ff.ToolTip = "留空则使用程序目录 tools\\ffmpeg.exe";
            Ui.Field(body, "FFmpeg 路径", _ff);
            _font = Ui.Box(Settings.Current.FontPath ?? "");
            Ui.Field(body, "文字渲染字体（TTF）", _font);
            _model = Ui.Box(Settings.Current.WhisperModel ?? "");
            Ui.Field(body, "语音识别模型 (ggml-*.bin)", _model);

            body.Children.Add(Ui.Text("缓存", 13, Ui.Accent, true));
            _cache = Ui.Box(Settings.Current.CacheDays.ToString());
            Ui.Field(body, "预览缓存保留天数", _cache);

            body.Children.Add(Ui.Text($"语音模型目录：{AiTools.ModelDir}", 11, Ui.Muted));
            body.Children.Add(Ui.Text($"配置文件：%APPDATA%\\Quiddre Video\\settings.json", 11, Ui.Muted));
            body.Children.Add(Ui.Text("© 2026 Quiddre (LZM). All Rights Reserved.", 10, Ui.Muted));
            body.Children.Add(Ui.Text("本软件为 Quiddre 生态系统的一部分，遵循开源协议，30年不闭源。", 10, Ui.Muted));

            var ok = Ui.Btn("保存", true); ok.Click += (s, e) => { Apply(); DialogResult = true; };
            var cancel = Ui.Btn("取消"); cancel.Click += (s, e) => DialogResult = false;
            buttons.Children.Add(ok); buttons.Children.Add(cancel);
        }

        void Apply()
        {
            Settings.Current.FfmpegPath = _ff.Text.Trim();
            Settings.Current.FontPath = _font.Text.Trim();
            Settings.Current.WhisperModel = _model.Text.Trim();
            if (int.TryParse(_cache.Text, out var d)) Settings.Current.CacheDays = Math.Max(1, d);
        }
    }

    public class VoiceDialog : Window
    {
        public string ResultText => _text.Text;
        public string ResultVoice => (_voice.SelectedItem as ComboBoxItem)?.Tag as string;
        public int ResultRate => (int)_rate.Value;

        readonly TextBox _text;
        readonly ComboBox _voice;
        readonly Slider _rate;

        public VoiceDialog(List<(string name, string culture)> voices, string defaultVoice)
        {
            Title = "生成配音"; Width = 560; Height = 420; Background = Ui.Bg;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; FontFamily = new FontFamily("Microsoft YaHei");
            var root = Ui.Root(this, out var body, out var buttons);

            _text = Ui.Box("");
            _text.AcceptsReturn = true;
            _text.Height = 130;
            _text.TextWrapping = TextWrapping.Wrap;
            _text.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            Ui.Field(body, "配音文本", _text);

            _voice = new ComboBox { Background = Ui.Panel, Foreground = Ui.Fg, Height = 28 };
            foreach (var v in voices)
            {
                var ci = new ComboBoxItem { Content = $"{v.name}  ({v.culture})", Tag = v.name };
                _voice.Items.Add(ci);
                if (v.name == defaultVoice) _voice.SelectedItem = ci;
            }
            if (_voice.SelectedIndex < 0 && _voice.Items.Count > 0) _voice.SelectedIndex = 0;
            Ui.Field(body, "音色（系统离线语音）", _voice);

            _rate = new Slider { Minimum = -4, Maximum = 4, Value = 0, TickFrequency = 1, IsSnapToTickEnabled = true };
            Ui.Field(body, "语速", _rate);

            body.Children.Add(Ui.Text("配音会生成 WAV 并自动加入音频轨，起点为当前播放头。", 11, Ui.Muted));

            var ok = Ui.Btn("生成", true); ok.Click += (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(_text.Text)) { MessageBox.Show(this, "请填写文本"); return; }
                DialogResult = true;
            };
            var cancel = Ui.Btn("取消"); cancel.Click += (s, e) => DialogResult = false;
            buttons.Children.Add(ok); buttons.Children.Add(cancel);
        }
    }

    public class ProgressWindow : Window
    {
        readonly ProgressBar _bar;
        readonly TextBlock _pct;
        readonly CancellationTokenSource _cts = new CancellationTokenSource();
        public CancellationToken Token => _cts.Token;

        public ProgressWindow(string title, bool cancelable)
        {
            Title = title; Width = 420; Height = 180; Background = Ui.Bg;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
            FontFamily = new FontFamily("Microsoft YaHei");
            var root = Ui.Root(this, out var body, out var buttons);
            _bar = new ProgressBar { Height = 6, Minimum = 0, Maximum = 1, IsIndeterminate = true, Margin = new Thickness(0, 12, 0, 8) };
            _pct = Ui.Text("准备中…", 11, Ui.Muted);
            body.Children.Add(_bar);
            body.Children.Add(_pct);
            if (cancelable)
            {
                var cancel = Ui.Btn("取消");
                cancel.Click += (s, e) => { _cts.Cancel(); Close(); };
                buttons.Children.Add(cancel);
            }
            Closing += (s, e) => { if (!_cts.IsCancellationRequested) _cts.Cancel(); };
        }

        public void SetProgress(double p)
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.Invoke(() => SetProgress(p)); return; }
            _bar.IsIndeterminate = false;
            _bar.Value = Math.Max(0, Math.Min(1, p));
            _pct.Text = $"{p * 100:0}%";
        }
    }
}
