using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Quiddre
{
    public class TimelineView : FrameworkElement
    {
        public TimelineDoc Doc { get; set; }
        public double Pps { get; private set; } = 80;
        public double ScrollX { get; private set; } = 0;
        public double Playhead { get; set; } = 0;
        public Clip Selected { get; set; }

        public event Action<double> SeekRequested;
        public event Action<Clip> SelectionChanged;
        public event Action Changed;
        public event Action<string> Status;
        public event Action<MediaItem, double> MediaDropped;

        const double HeaderW = 78;
        const double RulerH = 26;

        bool dragging;
        int dragMode; // 0 移动, 1 左边缘, 2 右边缘, 3 播放头
        double dragOriginTime;
        double dragClipStart;
        double dragClipIn;
        double dragClipDur;
        Track dragTrack;

        public TimelineView()
        {
            Focusable = true;
            ClipToBounds = true;
            AllowDrop = true;
            DragOver += HandleDragOver;
            Drop += HandleDrop;
        }

        double RowHeight(Track t)
        {
            if (t.Type == TrackType.Audio) return 46;
            if (t.Type == TrackType.Text) return 40;
            return 64;
        }

        double TotalTrackHeight => Doc == null ? 0 : Doc.Tracks.Sum(RowHeight);

        double TrackTop(Track track)
        {
            double y = RulerH;
            foreach (var t in Doc.Tracks)
            {
                if (t == track) return y;
                y += RowHeight(t);
            }
            return y;
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x1A)), null, new Rect(0, 0, ActualWidth, ActualHeight));
            if (Doc == null) return;

            DrawRuler(dc);
            double y = RulerH;
            foreach (var track in Doc.Tracks)
            {
                double h = RowHeight(track);
                var laneBrush = new SolidColorBrush(track.Type == TrackType.Audio ? Color.FromRgb(0x1E, 0x22, 0x24) : Color.FromRgb(0x21, 0x21, 0x24));
                dc.DrawRectangle(laneBrush, null, new Rect(0, y, ActualWidth, h - 1));
                dc.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(0x2C, 0x2C, 0x30)), 1), new Point(0, y + h - 1), new Point(ActualWidth, y + h - 1));

                foreach (var clip in track.Clips)
                {
                    var x1 = HeaderW + clip.Start * Pps - ScrollX;
                    var x2 = HeaderW + clip.End * Pps - ScrollX;
                    if (x2 < HeaderW || x1 > ActualWidth) continue;
                    DrawClip(dc, clip, x1, y + 5, Math.Max(3, x2 - x1), h - 11, clip == Selected);
                }
                y += h;
            }

            DrawHeaders(dc);
            DrawPlayhead(dc);
            if (Doc.Length > 0)
            {
                double endX = HeaderW + Doc.Length * Pps - ScrollX;
                if (endX > HeaderW && endX < ActualWidth)
                    dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), 1), new Point(endX, 0), new Point(endX, ActualHeight));
            }
        }

        void DrawRuler(DrawingContext dc)
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x12, 0x12, 0x14)), null, new Rect(0, 0, ActualWidth, RulerH));
            var step = Pps >= 140 ? 1.0 : (Pps >= 60 ? 2.0 : 5.0);
            var startT = ScrollX / Pps;
            var endT = (ScrollX + ActualWidth) / Pps;
            var pen = new Pen(new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x40)), 1);
            var textBrush = new SolidColorBrush(Color.FromRgb(0x8A, 0x8A, 0x92));
            var tf = new Typeface("Segoe UI");
            var first = Math.Floor(startT / step) * step;
            for (double t = first; t <= endT; t += step)
            {
                if (t < 0) continue;
                double x = HeaderW + t * Pps - ScrollX;
                dc.DrawLine(pen, new Point(x, RulerH - 7), new Point(x, RulerH));
                var label = TimeText(t);
                var ft = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, 10, textBrush, 1.0);
                dc.DrawText(ft, new Point(x + 3, 5));
            }
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x38)), 1), new Point(0, RulerH), new Point(ActualWidth, RulerH));
        }

        void DrawHeaders(DrawingContext dc)
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x1A, 0x1A, 0x1D)), null, new Rect(0, 0, HeaderW, ActualHeight));
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x38)), 1), new Point(HeaderW, 0), new Point(HeaderW, ActualHeight));
            double y = RulerH;
            var tf = new Typeface("Microsoft YaHei");
            foreach (var track in Doc.Tracks)
            {
                double h = RowHeight(track);
                var brush = new SolidColorBrush(track.Type == TrackType.Audio ? Color.FromRgb(0x4F, 0xC3, 0x8A)
                    : track.Type == TrackType.Text ? Color.FromRgb(0xD8, 0xB8, 0x5A) : Color.FromRgb(0x5B, 0x8D, 0xFF));
                dc.DrawRectangle(brush, null, new Rect(6, y + (h - 3) / 2 - 9, 3, 18));
                var ft = new FormattedText(track.Name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, 11, new SolidColorBrush(Color.FromRgb(0xB8, 0xB8, 0xC0)), 1.0);
                dc.DrawText(ft, new Point(14, y + (h - 15) / 2));
                y += h;
            }
        }

        void DrawClip(DrawingContext dc, Clip clip, double x, double y, double w, double h, bool sel)
        {
            Color fill = clip.Kind == ClipKind.Audio ? Color.FromRgb(0x1E, 0x4D, 0x38)
                : clip.Kind == ClipKind.Text ? Color.FromRgb(0x4A, 0x3E, 0x18)
                : Color.FromRgb(0x22, 0x36, 0x63);
            var brush = new SolidColorBrush(fill);
            var border = sel ? new Pen(new SolidColorBrush(Color.FromRgb(0xF2, 0xC9, 0x5C)), 2)
                             : new Pen(new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), 1);
            dc.DrawRoundedRectangle(brush, border, new Rect(x, y, w, h), 4, 4);

            if (w > 30)
            {
                var name = clip.Kind == ClipKind.Text ? (clip.Text?.Content ?? "文字") : clip.Name;
                if (string.IsNullOrWhiteSpace(name)) name = clip.Kind.ToString();
                var tf = new Typeface("Microsoft YaHei");
                var ft = new FormattedText(name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, 11,
                    new SolidColorBrush(Color.FromRgb(0xEC, 0xEC, 0xF0)), 1.0);
                ft.MaxTextWidth = Math.Max(10, w - 12);
                ft.MaxLineCount = 1;
                ft.Trimming = TextTrimming.CharacterEllipsis;
                dc.DrawText(ft, new Point(x + 6, y + 6));
                if (h > 30)
                {
                    var d = new FormattedText(TimeText(clip.Duration), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, 9,
                        new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)), 1.0);
                    dc.DrawText(d, new Point(x + 6, y + h - 16));
                }
            }
            if (sel)
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xF2, 0xC9, 0x5C)), null, new Rect(x - 3, y + h / 2 - 9, 3, 18));
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xF2, 0xC9, 0x5C)), null, new Rect(x + w, y + h / 2 - 9, 3, 18));
            }
        }

        void DrawPlayhead(DrawingContext dc)
        {
            double x = HeaderW + Playhead * Pps - ScrollX;
            if (x < HeaderW || x > ActualWidth) return;
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(0xF2, 0x5C, 0x5C)), 2), new Point(x, 0), new Point(x, ActualHeight));
            var tri = new StreamGeometry();
            using (var g = tri.Open())
            {
                g.BeginFigure(new Point(x - 6, 0), true, true);
                g.LineTo(new Point(x + 6, 0), true, false);
                g.LineTo(new Point(x, 9), true, false);
            }
            dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0xF2, 0x5C, 0x5C)), null, tri);
        }

        public string TimeText(double t)
        {
            if (t < 0) t = 0;
            var h = (int)(t / 3600);
            var m = (int)((t % 3600) / 60);
            var s = (int)(t % 60);
            var f = (int)Math.Round((t - Math.Floor(t)) * 100);
            return h > 0 ? $"{h}:{m:00}:{s:00}.{f:00}" : $"{m:00}:{s:00}.{f:00}";
        }

        Track TrackAt(Point p)
        {
            if (Doc == null) return null;
            double y = RulerH;
            foreach (var t in Doc.Tracks)
            {
                var h = RowHeight(t);
                if (p.Y >= y && p.Y < y + h) return t;
                y += h;
            }
            return null;
        }

        double TimeAt(double x) => Math.Max(0, (x - HeaderW + ScrollX) / Pps);

        Clip ClipAt(Track t, double time, out int mode)
        {
            mode = 0;
            foreach (var c in t.Clips)
            {
                if (time >= c.Start - 4 / Pps && time <= c.End + 4 / Pps)
                {
                    if (Math.Abs(time - c.Start) <= 6 / Pps) mode = 1;
                    else if (Math.Abs(time - c.End) <= 6 / Pps) mode = 2;
                    else mode = 0;
                    return c;
                }
            }
            return null;
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (Doc == null) return;
            Focus();
            var p = e.GetPosition(this);
            if (p.Y < RulerH || p.X < HeaderW)
            {
                if (p.X >= HeaderW)
                {
                    Playhead = TimeAt(p.X);
                    SeekRequested?.Invoke(Playhead);
                    InvalidateVisual();
                }
                if (p.Y < RulerH)
                {
                    dragMode = 3;
                    dragging = true;
                    CaptureMouse();
                }
                return;
            }
            var track = TrackAt(p);
            if (track == null) return;
            var time = TimeAt(p.X);
            int mode;
            var clip = ClipAt(track, time, out mode);
            if (clip != null)
            {
                Selected = clip;
                SelectionChanged?.Invoke(clip);
                dragClipStart = clip.Start; dragClipIn = clip.In; dragClipDur = clip.Duration;
                dragOriginTime = time; dragMode = mode; dragging = true; dragTrack = track;
                CaptureMouse();
            }
            else
            {
                Selected = null;
                SelectionChanged?.Invoke(null);
                Playhead = time;
                SeekRequested?.Invoke(Playhead);
                dragging = true; dragMode = 3; dragTrack = track;
                CaptureMouse();
            }
            InvalidateVisual();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (Doc == null) return;
            var p = e.GetPosition(this);
            if (dragging && Selected != null && dragMode < 3)
            {
                var t = TimeAt(p.X);
                if (dragMode == 0)
                {
                    var newStart = Math.Max(0, dragClipStart + (t - dragOriginTime));
                    Selected.Start = SnapValue(newStart, Selected);
                    if (Selected.Start < 0) Selected.Start = 0;
                }
                else if (dragMode == 1)
                {
                    var delta = SnapValue(t, Selected) - dragClipStart;
                    if (delta > 0 && dragClipDur - delta >= 0.1)
                    {
                        Selected.Start = dragClipStart + delta;
                        Selected.In = Math.Max(0, dragClipIn + delta * Selected.Speed);
                        Selected.Duration = dragClipDur - delta;
                    }
                }
                else if (dragMode == 2)
                {
                    var end = Math.Max(Selected.Start + 0.1, SnapValue(t, Selected));
                    Selected.Duration = end - Selected.Start;
                }
                Changed?.Invoke();
                InvalidateVisual();
                return;
            }
            if (dragging && dragMode == 3)
            {
                Playhead = TimeAt(p.X);
                SeekRequested?.Invoke(Playhead);
                InvalidateVisual();
                return;
            }
            if (p.Y > RulerH && p.X > HeaderW)
            {
                var track = TrackAt(p);
                if (track != null)
                {
                    int mode;
                    var clip = ClipAt(track, TimeAt(p.X), out mode);
                    Cursor = clip == null ? Cursors.Arrow : (mode == 1 || mode == 2 ? Cursors.SizeWE : Cursors.SizeAll);
                    return;
                }
            }
            Cursor = Cursors.Arrow;
        }

        double SnapValue(double t, Clip except)
        {
            const double tol = 8;
            var candidates = new List<double> { 0, Playhead, Math.Round(t * 10) / 10 };
            foreach (var track in Doc.Tracks)
                foreach (var c in track.Clips)
                {
                    if (c == except) continue;
                    candidates.Add(c.Start); candidates.Add(c.End);
                }
            double best = t; double bestDist = tol / Pps;
            foreach (var c in candidates)
                if (Math.Abs(c - t) < Math.Abs(best - t) && Math.Abs(c - t) < bestDist) best = c;
            return Math.Max(0, best);
        }

        double SnapTime(double t, Clip c) => SnapValue(t, c);

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (dragging) { dragging = false; ReleaseMouseCapture(); Changed?.Invoke(); }
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                var pos = e.GetPosition(this);
                var tAt = TimeAt(pos.X);
                Pps = Math.Max(16, Math.Min(420, Pps * (e.Delta > 0 ? 1.2 : 0.83)));
                ScrollX = Math.Max(0, tAt * Pps - (pos.X - HeaderW));
            }
            else
            {
                ScrollX = Math.Max(0, ScrollX - e.Delta * 0.5);
            }
            InvalidateVisual();
            e.Handled = true;
        }

        public void SetPlayhead(double t)
        {
            Playhead = t;
            var viewEnd = (ScrollX + ActualWidth - HeaderW) / Pps;
            if (t > viewEnd - 0.5) ScrollX = Math.Max(0, t * Pps - (ActualWidth - HeaderW) * 0.6);
            else if (t * Pps < ScrollX) ScrollX = Math.Max(0, t * Pps - 40);
            InvalidateVisual();
        }

        public void ZoomFit()
        {
            var len = Doc?.Length ?? 0;
            if (len > 1 && ActualWidth > 200)
                Pps = Math.Max(16, Math.Min(420, (ActualWidth - HeaderW - 40) / len));
            ScrollX = 0;
            InvalidateVisual();
        }

        void HandleDragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent("QuiddreMedia")) { e.Effects = DragDropEffects.Copy; e.Handled = true; }
        }

        void HandleDrop(object sender, DragEventArgs e)
        {
            var item = e.Data.GetData("QuiddreMedia") as MediaItem;
            if (item == null) return;
            var p = e.GetPosition(this);
            MediaDropped?.Invoke(item, Math.Max(0, TimeAt(p.X)));
            e.Handled = true;
        }
    }
}
