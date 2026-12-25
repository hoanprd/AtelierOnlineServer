using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AOPrivateServer.Launcher;

internal static class Program
{
    private const int HwndBroadcast = 0xFFFF;
    private const int SwRestore = 9;
    private const string SingleInstanceMutexName = @"Local\AOOfflineServer_Launcher_SingleInstance";

    internal static readonly uint WmShowMe = RegisterWindowMessage("WM_AOOFFLINESERVER_LAUNCHER_SHOWME");

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string lpString);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private static bool _restartRequested;

    internal static void RequestRestartOnExit() => _restartRequested = true;

    [STAThread]
    private static void Main(string[] args)
    {
        bool waitRestart = args.Any(a => string.Equals(a, "--wait-restart", StringComparison.OrdinalIgnoreCase));
        Mutex? mutex = null;
        bool createdNew = false;

        int maxWaitMs = waitRestart ? 6000 : 0;
        var sw = Stopwatch.StartNew();
        do
        {
            mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out createdNew);
            if (createdNew) break;
            mutex.Dispose();
            mutex = null;
            if (sw.ElapsedMilliseconds >= maxWaitMs) break;
            Thread.Sleep(150);
        } while (true);

        if (!createdNew || mutex is null)
        {
            ActivateExistingInstance();
            return;
        }

        try
        {
            var appRoot = Models.LauncherSettings.FindRepoRoot();
            var settings = Models.LauncherSettings.Load(appRoot);
            Services.Loc.Initialize(appRoot, settings.Language);

            ApplicationConfiguration.Initialize();
            Application.Run(new MainForm());
        }
        finally
        {
            try { mutex.ReleaseMutex(); } catch { }
            mutex.Dispose();
        }

        if (_restartRequested)
        {
            try
            {
                var exePath = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                {
                    Process.Start(new ProcessStartInfo(exePath, "--wait-restart")
                    {
                        UseShellExecute = false,
                        WorkingDirectory = Path.GetDirectoryName(exePath) ?? Environment.CurrentDirectory
                    });
                }
            }
            catch { }
        }
    }

    private static void ActivateExistingInstance()
    {
        try
        {
            PostMessage((IntPtr)HwndBroadcast, WmShowMe, IntPtr.Zero, IntPtr.Zero);
        }
        catch { }

        try
        {
            var current = Process.GetCurrentProcess();
            foreach (var p in Process.GetProcessesByName(current.ProcessName))
            {
                try
                {
                    if (p.Id == current.Id) continue;
                    var hWnd = p.MainWindowHandle;
                    if (hWnd != IntPtr.Zero)
                    {
                        ShowWindow(hWnd, SwRestore);
                        SetForegroundWindow(hWnd);
                        break;
                    }
                }
                catch { }
                finally
                {
                    p.Dispose();
                }
            }
        }
        catch { }
    }
}
