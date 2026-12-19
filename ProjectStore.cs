using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Quiddre
{
    public class ProjectContext
    {
        public string Root { get; set; }
        public ProjectDoc Project { get; set; }
        public TimelineDoc Timeline { get; set; }
        public List<MediaItem> Materials { get; set; } = new List<MediaItem>();

        public string ProjectFile => Path.Combine(Root, "project.json");
        public string TimelineFile => Path.Combine(Root, "timelines", "timeline-01.json");
        public string MaterialsFile => Path.Combine(Root, "materials", "materials.json");
        public string CacheDir => Path.Combine(Root, "cache");
        public string PreviewDir => Path.Combine(CacheDir, "preview");
        public string ThumbDir => Path.Combine(CacheDir, "thumb");
        public string TmpDir => Path.Combine(CacheDir, "tmp");
        public string TxtDir => Path.Combine(TmpDir, "txt");

        static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
        {
            WriteIndented = true,
            Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
        };

        public static ProjectContext Create(string root, string name, int w, int h, double fps)
        {
            Directory.CreateDirectory(root);
            var ctx = new ProjectContext
            {
                Root = root,
                Project = new ProjectDoc { Name = name, Width = w, Height = h, Fps = fps },
                Timeline = TimelineDoc.CreateDefault()
            };
            ctx.Timeline.Width = w; ctx.Timeline.Height = h; ctx.Timeline.Fps = fps;
            ctx.EnsureDirs();
            ctx.Save();
            return ctx;
        }

        public void EnsureDirs()
        {
            foreach (var d in new[] { CacheDir, PreviewDir, ThumbDir, TmpDir, TxtDir, Path.GetDirectoryName(TimelineFile), Path.GetDirectoryName(MaterialsFile) })
                Directory.CreateDirectory(d);
        }

        public static ProjectContext Open(string root)
        {
            var ctx = new ProjectContext { Root = root };
            ctx.Project = JsonSerializer.Deserialize<ProjectDoc>(File.ReadAllText(Path.Combine(root, "project.json")), JsonOpts);
            ctx.Timeline = JsonSerializer.Deserialize<TimelineDoc>(File.ReadAllText(Path.Combine(root, "timelines", "timeline-01.json")), JsonOpts);
            var mf = Path.Combine(root, "materials", "materials.json");
            if (File.Exists(mf)) ctx.Materials = JsonSerializer.Deserialize<List<MediaItem>>(File.ReadAllText(mf), JsonOpts) ?? new List<MediaItem>();
            ctx.EnsureDirs();
            return ctx;
        }

        public void Save()
        {
            EnsureDirs();
            Project.Updated = DateTime.Now.ToString("s");
            Project.Width = Timeline.Width; Project.Height = Timeline.Height; Project.Fps = Timeline.Fps;
            File.WriteAllText(ProjectFile, JsonSerializer.Serialize(Project, JsonOpts));
            File.WriteAllText(TimelineFile, JsonSerializer.Serialize(Timeline, JsonOpts));
            File.WriteAllText(MaterialsFile, JsonSerializer.Serialize(Materials, JsonOpts));
        }

        public MediaItem Import(string path)
        {
            var existing = Materials.FirstOrDefault(m => string.Equals(m.Path, path, StringComparison.OrdinalIgnoreCase));
            if (existing != null) return existing;
            var thumb = Path.Combine(ThumbDir, Guid.NewGuid().ToString("N") + ".jpg");
            var item = Ffmpeg.ProbeMedia(path, thumb);
            if (item.Duration <= 0) item.Duration = 5;
            Materials.Add(item);
            Save();
            return item;
        }

        public MediaItem FindMaterial(string id) => Materials.FirstOrDefault(m => m.Id == id);

        public void CleanCache(int days)
        {
            try
            {
                if (!Directory.Exists(PreviewDir)) return;
                var limit = DateTime.Now.AddDays(-Math.Max(1, days));
                foreach (var f in Directory.GetFiles(PreviewDir, "*.mp4", SearchOption.TopDirectoryOnly))
                    if (File.GetLastWriteTime(f) < limit) File.Delete(f);
            }
            catch { }
        }
    }

    public static class Settings
    {
        public static AppSettings Current = new AppSettings();
        static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Quiddre Video", "settings.json");

        /// <summary>设置文件的绝对路径，界面上要把这个路径显示出来，用户才知道自己改的是哪一份。</summary>
        public static string JsonPath => FilePath;

        /// <summary>原样读出设置文件。文件不存在就现生成一份当前默认值，别让用户面对空白。</summary>
        public static string ReadJson()
        {
            try
            {
                if (File.Exists(FilePath)) return File.ReadAllText(FilePath);
            }
            catch { }
            return JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true });
        }

        /// <summary>整份覆盖。先反序列化验证一遍，写不进去就别把文件搞坏。</summary>
        public static void WriteJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new ArgumentException("内容为空");
            var obj = JsonSerializer.Deserialize<AppSettings>(json);
            if (obj == null) throw new ArgumentException("解析不出设置对象");
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, json);
            Load();
        }

        public static void Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    Current = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
            }
            catch { Current = new AppSettings(); }
            if (string.IsNullOrWhiteSpace(Current.FontPath))
            {
                var candidates = new[] { @"C:\Windows\Fonts\simhei.ttf", @"C:\Windows\Fonts\Deng.ttf", @"C:\Windows\Fonts\arial.ttf" };
                Current.FontPath = candidates.FirstOrDefault(File.Exists) ?? @"C:\Windows\Fonts\simhei.ttf";
            }
            Ffmpeg.Init(Current);
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
        }
    }
}
