using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Threading;
using System.Windows.Forms;

namespace ACTU
{
    static class Program
    {
        private static Mutex SingleInstanceMutex;

        [STAThread]
        static void Main()
        {
            Theme.EnableCrispDpi();

            bool createdNew;
            SingleInstanceMutex = new Mutex(true, "ACTU_Workstation_SingleInstance_Mutex", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show("ACTU is already running! Check your Windows System Tray (bottom-right arrow) to open it.",
                    "ACTU Already Running", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls;
            }
            catch { }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            LlamaEngine.InitDirs();
            ToolsAndMemory.InitDirs();
            ForgeEngine.InitDirs();

            Icon appIcon = null;
            try
            {
                string icoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "actu.ico");
                if (File.Exists(icoPath)) appIcon = new Icon(icoPath);
                else appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch { appIcon = SystemIcons.Application; }

            Application.Run(new MainForm(appIcon));
        }
    }
}
