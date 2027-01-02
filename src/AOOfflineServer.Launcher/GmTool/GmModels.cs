namespace AOOfflineServer.Launcher.GmTool;

public sealed record GmHostContext(
    string AppRoot,
    Func<int> GetServerPort,
    Func<bool> IsServerRunning,
    Func<Task<bool>> StartServerAsync,
    Func<Task<bool>> RestartServerAsync,
    Func<Task<(bool Ok, string Detail)>> ReloadConfigAsync,
    Action BackupDb,
    Action RefreshLauncherAccounts,
    Func<string> GetLanguage);

/// <summary>Lightweight client-side draft item passed across GM Studio tabs.</summary>
public sealed class GmMailDraftAttachment
{
    public string Kind { get; set; } = "item";
    public int Df { get; set; }
    public string NameEn { get; set; } = string.Empty;
    public string NameJp { get; set; } = string.Empty;
    public int Cnt { get; set; } = 1;
    public int Qty { get; set; } = 50;
    public int Trt { get; set; }
    public string TraitLabel { get; set; } = string.Empty;
    public bool IsEquip { get; set; }
}
