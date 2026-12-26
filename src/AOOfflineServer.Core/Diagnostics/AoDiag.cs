namespace AOOfflineServer.Core.Diagnostics;

/// <summary>
/// Lightweight diagnostic logger for non-fatal catch blocks (parsing optional data,
/// cache writes, best-effort cleanup). Silenced automatically during quiet SmokeTests.
/// </summary>
public static class AoDiag
{
    public static bool Verbose { get; set; }

    public static void Warn(string scope, string message, Exception? ex = null)
    {
        if (!Verbose) return;
        var detail = ex is null ? string.Empty : $" | {ex.GetType().Name}: {ex.Message}";
        Console.WriteLine($"[WARN:{scope}] {message}{detail}");
    }
}
