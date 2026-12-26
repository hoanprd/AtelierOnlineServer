namespace AOOfflineServer.Config;

public interface IGameConfigProvider
{
    string ConfigDir { get; }
    string TableDir { get; }
    string MasterOverrideDir { get; }
    string CompiledJsonPath { get; }
    GameConfigSnapshot Current { get; }
    DateTime LastLoadedUtc { get; }
    int ReloadCount { get; }
    string? LastError { get; }
    IReadOnlyList<string> LastWarnings { get; }
    event Action? OnReloaded;
    ConfigReloadResult Reload();
}
