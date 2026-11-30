using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace DeskOrganizer
{
    static class Program
    {
        static void LogError(object ex)
        {
            try
            {
                Directory.CreateDirectory(ConfigStore.DataDir);
                File.AppendAllText(Path.Combine(ConfigStore.DataDir, "error.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + ex + Environment.NewLine);
            }
            catch { }
        }

        // 通知正在运行的实例正常退出（托盘图标会被移除，桌面图标会恢复）
        public const string ExitEventName = "DeskOrganizer.Exit";

        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--exit")
            {
                EventWaitHandle exitEvent;
                if (EventWaitHandle.TryOpenExisting(ExitEventName, out exitEvent))
                    using (exitEvent) exitEvent.Set();
                return;
            }

            bool created;
            using (var mutex = new Mutex(true, "DeskOrganizer.SingleInstance", out created))
            {
                if (!created) return;
                Native.SetProcessDPIAware();
                Application.EnableVisualStyles();
                MenuStyle.Install();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (s, e) => LogError(e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => LogError(e.ExceptionObject);
                Application.Run(new TrayApp());
            }
        }
    }
}
