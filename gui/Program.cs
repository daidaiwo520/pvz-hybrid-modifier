using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace PvzTrainerGui
{
    internal static class Program
    {
        private const string SingleInstanceMutexName = "Local\\PVZHE_Trainer_SingleInstance_v1";
        private const int SW_RESTORE = 9;

        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiFlag);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [STAThread]
        private static void Main()
        {
            bool createdNew;
            using (var mutex = new Mutex(true, SingleInstanceMutexName, out createdNew))
            {
                if (!createdNew)
                {
                    try
                    {
                        IntPtr existing = FindWindow(null, MainForm.WindowTitle);
                        if (existing != IntPtr.Zero)
                        {
                            ShowWindow(existing, SW_RESTORE);
                            SetForegroundWindow(existing);
                        }
                    }
                    catch { }
                    return;
                }

                try
                {
                    // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4
                    if (!SetProcessDpiAwarenessContext(new IntPtr(-4)))
                    {
                        SetProcessDPIAware();
                    }
                }
                catch
                {
                    try { SetProcessDPIAware(); } catch { }
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                try
                {
                    Application.Run(new MainForm());
                }
                finally
                {
                    Fonts.DisposeAll();
                }
            }
        }
    }
}
