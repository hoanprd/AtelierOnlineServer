using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace AOOfflineServer.Launcher;

internal static class Program
{
    private const int HwndBroadcast = 0xFFFF;
    private const int SwRestore = 9;
    private const string SingleInstanceMutexName = @"Local\AOOfflineServer_Launcher_SingleInstance";

    internal static readonly uint WmShowMe = RegisterWindowMessage("WM_AOOFFLINESERVER_LAUNCHER_SHOWME");
    internal static readonly uint WmOpenGmTool = RegisterWindowMessage("WM_AOOFFLINESERVER_LAUNCHER_OPEN_GMTOOL");

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string lpString);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private static bool _restartRequested;
    private static string? _externalSwapScriptPath;

    internal static void RequestRestartOnExit() => _restartRequested = true;

    internal static void RequestExternalSwapOnExit(string swapScriptPath)
    {
        _externalSwapScriptPath = swapScriptPath;
        _restartRequested = false;
    }

    private static string? GetArgValue(string[] args, string flag)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }
        return null;
    }

    [STAThread]
    private static void Main(string[] args)
    {
        bool waitRestart = args.Any(a => string.Equals(a, "--wait-restart", StringComparison.OrdinalIgnoreCase));
        bool openGmTool = args.Any(a => string.Equals(a, "--gm-tool", StringComparison.OrdinalIgnoreCase));
        var postUpdateVersion = GetArgValue(args, "--post-update");
        var captureUiDir = GetArgValue(args, "--capture-ui");
        var captureGmUiDir = GetArgValue(args, "--capture-gm-ui");
        int? gmPortOverride = int.TryParse(GetArgValue(args, "--gm-port"), out var parsedGmPort) && parsedGmPort is > 0 and <= 65535
            ? parsedGmPort
            : null;
        var headlessOnlineUrl = GetArgValue(args, "--online-update-headless");
        var headlessPatchZip = GetArgValue(args, "--apply-patch-headless");
        var headlessResultJson = GetArgValue(args, "--result-json");
        bool isHeadless = !string.IsNullOrWhiteSpace(headlessOnlineUrl) || !string.IsNullOrWhiteSpace(headlessPatchZip);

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
            if (!isHeadless && string.IsNullOrWhiteSpace(captureGmUiDir))
                ActivateExistingInstance(openGmTool);
            return;
        }

        string appRoot = AppContext.BaseDirectory;
        try
        {
            appRoot = Models.LauncherSettings.FindRepoRoot();
            if (Directory.Exists(appRoot))
            {
                try { Environment.CurrentDirectory = appRoot; }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[Program] CWD reset: " + ex.Message); }
            }
            var settings = Models.LauncherSettings.Load(appRoot);
            Services.Loc.Initialize(appRoot, settings.Language);

            if (isHeadless)
            {
                RunHeadlessPatch(appRoot, settings, headlessOnlineUrl, headlessPatchZip, headlessResultJson);
            }
            else
            {
                ApplicationConfiguration.Initialize();
                Application.Run(new MainForm(postUpdateVersion, captureUiDir, openGmTool, captureGmUiDir, gmPortOverride));
            }
        }
        finally
        {
            try { mutex.ReleaseMutex(); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[Program] " + ex.Message); }
            mutex.Dispose();
        }

        if (!string.IsNullOrWhiteSpace(_externalSwapScriptPath) && File.Exists(_externalSwapScriptPath))
        {
            try
            {
                Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{_externalSwapScriptPath}\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Directory.Exists(appRoot)
                        ? appRoot
                        : (Path.GetDirectoryName(Path.GetDirectoryName(_externalSwapScriptPath)) ?? Environment.CurrentDirectory)
                });
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[Program] " + ex.Message); }
        }
        else if (_restartRequested)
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
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[Program] " + ex.Message); }
        }
    }

    private static void RunHeadlessPatch(
        string appRoot,
        Models.LauncherSettings settings,
        string? onlineFeedUrl,
        string? localPatchZip,
        string? resultJsonPath)
    {
        var patchSvc = new Services.PatchService();
        var dbMgr = new Services.DatabaseManagerService();
        var isRelease = settings.IsReleaseMode(appRoot);
        var dbPath = settings.ReadServerAppConfig(appRoot).DatabaseFullPath;
        Models.PatchApplyResult result;
        string? tempDownloadedZip = null;

        try
        {
            string zipPath;
            if (!string.IsNullOrWhiteSpace(onlineFeedUrl))
            {
                var feed = patchSvc.CheckOnlineUpdateAsync(onlineFeedUrl).GetAwaiter().GetResult();
                tempDownloadedZip = Path.Combine(Path.GetTempPath(), $"ao_patch_{Guid.NewGuid():N}.zip");
                patchSvc.DownloadPatchAsync(feed, tempDownloadedZip).GetAwaiter().GetResult();
                zipPath = tempDownloadedZip;
            }
            else
            {
                zipPath = localPatchZip!;
            }

            result = patchSvc.ApplyPatchZipAsync(zipPath, appRoot, dbMgr, dbPath, isRelease).GetAwaiter().GetResult();
            if (result.ShouldCloseLauncherForSwap)
            {
                RequestExternalSwapOnExit(result.SwapScriptPath);
            }
        }
        catch (Exception ex)
        {
            result = new Models.PatchApplyResult { Ok = false, Message = ex.Message };
        }
        finally
        {
            if (!string.IsNullOrEmpty(tempDownloadedZip) && File.Exists(tempDownloadedZip))
            {
                try { File.Delete(tempDownloadedZip); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[Program] " + ex.Message); }
            }
        }

        if (!string.IsNullOrWhiteSpace(resultJsonPath))
        {
            var dir = Path.GetDirectoryName(resultJsonPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(resultJsonPath, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        }
        Environment.ExitCode = result.Ok ? 0 : 1;
    }

    private static void ActivateExistingInstance(bool openGmTool = false)
    {
        try
        {
            PostMessage((IntPtr)HwndBroadcast, openGmTool ? WmOpenGmTool : WmShowMe, IntPtr.Zero, IntPtr.Zero);
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[Program] " + ex.Message); }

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
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[Program] " + ex.Message); }
                finally
                {
                    p.Dispose();
                }
            }
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[Program] " + ex.Message); }
    }
}
