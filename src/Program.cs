using System;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Net;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace ACTU
{
    public static class Program
    {
        private static Mutex SingleInstanceMutex;
#if ACTU_DESIGN_PREVIEW
        public static readonly bool DesignPreview = true;
#else
        public static readonly bool DesignPreview = false;
#endif

        private static void UsePreviewDirectories()
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ACTU-v7-preview");
            LlamaEngine.AppDataDir = root;
            LlamaEngine.EngineDir = Path.Combine(root, "llama-engine");
            LlamaEngine.GgufDir = Path.Combine(root, "GGUF-Models");
            LlamaEngine.ServerPort = 18081;
            ForgeEngine.AgentsDir = Path.Combine(root, "Created-AIs");
            ForgeEngine.VenvDir = Path.Combine(root, "trainer-venv");
            ToolsAndMemory.KnowledgeDir = Path.Combine(root, "knowledge");
            ToolsAndMemory.ChatsDir = Path.Combine(root, "Chats");
            ToolsAndMemory.MemoryDir = Path.Combine(root, "Memories");
        }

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

        private const string OpenPipe = "ACTU_Open_File_613";

        private static bool ForwardOpenFile(string path)
        {
            try
            {
                using (var pipe = new NamedPipeClientStream(".", OpenPipe, PipeDirection.Out))
                {
                    pipe.Connect(2500);
                    using (var writer = new BinaryWriter(pipe)) writer.Write(path);
                }
                return true;
            }
            catch (IOException) { return false; }
            catch (TimeoutException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private static void ListenForOpenFiles(MainWindow window)
        {
            var security = new PipeSecurity();
            security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
            var listener = new Thread(delegate()
            {
                try
                {
                    while (!window.Dispatcher.HasShutdownStarted)
                    {
                        using (var pipe = new NamedPipeServerStream(OpenPipe, PipeDirection.In, 1,
                            PipeTransmissionMode.Byte, PipeOptions.None, 4096, 4096, security))
                        {
                            pipe.WaitForConnection();
                            string path;
                            try { using (var reader = new BinaryReader(pipe)) path = reader.ReadString(); }
                            catch (IOException) { continue; }
                            window.Dispatcher.BeginInvoke(new Action(delegate { window.OpenActuFile(path); }));
                        }
                    }
                }
                catch (Exception ex) { LogCrash("Open file listener", ex); }
            });
            listener.IsBackground = true;
            listener.Start();
        }

        private static void DeleteKnowledgeDirectory(string path)
        {
            if (!Directory.Exists(path)) return;
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            {
                Directory.Delete(path);
                return;
            }
            foreach (string file in Directory.EnumerateFiles(path))
            {
                if ((File.GetAttributes(file) & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) == FileAttributes.ReadOnly)
                    File.SetAttributes(file, File.GetAttributes(file) & ~FileAttributes.ReadOnly);
                File.Delete(file);
            }
            foreach (string directory in Directory.EnumerateDirectories(path)) DeleteKnowledgeDirectory(directory);
            Directory.Delete(path);
        }

        [STAThread]
        public static void Main(string[] args)
        {
            bool reset = args.Length == 1 && args[0] == "--reset-knowledge";
            string openPath = args.Length == 2 && args[0] == "--open" ? args[1] : null;
            bool createdNew;
            if (DesignPreview)
            {
                UsePreviewDirectories();
                if (reset) { Environment.ExitCode = 2; return; }
            }
            SingleInstanceMutex = new Mutex(true, DesignPreview ? "ACTU_v7_design_preview" : "ACTU_Native_WPF_SingleInstance_v4", out createdNew);
            if (!createdNew)
            {
                if (reset) { Environment.ExitCode = 2; return; }
                if (!DesignPreview && openPath != null && ForwardOpenFile(openPath)) return;
                MessageBox.Show("LMT or ACTU is already running! Check your Windows System Tray (bottom-right arrow) to open it.",
                    "LMT already running", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (reset)
            {
                try
                {
                    DeleteKnowledgeDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "knowledge"));
                    DeleteKnowledgeDirectory(Path.Combine(LlamaEngine.AppDataDir, "knowledge"));
                }
                catch (Exception ex) { LogCrash("Reset knowledge", ex); Environment.ExitCode = 1; }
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
            try { ResearchEngine.InitDirs(); }
            catch (Exception ex)
            {
                LogCrash("Knowledge migration", ex);
                MessageBox.Show("LMT could not prepare the sorted knowledge folder. " + ex.Message, "ACTU knowledge storage");
                return;
            }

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
            if (!DesignPreview) ListenForOpenFiles(win);
            if (openPath != null) win.Dispatcher.BeginInvoke(new Action(delegate { win.OpenActuFile(openPath); }));
            app.Run(win);
        }
    }
}
