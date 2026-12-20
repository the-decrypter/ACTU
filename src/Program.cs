using System;
using System.IO;
using System.Net;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace ACTU
{
    public static class Program
    {
        private static Mutex SingleInstanceMutex;

        private static void LogCrash(string where, Exception ex)
        {
            try
            {
                LlamaEngine.InitDirs();
                string logPath = Path.Combine(LlamaEngine.AppDataDir, "crash.log");
                File.AppendAllText(logPath, "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + where + ": " + (ex != null ? ex.ToString() : "Unknown") + "\r\n\r\n");
            }
            catch { }
        }

        [STAThread]
        public static void Main()
        {
            bool createdNew;
            SingleInstanceMutex = new Mutex(true, "ACTU_Native_WPF_SingleInstance_v4", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show("ACTU is already running! Check your Windows System Tray (bottom-right arrow) to open it.",
                    "ACTU Already Running", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            AppDomain.CurrentDomain.UnhandledException += new UnhandledExceptionEventHandler(delegate(object s, UnhandledExceptionEventArgs e)
            {
                LogCrash("AppDomain", e.ExceptionObject as Exception);
            });

            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls;
                ServicePointManager.DefaultConnectionLimit = 256;
                ServicePointManager.Expect100Continue = false;
                ServicePointManager.UseNagleAlgorithm = false;
                ThreadPool.SetMinThreads(128, 128);
            }
            catch { }

            LlamaEngine.InitDirs();
            ToolsAndMemory.InitDirs();
            ForgeEngine.InitDirs();
            ResearchEngine.InitDirs();

            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            app.DispatcherUnhandledException += new DispatcherUnhandledExceptionEventHandler(delegate(object s, DispatcherUnhandledExceptionEventArgs e)
            {
                LogCrash("UI", e.Exception);
                e.Handled = true;
            });

            WpfTheme.LoadInto(app);
            MainWindow win = new MainWindow();
            app.MainWindow = win;
            app.Run(win);
        }
    }
}
