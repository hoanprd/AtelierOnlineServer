using MessagePack;

namespace AOOfflineServer.Protocol;

#region Fairy Pick (com/fairy/*)

[MessagePackObject]
public class FairyItemInfoData
{
    [Key(0)] public int FLD { get; set; }
    [Key(1)] public int DGN { get; set; }
    [Key(2)] public int ABL { get; set; }
}

[MessagePackObject]
public class FairyAreaResponse : ResponseData<FairyItemInfoData[]>
{
}

[MessagePackObject]
public class FairyItemRequest
{
    [Key(0)] public int DF { get; set; }
}

[MessagePackObject]
public class FairyItemResponse : ResponseData<FairyItemInfoData>
{
}

[MessagePackObject]
public class FairyPickRequest
{
    [Key(0)] public int FLD { get; set; }
    [Key(1)] public int DGN { get; set; }
    [Key(2)] public int CNT { get; set; }
}

[MessagePackObject]
public class FairyPickGetItemData
{
    [Key(0)] public int DF { get; set; }
    [Key(1)] public int QTY { get; set; }
    [Key(2)] public int TRT { get; set; }
}

[MessagePackObject]
public class FairyPickResultData
{
    [Key(0)] public int NO { get; set; }
    [Key(1)] public FairyPickGetItemData[] ITM { get; set; } = [];
}

[MessagePackObject]
public class FairyPickResponse : ResponseData<FairyPickResultData[]>
{
}

#endregion

#region Inventory Restore (home/inventory/Restore)

[MessagePackObject]
public class InventoryRestoreIdRequest
{
    [Key(0)] public long ID { get; set; }
}

[MessagePackObject]
public class InventoryRestoreRequest
{
    [Key(0)] public InventoryRestoreIdRequest[] LIST { get; set; } = [];
}

[MessagePackObject]
public class RestoreGetItemData
{
    [Key(0)] public long ID { get; set; }
    [Key(1)] public int DF { get; set; }
}

[MessagePackObject]
public class RestoreData
{
    [Key(0)] public RestoreGetItemData[] GET { get; set; } = [];
}

[MessagePackObject]
public class RestoreResponse : ResponseData<RestoreData>
{
}

#endregion

#region Profile Edit (com/profile/Comment & com/profile/Title)

[MessagePackObject]
public class ProfileCommentRequest
{
    [Key(0)] public string CMT { get; set; } = string.Empty;
}

#endregion
