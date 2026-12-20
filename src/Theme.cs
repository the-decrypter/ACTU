using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ACTU
{
    public static class Theme
    {
        public const string AppName = "ACTU";
        public const string AppFullName = "AI Creation Tool for the User";
        public const string AppVersion = "6.1.0";

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void ApplyDarkTitleBar(Window win, bool dark)
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(win).Handle;
                if (hwnd == IntPtr.Zero) return;
                int v = dark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, 20, ref v, sizeof(int));
            }
            catch { }
        }

        public static string FormatSeconds(int sec)
        {
            if (sec <= 0) return "00m 00s";
            int h = sec / 3600;
            int m = (sec % 3600) / 60;
            int s = sec % 60;
            if (h > 0) return string.Format("{0}h {1:D2}m {2:D2}s", h, m, s);
            return string.Format("{0:D2}m {1:D2}s", m, s);
        }
    }
}
