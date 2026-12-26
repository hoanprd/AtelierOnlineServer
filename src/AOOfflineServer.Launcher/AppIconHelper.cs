using System.Reflection;

namespace AOOfflineServer.Launcher;

internal static class AppIconHelper
{
    private static readonly Lazy<Icon?> CachedIcon = new(LoadIconInternal);

    public static Icon? GetAppIcon() => CachedIcon.Value;

    private static Icon? LoadIconInternal()
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            var resName = asm.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith("app_icon.ico", StringComparison.OrdinalIgnoreCase));
            if (resName is not null)
            {
                using var stream = asm.GetManifestResourceStream(resName);
                if (stream is not null)
                    return new Icon(stream);
            }
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[AppIconHelper] " + ex.Message); }

        try
        {
            var exePath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                return Icon.ExtractAssociatedIcon(exePath);
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[AppIconHelper] " + ex.Message); }

        return null;
    }
}
