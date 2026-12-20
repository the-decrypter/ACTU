using System;
using System.Net;
using System.Threading;
using System.Windows;

namespace ACTU
{
    public static class Program
    {
        private static Mutex SingleInstanceMutex;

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
            WpfTheme.LoadInto(app);
            MainWindow win = new MainWindow();
            app.MainWindow = win;
            app.Run(win);
        }
    }
}
