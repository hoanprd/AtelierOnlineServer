namespace AOOfflineServer.Core.Storage;

/// <summary>
/// Repository abstraction over SQLite player/account/save storage used by both
/// AOOfflineServer and AOOfflineServer.Launcher.
/// </summary>
public interface IPlayerRepository : IDisposable
{
    string DbPath { get; }
    PlayerAccount GetOrCreateByGuid(string? guid, string? name = null, int gender = 0);
    PlayerAccount? GetById(long id);
    PlayerAccount? GetByIdOrFirst(long id);
    PlayerAccount UpdateAppearance(long playerId, string? name, int gender, int hair, int hairColor, int skin, int face, int eye);
    (int SessionId, int SessionCount) BumpSession(long playerId);
    List<int> GetCompletedTutorialDfs(long playerId);
    void MarkTutorialFinished(long playerId, int tutorialDf);
    string GetStateJson(long playerId);
    void SaveStateJson(long playerId, string json);
    void ResetPlayer(long playerId);
    void ResetAllPlayers();
    long GetActivePlayerId();
    void SetActivePlayerId(long playerId);
    PlayerAccount CreateAccount(string? label, string? name = null, bool setActive = true);
    bool RenameAccountLabel(long playerId, string label);
    bool DeleteAccount(long playerId);
    List<PlayerAccountSummary> ListAccounts();
    AoAccountSavePackage? ExportAccountSave(long playerId);
    PlayerAccount ImportAccountSave(AoAccountSavePackage pkg, bool setActive = true, long overwritePlayerId = 0, string? overrideLabel = null);
    void BackupToFile(string destPath);
    void CheckpointAndClosePool();
    int GetSchemaVersion();
    string GetJournalMode();
}
