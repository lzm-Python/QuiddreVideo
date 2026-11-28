using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Speech.Synthesis;
using System.Threading;
using System.Threading.Tasks;
using Whisper.net;

namespace Quiddre
{
    public class SubtitleSeg
    {
        public double Start;
        public double End;
        public string Text;
    }

    public static class AiTools
    {
        public static List<(string name, string culture)> Voices()
        {
            var list = new List<(string, string)>();
            try
            {
                using var synth = new SpeechSynthesizer();
                foreach (var v in synth.GetInstalledVoices())
                {
                    if (!v.Enabled) continue;
                    list.Add((v.VoiceInfo.Name, v.VoiceInfo.Culture.Name));
                }
            }
            catch { }
            return list;
        }

        public static string DefaultVoice()
        {
            var all = Voices();
            foreach (var v in all) if (v.culture.StartsWith("zh")) return v.name;
            return all.Count > 0 ? all[0].name : null;
        }

        public static void Synthesize(string text, string outWav, string voice, int rate = 0)
        {
            using var synth = new SpeechSynthesizer();
            try { if (voice != null) synth.SelectVoice(voice); } catch { }
            synth.Rate = Math.Max(-5, Math.Min(5, rate));
            synth.SetOutputToWaveFile(outWav);
            synth.Speak(text);
            synth.SetOutputToNull();
        }

        public static string ModelDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Quiddre Video", "models");
        public static string DefaultModelPath => Path.Combine(ModelDir, "ggml-base.bin");
        public const string ModelUrl = "https://hf-mirror.com/ggerganov/whisper.cpp/resolve/main/ggml-base.bin";

        public static async Task DownloadModel(string dest, Action<double> progress, CancellationToken ct)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
            using var resp = await http.GetAsync(ModelUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();
            var total = resp.Content.Headers.ContentLength ?? 0;
            await using var input = await resp.Content.ReadAsStreamAsync(ct);
            await using var output = File.Create(dest + ".part");
            var buf = new byte[81920];
            long read = 0;
            int n;
            while ((n = await input.ReadAsync(buf, 0, buf.Length, ct)) > 0)
            {
                await output.WriteAsync(buf, 0, n, ct);
                read += n;
                if (total > 0) progress?.Invoke((double)read / total);
            }
            output.Close();
            if (File.Exists(dest)) File.Delete(dest);
            File.Move(dest + ".part", dest);
        }

        public static async Task<List<SubtitleSeg>> TranscribeAsync(string wavPath, string modelPath, Action<string> log, CancellationToken ct)
        {
            var list = new List<SubtitleSeg>();
            using var factory = WhisperFactory.FromPath(modelPath);
            var builder = factory.CreateBuilder().WithLanguage("zh")
                .WithThreads(Math.Max(2, Environment.ProcessorCount - 1));
            using var processor = builder.Build();
            await using var fs = File.OpenRead(wavPath);
            await foreach (var seg in processor.ProcessAsync(fs, ct))
            {
                var text = (seg.Text ?? "").Trim();
                if (string.IsNullOrWhiteSpace(text)) continue;
                list.Add(new SubtitleSeg { Start = seg.Start.TotalSeconds, End = seg.End.TotalSeconds, Text = text });
            }
            return list;
        }
    }
}
