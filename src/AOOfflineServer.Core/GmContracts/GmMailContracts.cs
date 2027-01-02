namespace AOOfflineServer.Core.GmContracts;

public sealed class GmMailSendRequest
{
    public string TargetMode { get; set; } = "single";
    public List<long> PlayerIds { get; set; } = [];
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public int ExpireDays { get; set; } = 30;
    public List<GmMailAttachmentRequest> Attachments { get; set; } = [];
}

public sealed class GmMailAttachmentRequest
{
    public string Kind { get; set; } = "item";
    public int Df { get; set; }
    public int Cnt { get; set; } = 1;
    public int Qty { get; set; } = 50;
    public int Trt { get; set; }
}

public sealed class GmMailSendResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public string BatchId { get; set; } = string.Empty;
    public int RecipientsCount { get; set; }
    public int PresentsCreated { get; set; }
    public List<GmMailSendResultItem> Results { get; set; } = [];
}

public sealed class GmMailSendResultItem
{
    public long PlayerId { get; set; }
    public List<long> PresentIds { get; set; } = [];
}

public sealed class GmMailHistoryResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public List<GmMailHistoryEntry> Entries { get; set; } = [];
}

public sealed class GmMailHistoryEntry
{
    public long LogId { get; set; }
    public string BatchId { get; set; } = string.Empty;
    public string SentAtJst { get; set; } = string.Empty;
    public long PlayerId { get; set; }
    public string PlayerName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string ExpireAtJst { get; set; } = string.Empty;
    public List<GmMailAttachmentRequest> Attachments { get; set; } = [];
    public List<long> PresentIds { get; set; } = [];
    public int PendingCount { get; set; }
    public string Status { get; set; } = "Pending";
    public string? WithdrawnAtJst { get; set; }
}

public sealed class GmMailWithdrawRequest
{
    public long? PlayerId { get; set; }
    public long? PresentId { get; set; }
    public string? BatchId { get; set; }
}

public sealed class GmMailWithdrawResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public int RemovedCount { get; set; }
    public int AlreadyClaimedCount { get; set; }
}
