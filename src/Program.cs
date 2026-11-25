using System.Runtime.InteropServices;

namespace SnippetsApp;

static class Program
{
    public const string ShowEventName = "Snippets.App.ShowPicker.v1";

    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--selftest")
            return SelfTest.Run(args.Length > 1 ? args[1] : "selftest.txt");

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        if (args.Length > 0 && args[0] == "--testpad")
        {
            Application.Run(new TestPad());
            return 0;
        }

        using var mutex = new Mutex(true, "Snippets.App.SingleInstance.v1", out bool isNew);
        if (!isNew)
        {
            // Already running: ask the running copy to open its window.
            try
            {
                using var ev = EventWaitHandle.OpenExisting(ShowEventName);
                AllowSetForegroundWindow(-1);
                ev.Set();
            }
            catch { }
            return 0;
        }

        Application.Run(new TrayApp());
        return 0;
    }
}
