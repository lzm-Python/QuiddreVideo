using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace Quiddre
{
    /// <summary>
    /// 编辑器接口（/api/*）。桌面版和网页版共用同一套模型：
    /// 界面怎么摆随你，工程数据只有一份，落在 project.json / timeline-01.json 里。
    /// </summary>
    public static class EditorApi
    {
        static readonly object Gate = new object();
        static readonly object JobLock = new object();
        static readonly Dictionary<string, ApiServer.Job> Jobs = new Dictionary<string, ApiServer.Job>();
        static int _seq;

        static ProjectContext _ctx;
        static string _root;

        static readonly JsonSerializerOptions JS = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            WriteIndented = false,
            Converters = { new JsonStringEnumConverter() },
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        static readonly string[] VideoExt = { ".mp4", ".mov", ".mkv", ".avi", ".webm", ".flv", ".m4v", ".ts" };
        static readonly string[] ImageExt = { ".png", ".jpg", ".jpeg", ".bmp", ".webp", ".gif" };
        static readonly string[] AudioExt = { ".mp3", ".wav", ".m4a", ".aac", ".flac", ".ogg" };

        // ───────────── 工程上下文 ─────────────

        public static string DefaultProjectsDir
        {
            get
            {
                var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (string.IsNullOrWhiteSpace(docs)) docs = home;
                return Path.Combine(docs, "Quiddre Projects");
            }
        }

        static string LastProjectFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Quiddre Video", "last-project.txt");

        static void Remember(string dir)
        {
            try
            {
                var f = LastProjectFile;
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.WriteAllText(f, dir);
            }
            catch { }
        }

        static ProjectContext Ctx()
        {
            lock (Gate)
            {
                if (_ctx != null) return _ctx;

                // 先试着接着上次的工程，别每次都新建一个
                try
                {
                    var last = LastProjectFile;
                    if (File.Exists(last))
                    {
                        var d = File.ReadAllText(last).Trim();
                        if (Directory.Exists(d) && File.Exists(Path.Combine(d, "project.json")))
                        {
                            _ctx = ProjectContext.Open(d);
                            _root = d;
                            return _ctx;
                        }
                    }
                }
                catch { }

                var dir = Path.Combine(DefaultProjectsDir, "未命名项目");
                int n = 2;
                while (Directory.Exists(dir) && File.Exists(Path.Combine(dir, "project.json"))) dir = Path.Combine(DefaultProjectsDir, "未命名项目 " + n++);
                _ctx = ProjectContext.Create(dir, "未命名项目", 1920, 1080, 30);
                _root = dir;
                Remember(dir);
                return _ctx;
            }
        }

        public static string CurrentRoot { get { Ctx(); return _root; } }

        static void Save()
        {
            try { _ctx?.Save(); } catch (Exception ex) { Log("保存失败: " + ex.Message); }
        }

        static void Log(string s)
        {
            try
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Quiddre Video");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "core.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {s}{Environment.NewLine}");
            }
            catch { }
        }

        // ───────────── 路由 ─────────────

        public static bool Handle(TcpClient client, string method, string path, string query, string body, string range = null)
        {
            if (!path.StartsWith("/api/")) return false;
            var p = path.Substring(4).TrimEnd('/');
            if (p.Length == 0) p = "/";

            try
            {
                switch (method + " " + p)
                {
                    case "GET /state": State(client, query); return true;
                    case "POST /new": NewProject(client, body); return true;
                    case "POST /open": OpenProject(client, body); return true;
                    case "POST /save": SaveProject(client); return true;
                    case "POST /canvas": Canvas(client, body); return true;
                    case "POST /ui/theme": UiTheme(client, body); return true;

                    case "POST /import": Import(client, body); return true;
                    case "POST /upload": Upload(client, body); return true;
                    case "GET /thumb": Thumb(client, query); return true;
                    case "GET /file": FileStream(client, query, range); return true;
                    case "GET /browse": Browse(client, query); return true;
                    case "GET /projects": Projects(client); return true;

                    case "POST /clip/set": ClipSet(client, body); return true;
                    case "POST /clip/delete": ClipDelete(client, body); return true;
                    case "POST /clip/split": ClipSplit(client, body); return true;
                    case "POST /clip/duplicate": ClipDuplicate(client, body); return true;

                    case "POST /track/add": TrackAdd(client, body); return true;
                    case "POST /track/delete": TrackDelete(client, body); return true;
                    case "POST /track/update": TrackUpdate(client, body); return true;

                    case "POST /preview": Preview(client, body); return true;
                    case "POST /render": Render(client, body); return true;
                    case "GET /job": Job(client, query); return true;
                    case "GET /jobs": JobList(client); return true;
                    case "POST /frame": Frame(client, body); return true;
                    case "GET /frame": FrameQuery(client, query); return true;

                    case "POST /ai/subtitle": AiSubtitle(client, body); return true;
                    case "POST /ai/silence": AiSilence(client, body); return true;
                    case "POST /ai/scenes": AiScenes(client, body); return true;
                    case "POST /ai/tts": AiTts(client, body); return true;
                }
                return false;
            }
            catch (Exception ex)
            {
                ApiServer.Write(client, 500, new { ok = false, error = ex.Message });
                return true;
            }
        }

        // ───────────── 状态 ─────────────

        static object Snapshot(ProjectContext ctx)
        {
            return new
            {
                ok = true,
                root = ctx.Root,
                project = ctx.Project,
                timeline = ctx.Timeline,
                materials = ctx.Materials,
                length = ctx.Timeline.Length,
                version = ApiServer.Version
            };
        }

        static void State(TcpClient client, string query)
        {
            var ctx = Ctx();
            lock (Gate) ApiServer.Write(client, 200, Snapshot(ctx));
        }

        static void SaveProject(TcpClient client)
        {
            var ctx = Ctx();
            lock (Gate) Save();
            ApiServer.Write(client, 200, new { ok = true, root = ctx.Root });
        }

        static void NewProject(TcpClient client, string body)
        {
            var req = Parse<NewReq>(body) ?? new NewReq();
            var name = string.IsNullOrWhiteSpace(req.Name) ? "未命名项目" : req.Name.Trim();
            var dir = req.Dir;
            if (string.IsNullOrWhiteSpace(dir))
            {
                dir = Path.Combine(DefaultProjectsDir, name);
                int n = 2;
                while (Directory.Exists(dir)) dir = Path.Combine(DefaultProjectsDir, name + " " + n++);
            }
            int w = req.Width > 0 ? req.Width : 1920;
            int h = req.Height > 0 ? req.Height : 1080;
            double fps = req.Fps > 0 ? req.Fps : 30;
            lock (Gate)
            {
                _ctx = ProjectContext.Create(dir, name, w, h, fps);
                _root = dir;
                Remember(dir);
                ApiServer.Write(client, 200, Snapshot(_ctx));
            }
        }

        static void OpenProject(TcpClient client, string body)
        {
            var req = Parse<OpenReq>(body);
            var dir = req?.Dir;
            if (string.IsNullOrWhiteSpace(dir) || !File.Exists(Path.Combine(dir, "project.json")))
            {
                ApiServer.Write(client, 400, new { ok = false, error = "这里没有 Quiddre 工程：project.json 不存在" });
                return;
            }
            lock (Gate)
            {
                _ctx = ProjectContext.Open(dir);
                _root = dir;
                Remember(dir);
                ApiServer.Write(client, 200, Snapshot(_ctx));
            }
        }

        static void Canvas(TcpClient client, string body)
        {
            var req = Parse<CanvasReq>(body);
            var ctx = Ctx();
            lock (Gate)
            {
                if (req != null && req.Width > 0 && req.Height > 0)
                {
                    ctx.Timeline.Width = Math.Min(7680, req.Width);
                    ctx.Timeline.Height = Math.Min(7680, req.Height);
                    if (req.Fps > 0) ctx.Timeline.Fps = req.Fps;
                    Save();
                }
                ApiServer.Write(client, 200, Snapshot(ctx));
            }
        }

        /// <summary>界面主题（dark / light）随工程保存，网页端与桌面端共用同一个偏好。</summary>
        static void UiTheme(TcpClient client, string body)
        {
            var req = Parse<ThemeReq>(body);
            var t = (req?.Theme ?? "").Trim().ToLowerInvariant();
            if (t != "light" && t != "dark")
            {
                ApiServer.Write(client, 400, new { ok = false, error = "theme 只能是 light 或 dark" });
                return;
            }
            var ctx = Ctx();
            lock (Gate)
            {
                ctx.Project.UiTheme = t;
                Save();
                ApiServer.Write(client, 200, new { ok = true, theme = t });
            }
        }

        // ───────────── 素材 ─────────────

        static void Import(TcpClient client, string body)
        {
            var req = Parse<ImportReq>(body);
            var ctx = Ctx();
            var paths = req?.Paths ?? new List<string>();
            if (!string.IsNullOrWhiteSpace(req?.Path)) paths.Add(req.Path);
            var added = new List<MediaItem>();
            var bad = new List<string>();
            lock (Gate)
            {
                foreach (var raw in paths.Where(x => !string.IsNullOrWhiteSpace(x)))
                {
                    var path = raw;
                    try
                    {
                        if (!File.Exists(path)) { bad.Add(path); continue; }
                        var m = ctx.Import(path);
                        if (m != null) added.Add(m);
                    }
                    catch (Exception ex) { bad.Add(Path.GetFileName(path) + ": " + ex.Message); }
                }
                if (added.Count > 0) Save();
                ApiServer.Write(client, 200, new { ok = true, added, failed = bad, materials = ctx.Materials, length = ctx.Timeline.Length });
            }
        }

        static void Upload(TcpClient client, string body)
        {
            var req = Parse<UploadReq>(body);
            if (req == null || string.IsNullOrWhiteSpace(req.Data))
            {
                ApiServer.Write(client, 400, new { ok = false, error = "没有文件内容" });
                return;
            }
            var ctx = Ctx();
            var name = string.IsNullOrWhiteSpace(req.Name) ? "上传_" + DateTime.Now.ToString("HHmmss") + ".mp4" : req.Name;
            var dir = Path.Combine(ctx.Root, "media");
            Directory.CreateDirectory(dir);
            var target = Path.Combine(dir, name);
            try
            {
                var b64 = req.Data;
                var comma = b64.IndexOf(',');
                if (b64.StartsWith("data:") && comma > 0) b64 = b64.Substring(comma + 1);
                File.WriteAllBytes(target, Convert.FromBase64String(b64));
            }
            catch (Exception ex)
            {
                ApiServer.Write(client, 400, new { ok = false, error = "写入失败: " + ex.Message });
                return;
            }
            lock (Gate)
            {
                try
                {
                    var m = ctx.Import(target);
                    Save();
                    ApiServer.Write(client, 200, new { ok = true, material = m, materials = ctx.Materials });
                }
                catch (Exception ex) { ApiServer.Write(client, 500, new { ok = false, error = ex.Message }); }
            }
        }

        static void Thumb(TcpClient client, string query)
        {
            var ctx = Ctx();
            var id = Query(query, "id");
            var m = ctx.FindMaterial(id);
            if (m == null || string.IsNullOrWhiteSpace(m.Thumb) || !File.Exists(m.Thumb))
            {
                ApiServer.WriteRaw(client, 404, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("no thumb"));
                return;
            }
            ApiServer.WriteRaw(client, 200, "image/jpeg", File.ReadAllBytes(m.Thumb));
        }

        static void FileStream(TcpClient client, string query, string range)
        {
            var path = Query(query, "path");
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                ApiServer.WriteRaw(client, 404, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("not found"));
                return;
            }
            var ext = Path.GetExtension(path).ToLowerInvariant();
            var ct = ext == ".mp4" || ext == ".m4v" ? "video/mp4"
                : ext == ".webm" ? "video/webm"
                : ext == ".mkv" ? "video/x-matroska"
                : ext == ".mov" ? "video/quicktime"
                : ext == ".mp3" ? "audio/mpeg"
                : ext == ".wav" ? "audio/wav"
                : ext == ".m4a" ? "audio/mp4"
                : ext == ".png" ? "image/png"
                : ext == ".jpg" || ext == ".jpeg" ? "image/jpeg"
                : "application/octet-stream";
            try
            {
                // 支持 Range：浏览器里的 <video> 靠它才能拖动播放
                var fi = new FileInfo(path);
                long total = fi.Length, start = 0, end = total - 1;
                bool partial = false;
                if (!string.IsNullOrWhiteSpace(range) && range.StartsWith("bytes="))
                {
                    var spec = range.Substring(6).Split(',')[0].Trim();
                    var parts = spec.Split('-');
                    long a = 0, b = -1;
                    if (parts[0].Length > 0) long.TryParse(parts[0], out a);
                    if (parts.Length > 1 && parts[1].Length > 0) long.TryParse(parts[1], out b);
                    if (parts[0].Length == 0) { a = Math.Max(0, total - Math.Max(0, b)); b = total - 1; }
                    if (b < 0 || b >= total) b = total - 1;
                    if (a > b || a >= total)
                    {
                        var e416 = Encoding.ASCII.GetBytes($"HTTP/1.1 416 Range Not Satisfiable\r\nContent-Range: bytes */{total}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                        client.GetStream().Write(e416, 0, e416.Length);
                        return;
                    }
                    start = a; end = b; partial = true;
                }
                long len = end - start + 1;
                var head = $"HTTP/1.1 {(partial ? "206 Partial Content" : "200 OK")}\r\n" +
                           $"Content-Type: {ct}\r\n" +
                           "Accept-Ranges: bytes\r\n" +
                           $"Content-Length: {len}\r\n" +
                           (partial ? $"Content-Range: bytes {start}-{end}/{total}\r\n" : "") +
                           "Access-Control-Allow-Origin: *\r\n" +
                           "Cache-Control: no-store\r\n" +
                           "Connection: close\r\n\r\n";
                var stream = client.GetStream();
                var hb = Encoding.ASCII.GetBytes(head);
                stream.Write(hb, 0, hb.Length);
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    fs.Seek(start, SeekOrigin.Begin);
                    var buf = new byte[64 * 1024];
                    long left = len;
                    while (left > 0)
                    {
                        int n = fs.Read(buf, 0, (int)Math.Min(buf.Length, left));
                        if (n <= 0) break;
                        stream.Write(buf, 0, n);
                        left -= n;
                    }
                }
                stream.Flush();
            }
            catch (Exception ex)
            {
                try { ApiServer.WriteRaw(client, 500, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(ex.Message)); } catch { }
            }
        }

        static void Browse(TcpClient client, string query)
        {
            var dir = Query(query, "dir");
            if (string.IsNullOrWhiteSpace(dir))
                dir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!Directory.Exists(dir))
            {
                ApiServer.Write(client, 400, new { ok = false, error = "目录不存在" });
                return;
            }
            var items = new List<object>();
            try
            {
                foreach (var d in Directory.GetDirectories(dir).OrderBy(x => x))
                {
                    var di = new DirectoryInfo(d);
                    if (di.Name.StartsWith(".") || di.Name.StartsWith("$")) continue;
                    items.Add(new { name = di.Name, path = d, dir = true });
                }
                foreach (var f in Directory.GetFiles(dir).OrderBy(x => x))
                {
                    var ext = Path.GetExtension(f).ToLowerInvariant();
                    if (!VideoExt.Contains(ext) && !ImageExt.Contains(ext) && !AudioExt.Contains(ext)) continue;
                    var fi = new FileInfo(f);
                    items.Add(new { name = fi.Name, path = f, dir = false, size = fi.Length });
                }
            }
            catch (Exception ex)
            {
                ApiServer.Write(client, 500, new { ok = false, error = ex.Message });
                return;
            }
            var up = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            ApiServer.Write(client, 200, new { ok = true, dir, up, items });
        }

        static void Projects(TcpClient client)
        {
            var list = new List<object>();
            var root = DefaultProjectsDir;
            try
            {
                if (Directory.Exists(root))
                {
                    foreach (var d in Directory.GetDirectories(root))
                    {
                        var pf = Path.Combine(d, "project.json");
                        if (!File.Exists(pf)) continue;
                        try
                        {
                            var doc = JsonSerializer.Deserialize<ProjectDoc>(File.ReadAllText(pf), JS);
                            list.Add(new { name = doc?.Name ?? Path.GetFileName(d), path = d, updated = doc?.Updated });
                        }
                        catch { list.Add(new { name = Path.GetFileName(d), path = d, updated = (string)null }); }
                    }
                }
            }
            catch { }
            ApiServer.Write(client, 200, new { ok = true, dir = root, projects = list.OrderByDescending(x => ((dynamic)x).updated).ToList() });
        }

        // ───────────── 片段 ─────────────

        static void ClipSet(TcpClient client, string body)
        {
            var req = Parse<ClipSetReq>(body);
            if (req?.Clip == null) { ApiServer.Write(client, 400, new { ok = false, error = "缺少 clip" }); return; }
            var ctx = Ctx();
            lock (Gate)
            {
                var clip = req.Clip;
                if (clip.Kind == ClipKind.Text && clip.Text == null) clip.Text = new TextSpec();
                if (clip.Color == null) clip.Color = new ColorSpec();
                if (clip.Transition == null) clip.Transition = new TransitionSpec();
                clip.Duration = Math.Max(0.05, clip.Duration);
                clip.Start = Math.Max(0, clip.Start);

                Track target = ctx.Timeline.Tracks.FirstOrDefault(t => t.Id == req.TrackId);
                if (target == null)
                    target = clip.Kind == ClipKind.Audio || clip.Kind == ClipKind.Text
                        ? (ctx.Timeline.Tracks.FirstOrDefault(t => t.Type == (clip.Kind == ClipKind.Text ? TrackType.Text : TrackType.Audio))
                           ?? AddTrack(ctx.Timeline, clip.Kind == ClipKind.Text ? TrackType.Text : TrackType.Audio))
                        : (ctx.Timeline.Tracks.FirstOrDefault(t => t.Type == TrackType.Video) ?? AddTrack(ctx.Timeline, TrackType.Video));

                foreach (var t in ctx.Timeline.Tracks)
                {
                    var old = t.Clips.FirstOrDefault(c => c.Id == clip.Id);
                    if (old != null) t.Clips.Remove(old);
                }
                var mat = ctx.FindMaterial(clip.MaterialId);
                if (string.IsNullOrWhiteSpace(clip.Name) && mat != null) clip.Name = mat.Name;
                target.Clips.Add(clip);
                target.Clips = target.Clips.OrderBy(c => c.Start).ToList();
                Save();
                ApiServer.Write(client, 200, new { ok = true, timeline = ctx.Timeline, length = ctx.Timeline.Length });
            }
        }

        static void ClipDelete(TcpClient client, string body)
        {
            var req = Parse<IdReq>(body);
            var ctx = Ctx();
            lock (Gate)
            {
                foreach (var t in ctx.Timeline.Tracks)
                    t.Clips.RemoveAll(c => c.Id == req?.Id || (req?.Ids != null && req.Ids.Contains(c.Id)));
                Save();
                ApiServer.Write(client, 200, new { ok = true, timeline = ctx.Timeline, length = ctx.Timeline.Length });
            }
        }

        static void ClipSplit(TcpClient client, string body)
        {
            var req = Parse<SplitReq>(body);
            var ctx = Ctx();
            lock (Gate)
            {
                foreach (var t in ctx.Timeline.Tracks)
                {
                    var c = t.Clips.FirstOrDefault(x => x.Id == req?.Id);
                    if (c == null) continue;
                    var at = req.At;
                    var end = c.End;
                    if (at <= c.Start + 0.05 || at >= end - 0.05)
                    {
                        ApiServer.Write(client, 400, new { ok = false, error = "切开的位置不在片段中间" });
                        return;
                    }
                    var leftDur = at - c.Start;
                    var rightDur = end - at;
                    var right = c.Clone();
                    right.Start = at;
                    right.In = c.In + leftDur * Math.Max(0.1, c.Speed);
                    right.Duration = rightDur;
                    c.Duration = leftDur;
                    t.Clips.Add(right);
                    t.Clips = t.Clips.OrderBy(x => x.Start).ToList();
                    Save();
                    ApiServer.Write(client, 200, new { ok = true, timeline = ctx.Timeline, leftId = c.Id, rightId = right.Id });
                    return;
                }
                ApiServer.Write(client, 404, new { ok = false, error = "没找到片段" });
            }
        }

        static void ClipDuplicate(TcpClient client, string body)
        {
            var req = Parse<IdReq>(body);
            var ctx = Ctx();
            lock (Gate)
            {
                foreach (var t in ctx.Timeline.Tracks)
                {
                    var c = t.Clips.FirstOrDefault(x => x.Id == req?.Id);
                    if (c == null) continue;
                    var copy = c.Clone();
                    copy.Start = c.End;
                    t.Clips.Add(copy);
                    t.Clips = t.Clips.OrderBy(x => x.Start).ToList();
                    Save();
                    ApiServer.Write(client, 200, new { ok = true, timeline = ctx.Timeline, id = copy.Id });
                    return;
                }
                ApiServer.Write(client, 404, new { ok = false, error = "没找到片段" });
            }
        }

        static Track AddTrack(TimelineDoc doc, TrackType type)
        {
            var name = type == TrackType.Audio ? "音频 " : type == TrackType.Text ? "文字 " : "视频 ";
            var count = doc.Tracks.Count(t => t.Type == type) + 1;
            var track = new Track { Type = type, Name = name + count };
            doc.Tracks.Add(track);
            return track;
        }

        static void TrackAdd(TcpClient client, string body)
        {
            var req = Parse<TrackReq>(body);
            var ctx = Ctx();
            lock (Gate)
            {
                var type = (req?.Type ?? "video").ToLowerInvariant() == "audio" ? TrackType.Audio
                    : (req?.Type ?? "").ToLowerInvariant() == "text" ? TrackType.Text : TrackType.Video;
                var t = AddTrack(ctx.Timeline, type);
                if (!string.IsNullOrWhiteSpace(req?.Name)) t.Name = req.Name;
                Save();
                ApiServer.Write(client, 200, new { ok = true, timeline = ctx.Timeline, id = t.Id });
            }
        }

        static void TrackDelete(TcpClient client, string body)
        {
            var req = Parse<IdReq>(body);
            var ctx = Ctx();
            lock (Gate)
            {
                ctx.Timeline.Tracks.RemoveAll(t => t.Id == req?.Id);
                if (ctx.Timeline.Tracks.Count == 0) ctx.Timeline.Tracks.Add(new Track { Type = TrackType.Video, Name = "主轨" });
                Save();
                ApiServer.Write(client, 200, new { ok = true, timeline = ctx.Timeline });
            }
        }

        static void TrackUpdate(TcpClient client, string body)
        {
            var req = Parse<TrackReq>(body);
            var ctx = Ctx();
            lock (Gate)
            {
                var t = ctx.Timeline.Tracks.FirstOrDefault(x => x.Id == req?.Id);
                if (t == null) { ApiServer.Write(client, 404, new { ok = false, error = "没找到轨道" }); return; }
                if (!string.IsNullOrWhiteSpace(req.Name)) t.Name = req.Name;
                if (req.Muted.HasValue) t.Muted = req.Muted.Value;
                if (req.Hidden.HasValue) t.Hidden = req.Hidden.Value;
                Save();
                ApiServer.Write(client, 200, new { ok = true, timeline = ctx.Timeline });
            }
        }

        // ───────────── 渲染 ─────────────

        static void Preview(TcpClient client, string body)
        {
            var ctx = Ctx();
            double total = ctx.Timeline.Length;
            if (total <= 0.05) { ApiServer.Write(client, 400, new { ok = false, error = "时间线是空的" }); return; }
            var req = Parse<PreviewReq>(body);
            int w = req?.Width > 0 ? req.Width : 720;
            int h = (int)Math.Round(w * (double)ctx.Timeline.Height / Math.Max(1, ctx.Timeline.Width) / 2) * 2;
            var job = NewJob();
            var outPath = Path.Combine(ctx.PreviewDir, "web_preview.mp4");
            Directory.CreateDirectory(ctx.PreviewDir);
            Task.Run(() => RunRenderJob(job, 0, total, w, h, true, outPath, ctx));
            ApiServer.Write(client, 200, new { ok = true, jobId = job.Id, total });
        }

        static void Render(TcpClient client, string body)
        {
            var req = Parse<RenderReq>(body);
            var ctx = Ctx();
            double total = ctx.Timeline.Length;
            if (total <= 0.05) { ApiServer.Write(client, 400, new { ok = false, error = "时间线是空的" }); return; }
            int w = req?.Width > 0 ? req.Width : ctx.Timeline.Width;
            int h = req?.Height > 0 ? req.Height : ctx.Timeline.Height;
            var outPath = req?.Out;
            if (string.IsNullOrWhiteSpace(outPath))
            {
                var dir = Path.Combine(ctx.Root, "export");
                Directory.CreateDirectory(dir);
                outPath = Path.Combine(dir, (ctx.Project.Name ?? "导出") + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".mp4");
            }
            var job = NewJob();
            Task.Run(() => RunRenderJob(job, 0, total, w, h, false, outPath, ctx));
            ApiServer.Write(client, 200, new { ok = true, jobId = job.Id, total, outline = outPath });
        }

        static ApiServer.Job NewJob()
        {
            var job = new ApiServer.Job { Id = "j" + Interlocked.Increment(ref _seq) + DateTime.Now.ToString("HHmmss") };
            lock (JobLock) Jobs[job.Id] = job;
            return job;
        }

        static void RunRenderJob(ApiServer.Job job, double t0, double t1, int w, int h, bool preview, string outPath, ProjectContext ctx)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                job.State = "running";
                job.Total = Math.Max(0.1, t1 - t0);
                var plan = GraphBuilder.Build(ctx, t0, t1, w, h, preview, outPath, ctx.CacheDir);
                var tail = new List<string>();
                var rc = Ffmpeg.RunAsync(plan.Args, ctx.CacheDir, plan.Duration,
                    line =>
                    {
                        lock (tail)
                        {
                            if (string.IsNullOrWhiteSpace(line)) return;
                            tail.Add(line);
                            if (tail.Count > 4) tail.RemoveAt(0);
                        }
                        var m = System.Text.RegularExpressions.Regex.Match(line ?? "", @"time=(\d+):(\d+):(\d+(?:\.\d+)?)");
                        if (m.Success)
                        {
                            var sec = int.Parse(m.Groups[1].Value) * 3600 + int.Parse(m.Groups[2].Value) * 60 + double.Parse(m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture);
                            job.Progress = Math.Max(0, Math.Min(100, sec / job.Total * 100));
                        }
                    }, null, CancellationToken.None).GetAwaiter().GetResult();
                job.Elapsed = sw.Elapsed.TotalSeconds;
                if (rc == 0 && File.Exists(outPath))
                {
                    job.State = "done";
                    job.Progress = 100;
                    job.File = outPath;
                }
                else
                {
                    job.State = "failed";
                    job.Error = string.Join(" | ", tail);
                }
            }
            catch (Exception ex)
            {
                job.State = "failed";
                job.Error = ex.Message;
                job.Elapsed = sw.Elapsed.TotalSeconds;
            }
        }

        static void Job(TcpClient client, string query)
        {
            var id = Query(query, "id");
            ApiServer.Job job;
            lock (JobLock) Jobs.TryGetValue(id, out job);
            if (job == null) { ApiServer.Write(client, 404, new { ok = false, error = "没有这个任务" }); return; }
            ApiServer.Write(client, 200, new { ok = true, job });
        }

        static void JobList(TcpClient client)
        {
            List<ApiServer.Job> all;
            lock (JobLock) all = Jobs.Values.OrderByDescending(j => j.Id).Take(30).ToList();
            ApiServer.Write(client, 200, new { ok = true, jobs = all });
        }

        static void Frame(TcpClient client, string body)
        {
            var req = Parse<FrameReq>(body);
            DrawFrame(client, req?.T ?? 0, req?.Width > 0 ? req.Width : 640);
        }

        static void FrameQuery(TcpClient client, string query)
        {
            double.TryParse(Query(query, "t"), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var t);
            int.TryParse(Query(query, "w"), out var w);
            DrawFrame(client, t, w > 0 ? w : 640);
        }

        static void DrawFrame(TcpClient client, double tt, int ww)
        {
            var ctx = Ctx();
            var t = Math.Max(0, tt);
            int w = ww > 0 ? ww : 640;
            int h = (int)Math.Round(w * (double)ctx.Timeline.Height / Math.Max(1, ctx.Timeline.Width) / 2) * 2;
            var dir = Path.Combine(ctx.CacheDir, "frames");
            Directory.CreateDirectory(dir);
            var outPath = Path.Combine(dir, "f_" + Math.Round(t * 100).ToString("0") + "_" + w + ".png");
            try
            {
                try { if (File.Exists(outPath) && new FileInfo(outPath).Length < 200) File.Delete(outPath); } catch { }
                if (!File.Exists(outPath))
                {
                    var plan = GraphBuilder.Build(ctx, t, t + 0.2, w, h, true, outPath, ctx.CacheDir, true);
                    var log = Ffmpeg.RunCapture(Ffmpeg.Exe, plan.Args.ToArray(), 60000);
                    if (!File.Exists(outPath))
                    {
                        Log("抽帧失败: " + string.Join(" ", plan.Args));
                        Log("抽帧输出: " + (log ?? "").Trim());
                    }
                }
                if (File.Exists(outPath))
                {
                    ApiServer.WriteRaw(client, 200, "image/png", File.ReadAllBytes(outPath));
                    return;
                }
                ApiServer.WriteRaw(client, 500, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("抽帧失败"));
            }
            catch (Exception ex)
            {
                ApiServer.WriteRaw(client, 500, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(ex.Message));
            }
        }

        // ───────────── AI ─────────────

        static void AiSilence(TcpClient client, string body)
        {
            var req = Parse<IdReq>(body);
            var ctx = Ctx();
            var m = ctx.FindMaterial(req?.MaterialId ?? req?.Id);
            if (m == null) { ApiServer.Write(client, 404, new { ok = false, error = "没找到素材" }); return; }
            var segs = Ffmpeg.DetectSilence(m.Path);
            ApiServer.Write(client, 200, new { ok = true, segments = segs.Select(s => new { start = s.start, end = s.end }) });
        }

        static void AiScenes(TcpClient client, string body)
        {
            var req = Parse<IdReq>(body);
            var ctx = Ctx();
            var m = ctx.FindMaterial(req?.MaterialId ?? req?.Id);
            if (m == null) { ApiServer.Write(client, 404, new { ok = false, error = "没找到素材" }); return; }
            var cuts = Ffmpeg.DetectScenes(m.Path);
            ApiServer.Write(client, 200, new { ok = true, cuts });
        }

        static void AiSubtitle(TcpClient client, string body)
        {
            var req = Parse<SubtitleReq>(body);
            var ctx = Ctx();
            var m = ctx.FindMaterial(req?.MaterialId);
            if (m == null) { ApiServer.Write(client, 404, new { ok = false, error = "没找到素材" }); return; }
            Task.Run(() =>
            {
                try
                {
                    var wav = Path.Combine(ctx.TmpDir, "asr_" + m.Id + ".wav");
                    Ffmpeg.ExtractWav(m.Path, wav);
                    var model = AiTools.DefaultModelPath;
                    if (!File.Exists(model))
                    {
                        ApiServer.Write(client, 400, new { ok = false, error = "缺少语音模型，请先下载 ggml-base.bin 到 " + AiTools.ModelDir });
                        return;
                    }
                    var segs = AiTools.TranscribeAsync(wav, model, null, CancellationToken.None).GetAwaiter().GetResult();
                    ApiServer.Write(client, 200, new { ok = true, segments = segs });
                }
                catch (Exception ex)
                {
                    ApiServer.Write(client, 500, new { ok = false, error = ex.Message });
                }
            });
        }

        static void AiTts(TcpClient client, string body)
        {
            var req = Parse<TtsReq>(body);
            var ctx = Ctx();
            try
            {
                var outWav = Path.Combine(ctx.TmpDir, "tts_" + DateTime.Now.ToString("HHmmssfff") + ".wav");
                AiTools.Synthesize(req?.Text ?? "", outWav, req?.Voice);
                var m = ctx.Import(outWav);
                Save();
                ApiServer.Write(client, 200, new { ok = true, material = m, path = outWav });
            }
            catch (Exception ex)
            {
                ApiServer.Write(client, 500, new { ok = false, error = ex.Message });
            }
        }

        // ───────────── 工具 ─────────────

        static T Parse<T>(string body) where T : class
        {
            if (string.IsNullOrWhiteSpace(body)) return null;
            try { return JsonSerializer.Deserialize<T>(body, JS); } catch { return null; }
        }

        static string Query(string query, string key)
        {
            if (string.IsNullOrEmpty(query)) return null;
            foreach (var kv in query.Split('&'))
            {
                var i = kv.IndexOf('=');
                if (i <= 0) continue;
                if (kv.Substring(0, i) == key) return Uri.UnescapeDataString(kv.Substring(i + 1));
            }
            return null;
        }

        public class NewReq { public string Name { get; set; } public string Dir { get; set; } public int Width { get; set; } public int Height { get; set; } public double Fps { get; set; } }
        public class OpenReq { public string Dir { get; set; } }
        public class CanvasReq { public int Width { get; set; } public int Height { get; set; } public double Fps { get; set; } }
        public class ThemeReq { public string Theme { get; set; } }
        public class ImportReq { public string Path { get; set; } public List<string> Paths { get; set; } }
        public class UploadReq { public string Name { get; set; } public string Data { get; set; } }
        public class ClipSetReq { public string TrackId { get; set; } public Clip Clip { get; set; } }
        public class IdReq { public string Id { get; set; } public string MaterialId { get; set; } public List<string> Ids { get; set; } }
        public class SplitReq { public string Id { get; set; } public double At { get; set; } }
        public class TrackReq { public string Id { get; set; } public string Type { get; set; } public string Name { get; set; } public bool? Muted { get; set; } public bool? Hidden { get; set; } }
        public class PreviewReq { public int Width { get; set; } }
        public class RenderReq { public int Width { get; set; } public int Height { get; set; } public string Out { get; set; } }
        public class FrameReq { public double T { get; set; } public int Width { get; set; } }
        public class SubtitleReq { public string MaterialId { get; set; } }
        public class TtsReq { public string Text { get; set; } public string Voice { get; set; } }
    }
}
