using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace Quiddre
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            DispatcherUnhandledException += (s, a) =>
            {
                Log(a.Exception);
                var args0 = Environment.GetCommandLineArgs();
                if (args0.Length > 1 && args0[1] == "--selftest") { a.Handled = true; Shutdown(1); return; }
                MessageBox.Show("Quiddre Video 遇到错误：\n" + a.Exception.Message, "Quiddre Video");
                a.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += (s, a) => Log((Exception)a.ExceptionObject);
            base.OnStartup(e);
            Settings.Load();

            var args = Environment.GetCommandLineArgs();
            if (args.Length > 1 && args[1] == "--selftest")
            {
                int rc = 1;
                var th = new System.Threading.Thread(() => { rc = SelfTest.Run() ? 0 : 1; });
                th.Start();
                th.Join();
                Shutdown(rc);
                return;
            }
            if (args.Length > 2 && args[1] == "--open" && System.IO.Directory.Exists(args[2]))
            {
                Settings.Current.LastProject = args[2];
                Settings.Save();
            }
            new MainWindow().Show();
        }

        static void Log(Exception ex)
        {
            try
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Quiddre Video");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "crash.log"),
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
            }
            catch { }
        }
    }
}
