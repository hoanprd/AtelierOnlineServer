# Đặc tả Giao thức Online Multiplayer & Blueprint Server/Client cho `Project AO` (Chuẩn OG `v3.15.3`)

> **Cập nhật:** 2026-12-23 · **Phạm vi:** Giai đoạn 5 (`GĐ 5` — chỉ tài liệu kỹ thuật; **KHÔNG** nhúng mã Photon/Multiplayer vào server Offline `AOPrivateServer`).
> **Tài liệu đi kèm:** [online_rpc_catalog.md](./online_rpc_catalog.md) (từ điển đầy đủ `18` `EPhotonHashKey`, `131` `RpcList`, `79` `Send_*`, `66` `Rpc*` MessagePack 0-based và `22` `MultiPlay_*`).
> **Bản đồng bộ (`3B`):** Lưu song song tại `AOPrivateServer/docs/` và `AO/docs/` với liên kết tương đối tự khép kín.

> [!IMPORTANT]
> **Phân tách minh bạch nguồn dữ liệu:** Toàn bộ tài liệu gắn rõ **`[Xác minh OG]`** (đọc trực tiếp từ `dump.cs`, `exportAOJP.c`, `PhotonServerSettings.asset`, `master/*.json`, `E:\PostGitHub\AO`) và **`[Thiếu Data OG / Server-Only]`** (hành vi backend NHN cũ đã đóng, đề xuất thiết kế mới cho `Project AO`).

---

## Phần 1 — Tổng quan Kiến trúc 2 Kênh OG & 6 Sơ đồ Tuần tự

### 1.1 Kiến trúc 2 Kênh Song song `[Xác minh OG]`

Trong *Atelier Online* JP `v3.15.3`, chế độ chơi mạng tách làm **2 kênh độc lập**:
- **REST Control Plane (`HTTP Multipart + MessagePack 0-based`):** Quản lý xác thực, phiên, bạn bè, chat lobby, tạo/liệt kê phòng (`PHO`), cấp quyền vào trận (`battle/Join`), lưu bền tài nguyên/EXP/quest/reward.
- **Realtime Sync Plane (OG: Photon PUN Classic v1 UDP `5055`):** Chuyển tiếp tức thời trạng thái vị trí, thời tiết, cơ quan, lượt ATB, sinh tầng hầm ngục, điều chế hợp tác, `ExqRoom` và bong bóng chat (`ChatAppID = ""`, `VoiceAppID = ""` → **không** dùng `Photon.Chat` hay `Photon.Voice`).

```mermaid
flowchart LR
    subgraph Client["Unity Client (OG v3.15.3 / Project AO Unity 6)"]
        HTTP["NetworkManager (HTTP Multipart + MsgPack 0-based)"]
        RT["PhotonManager + PhotonView_MultiPlay (79 Send_* / 66 Rpc* / 22 MultiPlay_*)"]
        UI["ExqRoom / Friend / Chat / Game_BattleArea_MultiPlay / Field Co-op"]
    end
    subgraph ControlPlane["REST Control Plane (25 leaf APIs + 1 alias)"]
        REST["Room Create/Info/Leave | Field/Battle Join | Friend (8) | Chat (2) | Takeover (2) | Title User (6) | RankingFriend"]
    end
    subgraph RealtimePlane["Realtime Sync Plane (OG: Photon PUN Classic -> Project AO: WS .NET 9)"]
        RELAY["Room Properties (18 EPhotonHashKey) | 131 RpcList OpCodes | Field / Dungeon / ATB / ExqRoom / Alchemy / Chat"]
    end
    UI --> HTTP
    UI --> RT
    HTTP <-->|"Session + Persistent State & Rewards"| REST
    RT <-->|"Low-Latency State & RPC"| RELAY
    REST -.->|"Cap Room ID (PHO) & Quyen vao phong"| RELAY
```

### 1.2 Sơ đồ 1 — Field Room Create/Info & Multiplay Join

```mermaid
sequenceDiagram
    participant Host as Host Client
    participant Guest as Guest Client
    participant REST as HTTP REST Server
    participant RT as Realtime Hub (PHO)
    Host->>REST: POST explore/room/Create (PHO, DF)
    REST-->>Host: RID, PHO
    Host->>RT: CreateRoom(PHO, EPhotonHashKey 0..17)
    Guest->>REST: POST explore/room/Info (DF)
    REST-->>Guest: FD[] (AreaDF, Room CNT)
    Guest->>RT: JoinRoom(PHO)
    Guest->>REST: POST explore/field/Join (DF)
    REST-->>Guest: FieldData (SPT, GIM, ENS, NPC, EXPR)
    Guest->>RT: Send_JoinRoom -> Receive_JoinRoom (AllViaServer)
    Guest->>RT: Send_Request* (Dungeon/Gimmick/Effect)
    Host-->>RT: Send_Perfect*Data + Send_Time (Day/Rain/Snow)
    RT-->>Guest: Resync world snapshot
    Host->>RT: Send_FinishJoinRoom -> Receive_FinishJoinRoom
```

### 1.3 Sơ đồ 2 — Co-op ATB Battle Encounter, Mid-Battle Join & Interrupt

```mermaid
sequenceDiagram
    participant Host as Host (Battle Leader)
    participant Guest as Guest (Late Joiner)
    participant REST as HTTP REST Server
    participant RT as Realtime Hub (PHO)
    Host->>REST: POST explore/field/battle/Start (BT)
    REST-->>Host: ENM[], PT[]
    Host->>RT: Send_BattleEncount (Func_BattleEncount)
    RT-->>Guest: Show battle ring outside map
    Guest->>REST: POST explore/field/battle/Join (USR=HostUID)
    REST-->>Guest: BattleJoin (ENM, PT, PT_HOST, PT_ITEM, PT_AI)
    Guest->>RT: Send_BattleJoin (Receive_BattleJoin)
    RT-->>Host: Add guest member slot
    Guest->>RT: Send_BattleInterruptSkill / Item (Func_BattleInterrupt*)
    RT-->>Host: Insert interrupt into ATB queue
    Host->>RT: Send_BattleTurn / BattleStartSkill / BattleFinish
    Host->>REST: POST explore/field/battle/Finish (KD, USSKL)
    Guest->>REST: POST explore/field/battle/Finish (KD, USSKL)
```

### 1.4 Sơ đồ 3 — Co-op Dungeon Generation & Floor Sync

```mermaid
sequenceDiagram
    participant Host as Host (MasterClient)
    participant Guest as Guest Client
    participant REST as HTTP REST Server
    participant RT as Realtime Hub (PHO)
    Host->>REST: POST explore/dungeon/floor/Create (DF, NO, PI)
    Host->>REST: POST explore/dungeon/floor/Enter (DF, NO)
    Host->>RT: Send_DungeonData (Receive_DungeonData)
    Guest->>RT: Send_RequestDungeonData
    Host->>RT: Send_PerfectDungeonData (full floor seed/state)
    Host->>RT: Send_CharaDungeonReady (ready flag)
    Guest->>RT: Send_CharaDungeonReady (ready flag)
    Note over Host,Guest: Tat ca thanh vien san sang -> cung chuyen tang
    Host->>RT: Send_DungeonExit (khi roi ham)
```

### 1.5 Sơ đồ 4 — Extra Quest Lobby (`ExqRoom`, `eExqPunStep 0..15`)

```mermaid
sequenceDiagram
    participant Owner as ExqRoom Owner
    participant Guest as ExqRoom Member
    participant RT as Realtime Hub (EXQ Group)
    participant REST as HTTP REST Server
    Owner->>RT: CreateRoom(EXQ, RoomPlan, MemNum, FriendOnly, QuestID)
    Guest->>RT: JoinLobby -> Filter GetExqRoomList -> JoinRoom
    Owner->>RT: Send_ExqRoomInfo (RoomPlan, Comment, TransferOwner, Kick)
    Guest->>RT: Send_ExqRoomInfo (isReady=true)
    Owner->>RT: Send_ExqDeparture (EExqReadySTT = ePROGRESS)
    Owner->>REST: POST explore/dungeon/floor/Enter (8020001)
    Guest->>REST: POST explore/dungeon/floor/Enter (8020001)
    Owner->>RT: Send_ExqQuestClear (keyCharaMatchCount)
    Owner->>REST: POST explore/dungeon/quest2/Extra/Finish (EX_DF0..4)
    Owner->>RT: Send_ExqReturnRoom (quay ve phong cho)
```

### 1.6 Sơ đồ 5 — Co-op Field Alchemy

```mermaid
sequenceDiagram
    participant A as Player A (Host Alchemy)
    participant B as Player B (Partner)
    participant RT as Realtime Hub (PHO)
    participant REST as HTTP REST Server
    A->>RT: Send_AlchemyMaterialSelectStart
    RT-->>B: Mo UI chon nguyen lieu ho tro
    B->>RT: Send_AlchemyData (dong gop nguyen lieu)
    A->>REST: POST alchemy/Confirm & alchemy/Alter
    REST-->>A: Crafted Item, GRT, ALC EXP
    A->>RT: Send_AlchemyData (ket qua & update UI)
```

### 1.7 Sơ đồ 6 — Heartbeat (`RpcLiving`), Disconnect & Host Migration

```mermaid
sequenceDiagram
    participant H as Old Host (MasterClient)
    participant G as Guest Client
    participant S as Realtime Hub (2A Server)
    loop Moi 15-20 giay
        H->>S: Heartbeat / RpcLiving
        G->>S: Heartbeat / RpcLiving
    end
    H--xS: Mat ket noi dot ngot (timeout)
    S-->>G: MasterClientSwitched(newHost=G) + eSystemChat.Left
    S-->>G: Unlock Gimmick/Enemy reserves bi Old Host giu
    Note over G,S: Trong 2A, Server giu trang thai phong nen G tiep tuc khong mat loot
```

---

## Phần 2 — Đặc tả Đầy đủ `26` HTTP REST Online Endpoints (`[Xác minh OG]`)

> **Quy tắc Route (`APIBase.GetActionName()`):** Tách tên class sau tiền tố `API` theo CamelCase, hạ chữ thường mọi từ **trừ từ cuối cùng**. Ví dụ: `APIComFriendIgnoreAdd` → `/aoserver/nat/api/com/friend/ignore/Add`, `APIComProfileTakeoverUpdatecode` → `/aoserver/nat/api/com/profile/takeover/Updatecode`. Toàn bộ 10 lớp này **không** override `GetActionName()`.
> **Envelope chung:** Mọi request/response đi qua HTTP `POST` `multipart/form-data` (`ses` + `req` binary MessagePack 0-based). Mọi `*Response : ResponseData<T>` có **`17` key**: `[0..15]` kế thừa `ResponseDataCommon` (`ERR`, `POP`, `SVR`, `SES`, `USER`, `PTY`, `QST`, `WTH`, `GT`, `PNT`, `ALC`, `TUTO`, `REG`, `INV`, `INV_ADD`, `DMS`) + **`[16] T API`**.

### 2.1 Bảng Tổng quan `25` Leaf Online APIs + `1` Alias (`= 26` endpoint) trong `AOPrivateServer`

| # | HTTP Route (`/aoserver/nat/api/...`) | Class OG (`dump.cs`) | Request DTO | Response `API` (`Key[16]`) | Trạng thái `AOPrivateServer` |
|---:|---|---|---|---|---|
| `1` | `explore/room/Create` | `APIExploreRoomCreate` | `APIExploreRoomCreate.Request` | `ExploreRoomCreate` | Stub/Local (chỉ cấp `RID` DB + `pho`) |
| `2` | `explore/room/Info` | `APIExploreRoomInfo` | `APIExploreRoomInfo.Request` | `ExploreRoomInfo` | Stub/Local |
| `3` | `explore/room/Leave` | `APIExploreRoomLeave` | *(none)* | `APISimple` (`Common`) | Stub/Local |
| `4` | `explore/field/Join` | `APIExploreFieldJoin` | `APIExploreFieldJoin.Request` | `FieldData` | Stub/Local (`BuildFieldData`) |
| `5` | `explore/field/battle/Join` | `APIExploreFieldBattleJoin` | `APIBattleJoin.Request` | `BattleJoin` | Stub/Local |
| `6` | `explore/dungeon/battle/Join` | `APIExploreDungeonBattleJoin` | `APIBattleJoin.Request` | `BattleJoin` | Stub/Local |
| `7` | `com/friend/Info` | `APIComFriendInfo` | *(none)* | `FriendList` | Stub rỗng (`FRND=[]`, cap `50/50/30`) |
| `8` | `com/friend/Apply` | `APIComFriendApply` | `APIComFriendApply.Request` | `APISimple` | Chưa map (Catch-All) |
| `9` | `com/friend/Accept` | `APIComFriendAccept` | `APIComFriendAccept.Request` | `APISimple` | Chưa map |
| `10` | `com/friend/Delete` | `APIComFriendDelete` | `APIComFriendDelete.Request` | `APISimple` | Chưa map |
| `11` | `com/friend/ignore/Add` | `APIComFriendIgnoreAdd` | `APIComFriendIgnoreAdd.Request` | `APISimple` | Chưa map |
| `12` | `com/friend/ignore/Delete` | `APIComFriendIgnoreDelete` | `APIComFriendIgnoreDelete.Request` | `APISimple` | Chưa map |
| `13` | `com/friend/Profile` | `APIComFriendProfile` | `APIComFriendProfile.Request` | `FriendDetail` | Chưa map |
| `14` | `com/friend/Search` | `APIComFriendSearch` | `APIComFriendSearch.Request` | `FriendData` | Chưa map |
| `15` | `home/ranking/friend/Show` | `APIHomeRankingFriendShow` | `APIRankingFriendShow.Request` | `FriendRankingData` | Đã map (chỉ trả `SELF`) |
| `16` | `ranking/friend/Show` *(alias)* | `APIRankingFriendShow` | `APIRankingFriendShow.Request` | `FriendRankingData` | Đã map alias (`RankingEndpoints.cs`) |
| `17` | `com/chat/Message` | `APIComChatMessage` | `APIComChatMessage.Request` | `APISimple` | Chưa map |
| `18` | `com/chat/Lobby` | `APIComChatLobby` | `APIComChatMessage.Request` | `APISimple` | Chưa map |
| `19` | `com/profile/takeover/Updatecode` | `APIComProfileTakeoverUpdatecode` | *(none)* | `TakeoverCode` | Chưa map |
| `20` | `com/profile/takeover/Takeover` | `APIComProfileTakeoverTakeover` | `APIComProfileTakeoverTakeover.Request` | `APISimple` | Chưa map |
| `21` | `title/user/Coop` | `APITitleUserCoop` | `APITitleUserCoop.Request` | `CreateUser` | Chưa map (phụ thuộc NHN HSP cũ) |
| `22` | `title/user/Logout` | `APITitleUserLogout` | *(none)* | `APISimple` | Chưa map |
| `23` | `title/user/Cancel` | `APITitleUserCancel` | `APITitleUserCancel.Request` | `APISimple` | Chưa map |
| `24` | `title/user/mapping/Info` | `APITitleUserMappingInfo` | `HSPRequest` *(legacy)* | `APISimple` | Chưa map (bỏ HSP ở `Project AO`) |
| `25` | `title/user/mapping/Save` | `APITitleUserMappingSave` | `HSPRequest` *(legacy)* | `APISimple` | Chưa map (bỏ HSP ở `Project AO`) |
| `26` | `title/user/mapping/ForceMapping` | `APITitleUserMappingForceMapping` | `APITitleUserMappingForceMapping.Request` | `APISimple` | Chưa map (bỏ HSP ở `Project AO`) |

> *Ghi chú ngoài phạm vi Online:* `com/product/{Info,Purchase,RegisterAge}` (`3` API IAP thanh toán thật) được bỏ khỏi bản tự host.

### 2.2 Chi tiết Schema MessagePack 0-based (Request & Response DTOs)

#### `APIExploreRoomCreate.Request` — `array[2]` (kế thừa: `APIExploreRoomCreate.Request`; `exportAOJP.c:4488097`)
> Gửi `PHO` (tên phòng Photon/WS) và `DF` (`AreaID`).

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `PHO` | `string` | `APIExploreRoomCreate.Request` |
| `1` | `DF` | `int` | `APIExploreRoomCreate.Request` |

#### `ExploreRoomCreate` — `array[2]` (kế thừa: `ExploreRoomCreate`; `exportAOJP.c:2339889`)
> Trả `RID` server duy nhất + `PHO` đã xác thực.

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `RID` | `long` | `ExploreRoomCreate` |
| `1` | `PHO` | `string` | `ExploreRoomCreate` |

#### `APIExploreRoomInfo.Request` — `array[1]` (kế thừa: `APIExploreRoomInfo.Request`; `exportAOJP.c:4488258`)
> `DF` = `AreaID` cần xem số phòng đang mở.

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `DF` | `int` | `APIExploreRoomInfo.Request` |

#### `ExploreRoomInfo` — `array[1]` (kế thừa: `ExploreRoomInfo`; `exportAOJP.c:2668195`)
> Mảng `FD` **không nên null** (trả `[]` nếu rỗng).

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `FD` | `ExploreRoomInfo.RoomInfo[]` | `ExploreRoomInfo` |

#### `ExploreRoomInfo.RoomInfo` — `array[2]` (kế thừa: `ExploreRoomInfo.RoomInfo`; `exportAOJP.c:2340762`)
> Cặp `(AreaDF, CNT)` số phòng đang mở.

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `DF` | `int` | `ExploreRoomInfo.RoomInfo` |
| `1` | `CNT` | `int` | `ExploreRoomInfo.RoomInfo` |

#### `APIExploreFieldJoin.Request` — `array[1]` (kế thừa: `APIExploreFieldJoin.Request`; `exportAOJP.c:4487783`)
> `DF` = `AreaID`.

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `DF` | `int` | `APIExploreFieldJoin.Request` |

#### `APIBattleJoin.Request` — `array[1]` (kế thừa: `APIBattleJoin.Request`; `exportAOJP.c:4481083`)
> `USR` = `UID` của Host đang đánh trận.

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `USR` | `long` | `APIBattleJoin.Request` |

#### `BattleJoin` — `array[5]` (kế thừa: `BattleJoin`; `exportAOJP.c:4529762`)
> Chụp trạng thái trận hiện tại để Guest vào giữa trận. Giữ `ENM`/`PT`/`PT_HOST`/`PT_ITEM`/`PT_AI` non-null (`[]`).

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `ENM` | `BattleEnemyInfo[]` | `BattleJoin` |
| `1` | `PT` | `BattlePlayerInfo[]` | `BattleJoin` |
| `2` | `PT_HOST` | `BattlePlayerInfo[]` | `BattleJoin` |
| `3` | `PT_ITEM` | `ManualItemInfo[]` | `BattleJoin` |
| `4` | `PT_AI` | `AIItemInfo[]` | `BattleJoin` |

#### `FriendList` — `array[6]` (kế thừa: `FriendList`; `exportAOJP.c:2685223`)
> Chống NRE: Luôn trả đủ 5 list non-null `[]` và `MAX` non-null (`FRND=50, IGNR=50, RCNT=30`).

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `FRND` | `List<FriendData>` | `FriendList` |
| `1` | `APLI` | `List<FriendData>` | `FriendList` |
| `2` | `APLD` | `List<FriendData>` | `FriendList` |
| `3` | `IGNR` | `List<FriendData>` | `FriendList` |
| `4` | `RCNT` | `List<FriendData>` | `FriendList` |
| `5` | `MAX` | `FriendList.FriendLimit` | `FriendList` |

#### `FriendList.FriendLimit` — `array[3]` (kế thừa: `FriendList.FriendLimit`; `exportAOJP.c:2685089`)

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `FRND` | `int` | `FriendList.FriendLimit` |
| `1` | `IGNR` | `int` | `FriendList.FriendLimit` |
| `2` | `RCNT` | `int` | `FriendList.FriendLimit` |

#### `FriendData` — `array[12]` (kế thừa: `FriendData`; `exportAOJP.c:2683322`)
> `FRD`/`IGN` tương ứng `EFriendState` (mục 5.1).

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `UID` | `long` | `FriendData` |
| `1` | `UCD` | `string` | `FriendData` |
| `2` | `NA` | `string` | `FriendData` |
| `3` | `TTL` | `DegreeInfo` | `FriendData` |
| `4` | `CMT` | `string` | `FriendData` |
| `5` | `LAP` | `string` | `FriendData` |
| `6` | `LAA` | `int` | `FriendData` |
| `7` | `LAD` | `string` | `FriendData` |
| `8` | `LLD` | `string` | `FriendData` |
| `9` | `LV` | `int` | `FriendData` |
| `10` | `FRD` | `int` | `FriendData` |
| `11` | `IGN` | `int` | `FriendData` |

#### `FriendDetail` — `array[22]` (kế thừa: `UserDetailBase` → `UserDetail` → `FriendDetail`; `exportAOJP.c:2683731`)
> Kế thừa `UserDetailBase` (8 field) → `UserDetail` (12 field) → `FriendDetail` (2 field) = **`22` key**. `CD_V` bắt buộc dài `9` phần tử.

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `UID` | `long` | `UserDetailBase` |
| `1` | `UCD` | `string` | `UserDetailBase` |
| `2` | `NA` | `string` | `UserDetailBase` |
| `3` | `TTL` | `DegreeInfo` | `UserDetailBase` |
| `4` | `CMT` | `string` | `UserDetailBase` |
| `5` | `LAR` | `int` | `UserDetailBase` |
| `6` | `LAT` | `string` | `UserDetailBase` |
| `7` | `LLT` | `string` | `UserDetailBase` |
| `8` | `LV` | `int` | `UserDetail` |
| `9` | `LVCAP` | `int` | `UserDetail` |
| `10` | `DF` | `int` | `UserDetail` |
| `11` | `MK` | `AppearanceInfo` | `UserDetail` |
| `12` | `GRD` | `int` | `UserDetail` |
| `13` | `EXP` | `int` | `UserDetail` |
| `14` | `FDM` | `int` | `UserDetail` |
| `15` | `EQU` | `EquipData` | `UserDetail` |
| `16` | `SUB` | `List<SubEquip>` | `UserDetail` |
| `17` | `INV` | `List<InventoryInfo>` | `UserDetail` |
| `18` | `CD_EQU` | `EquipData` | `UserDetail` |
| `19` | `CD_V` | `int[]` | `UserDetail` |
| `20` | `FRD` | `int` | `FriendDetail` |
| `21` | `IGN` | `int` | `FriendDetail` |

#### `APIComFriendApply.Request` — `array[1]` (kế thừa: `APIComFriendApply.Request`; `exportAOJP.c:4482537`)
> Gửi mảng `TRG[]` (`Target.ID` = `long`). Áp dụng y hệt cho `Accept`, `Delete`, `IgnoreAdd`, `IgnoreDelete`.

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `TRG` | `APIComFriendApply.Request.Target[]` | `APIComFriendApply.Request` |

#### `APIComFriendApply.Request.Target` — `array[1]` (kế thừa: `APIComFriendApply.Request.Target`; `exportAOJP.c:4482440`)

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `ID` | `long` | `APIComFriendApply.Request.Target` |

#### `APIComFriendProfile.Request` — `array[1]` (kế thừa: `APIComFriendProfile.Request`; `exportAOJP.c:4483417`)
> `TID` = `UID` người chơi mục tiêu.

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `TID` | `long` | `APIComFriendProfile.Request` |

#### `APIComFriendSearch.Request` — `array[1]` (kế thừa: `APIComFriendSearch.Request`; `exportAOJP.c:4483523`)
> `TID` = `UID` hoặc mã tìm kiếm số.

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `TID` | `long` | `APIComFriendSearch.Request` |

#### `APIRankingFriendShow.Request` — `array[2]` (kế thừa: `APIRankingFriendShow.Request`; `exportAOJP.c:4521978`)
> `TYPE=3` (Advent), `CYC` = số mùa.

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `TYPE` | `int` | `APIRankingFriendShow.Request` |
| `1` | `CYC` | `int` | `APIRankingFriendShow.Request` |

#### `RankingDataBase` — `array[3]` (kế thừa: `RankingDataBase`; `exportAOJP.c:2652496`)
> Lớp cha của `FriendRankingData` (`INFO`, `SELF`, `LIST`).

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `INFO` | `RankingMngInfo` | `RankingDataBase` |
| `1` | `SELF` | `RankingUserData` | `RankingDataBase` |
| `2` | `LIST` | `RankingUserData[]` | `RankingDataBase` |

#### `APIComChatMessage.Request` — `array[1]` (kế thừa: `APIComChatMessage.Request`; `exportAOJP.c:4481535`)
> Dùng chung cho cả `com/chat/Message` và `com/chat/Lobby`.

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `MSG` | `string` | `APIComChatMessage.Request` |

#### `TakeoverCode` — `array[1]` (kế thừa: `TakeoverCode`; `exportAOJP.c:1736107`)
> Mã chuyển thiết bị hiển thị cho người chơi (gợi ý TTL 24h ở server mới).

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `TAKEOVER_CD` | `string` | `TakeoverCode` |

#### `APIComProfileTakeoverTakeover.Request` — `array[3]` (kế thừa: `APIComProfileTakeoverTakeover.Request`; `exportAOJP.c:4485151`)
> `sno` là mã NHN HSP cũ — `Project AO` thay bằng token/username.

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `sno` | `string` | `APIComProfileTakeoverTakeover.Request` |
| `1` | `user_id` | `long` | `APIComProfileTakeoverTakeover.Request` |
| `2` | `takeover_cd` | `string` | `APIComProfileTakeoverTakeover.Request` |

#### `APITitleUserCoop.Request` — `array[4]` (kế thừa: `APITitleUserCoop.Request`; `exportAOJP.c:4525248`)
> Liên kết tài khoản cũ (`TKN`/`TYPE`).

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `USER_ID` | `long` | `APITitleUserCoop.Request` |
| `1` | `GUID` | `string` | `APITitleUserCoop.Request` |
| `2` | `TKN` | `string` | `APITitleUserCoop.Request` |
| `3` | `TYPE` | `int` | `APITitleUserCoop.Request` |

#### `APITitleUserCancel.Request` — `array[4]` (kế thừa: `APITitleUserCancel.Request`; `exportAOJP.c:4525022`)
> Hủy liên kết tài khoản cũ.

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `USER_ID` | `long` | `APITitleUserCancel.Request` |
| `1` | `GUID` | `string` | `APITitleUserCancel.Request` |
| `2` | `TKN` | `string` | `APITitleUserCancel.Request` |
| `3` | `TYPE` | `int` | `APITitleUserCancel.Request` |

#### `APITitleUserMappingForceMapping.Request` — `array[2]` (kế thừa: `APITitleUserMappingForceMapping.Request`; `exportAOJP.c:4525980`)
> Ép ghi đè mapping HSP cũ.

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `sno` | `string` | `APITitleUserMappingForceMapping.Request` |
| `1` | `user_id` | `long` | `APITitleUserMappingForceMapping.Request` |

#### `CreateUser` — `array[1]` (kế thừa: `CreateUser`; `exportAOJP.c:2328521`)
> Trả về trong `TitleUserCreateResponse.API` của `Coop`.

| Key | Trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `USER` | `CreateUser.UserInfo` | `CreateUser` |

#### `HSPRequest` *(Legacy NHN Hangame — không có MessagePack Formatter riêng trong `exportAOJP.c`, chỉ dùng cho `mapping/{Info,Save}`)*
- Trường: `string sno`, `string ticket`, `int plat`, `string guid`, `int oauth_type`. **Khuyến nghị `Project AO`:** Thay toàn bộ nhánh `HSP` bằng Auth tự host (xem Phần 7.3).

### 2.3 Bảng Chống NRE (`Anti-NRE`) Phía Client
- `UserInfo.URL` **bắt buộc** `""` (không được `null`, nếu `null` sẽ mở nhầm popup hoàn tiền End-of-Service).
- `FriendList.{FRND,APLI,APLD,IGNR,RCNT}` trả `[]`, `FriendList.MAX` non-null (`50/50/30`).
- `UserDetail.CD_V` luôn dài đúng `9` phần tử; `EQU`/`CD_EQU` non-null (`AC=[]`).
- `ExploreRoomInfo.FD` trả `[]` nếu chưa có phòng nào.
- `BattleJoin.{ENM,PT,PT_HOST,PT_ITEM,PT_AI}` trả `[]` thay vì `null`.
- `APIComChatMessage` / `Lobby`: Kiểm duyệt chiều dài & từ cấm trước khi phát `RpcChatData`; trả `ERR != 0` + `POP` nếu bị chặn.

---

## Phần 3 — Tóm tắt Giao thức Realtime (`[Xác minh OG]`)

Cấu hình gốc trong `PhotonServerSettings.asset`:
- `AppID`: `afaf54f5-a8ee-43c1-b35c-5a0fb1caf264` (đã EOL — không tái sử dụng cho `Project AO`).
- `HostType`: `1` (Photon Cloud), `PreferredRegion`: `3` (`jp`), `ServerPort`: `5055` (UDP).
- **`ChatAppID`: `""`**, **`VoiceAppID`: `""`** → OG **không** dùng dịch vụ Photon Chat hay Voice.
- **`RpcList`**: **`131` entry** (`idx 0..130`), **`79` method `PhotonView_MultiPlay.Send_*`**, **`80` handler `Receive_*/Func_*/Chat`**, **`66` DTO `Rpc*`**, **`22` container `MultiPlay_*`**, **`18` khóa `EPhotonHashKey` (`0..17`)**.

👉 Xem toàn bộ bảng tra cứu chi tiết từng byte/index tại **[online_rpc_catalog.md](./online_rpc_catalog.md)**:
- [Mục 1 — 18 khóa `EPhotonHashKey`](./online_rpc_catalog.md#1-bảng-custom-room-properties--ephotonhashkey-017-eenummax--18)
- [Mục 2 — 131 `RpcList` (`0..130`)](./online_rpc_catalog.md#2-danh-sách-photonserversettingsrpclist-0130-tổng-131-entry)
- [Mục 3 — 79 ánh xạ `Send_*` → `[PunRPC]`](./online_rpc_catalog.md#3-ánh-xạ-photonview_multiplaysend_--punrpc-receiver-79-method)
- [Mục 4 — 66 DTO `Rpc*` MessagePack 0-based](./online_rpc_catalog.md#4-đặc-tả-đầy-đủ-66-dto-rpc-messagepack-0-based-key0n)
- [Mục 5 — 22 lớp `MultiPlay_*`](./online_rpc_catalog.md#5-đặc-tả-22-lớp-trạng-thái-client-multiplay_)

| Kênh gói tin | Độ tin cậy yêu cầu | Tần suất điển hình | Gói tiêu biểu |
|---|---|---|---|
| **Transform Sync** (`PhotonTransformView` → `2A` `TransformSync`) | Unreliable / latest-wins | `~10 Hz` khi di chuyển | Vị trí `(x,y,z)`, góc xoay `yaw`, trạng thái chạy |
| **Gameplay State & Locks** | Reliable Ordered | Theo sự kiện | `RpcJoinRoom`, `RpcGimmickExec`, `RpcGimmickReserveList*`, `RpcEnemyData` |
| **Co-op ATB Battle** | Reliable Ordered | `1–5 msg/s`/người | `RpcBattleEncount`, `RpcBattleJoin`, `RpcBattleInterrupt*`, `RpcBattleTurn` |
| **Chat & Presence** | Reliable | Thấp (`<1 msg/s`) | `RpcChatData`, `RpcLiving` (`15–20s`) |

---

## Phần 4 — State Machine Chi tiết cho `5` Chế độ Multiplayer (`[Xác minh OG]`)

### 4.1 Field Roam, Thời tiết & Cơ quan
- `14/16` vùng cho phép `eAreaMulti.Free (0)` (chỉ `Area 90` và `Area 99` khóa `Single (1)` — mục 6.4).
- Host (`MasterClient`) phát giờ/thời tiết định kỳ (`Send_DayTime`, `Send_RainTime`, `Send_SnowTime`) và rắc Bột Tiên (`Receive_UseFairyPowder`).
- Khóa cơ quan (`Gimmick`): `Send_GimmickReserveListAdd` → kiểm tra không trùng → `Send_GimmickExec` → `Send_GimmickReserveListRemove`.
- Người chơi vào muộn gửi `Send_RequestGimmickData` / `Send_RequestEffectData` để nhận snapshot `RpcPerfect*Data`.

### 4.2 Co-op ATB Battle (`Game_BattleArea_MultiPlay`)
- **Host (`Battle Leader`):** Khởi tạo trận qua `battle/Start`, giữ AI/ATB chính, phát `RpcBattleEncount` để mở vòng chiến đấu ngoài map.
- **Guest (Join giữa trận):** Gọi `explore/{field,dungeon}/battle/Join` (`USR=HostUID`) lấy `BattleJoin`, phát `RpcBattleJoin` để chèn nhân vật vào slot.
- **Interrupt Queue:** Guest bấm Skill/Item ngoài lượt → `Func_BattleInterruptSkill` / `Func_BattleInterruptItem` (có thể hủy qua `*Cancel`).
- **Continue / Escape:** Toàn diệt → `Func_BattleContinue` / `Func_BattleContinueJoin`; khách rời riêng → `Func_BattleEscapeGuest` + `Func_BattleEscapeRemove`.
- **Thanh lượt:** `BattleTurnIcon_MultiPlay` đồng bộ qua `RpcBattleTurn` & `RpcBattleTurnCountUpdate`.

### 4.3 Co-op Dungeon
- `MultiPlay_DungeonData` đồng bộ seed tầng do Host tạo (`explore/dungeon/floor/Create` → `Receive_DungeonData`).
- Người vào muộn yêu cầu `Send_RequestDungeonData` → Host trả `RpcPerfectDungeonData`.
- Barrier lên tầng: tất cả đánh dấu sẵn sàng qua `RpcCharaDungeonReady` (`eREADY`) trước khi chuyển tầng đồng thời.

### 4.4 Extra Quest Lobby (`ExqRoom`)
- `EXQ_ROOM_GROUP = "EXQ"`, `LIMIT_ENTRY_RESTRICTION = 20f`, tối đa `4` người (`EXQ_ROOM_MEMBER_MAX = 4`).
- **`EExqRoomMode`:** `0=eNONE`, `1=eROOM_LIST`, `2=eROOM_PARTY`, `3=ePARTY_EDIT`, `4=eTRAINING`, `5=eEQUIPMENT`.
- **`EExqReadySTT`:** `0=eNONE`, `1=ePREPARATION`, `2=ePROGRESS`, `3=eEnumMax`.
- **`EPrivateRoom` / `ERoomFriendOnly`:** `0=All/eAll`, `1=Friend/eFriendOnly`.
- **`eExqPunStep` (`0..15`):** `0:None` → `1:LeaveRoom_Init` → `2:LeaveRoom_Wait` → `3:DisconnectPhoton_Init` → `4:DisconnectPhoton_Wait` → `5:ConnectPhoton_Init` → `6:ConnectPhoton_Wait` → `7:First_Init` → `8:First_Wait` → `9:RoomList_Wait` → `10:CreateRoom_Init` → `11:CreateRoom_Wait` → `12:SetRoomIndex_Init` → `13:SetRoomIndex_Wait` → `14:PlayerRoom_Wait` → `15:End`.
- Luồng kết thúc: `Send_ExqQuestClear(inkeyCharaMatchCount)` → `explore/dungeon/quest2/Extra/Finish` (`EX_DF0..4`) → `Send_ExqReturnRoom` (hoặc `Send_ExqBreakup` / `Send_ExqOwnerQuestFailed`).

### 4.5 Co-op Field Alchemy
- Đồng bộ chọn nguyên liệu & kết quả qua `MultiPlay_AlchemyData` / `MultiPlay_AlchemyMaterialData` / `MultiPlay_AlchemyResultData`, `Send_AlchemyMaterialSelectStart` → `Send_AlchemyData`.

---

## Phần 5 — Hệ thống Xã hội, Chat, Takeover & Account Linking

### 5.1 Hệ thống Bạn bè (`EFriendState`)

```mermaid
stateDiagram-v2
    [*] --> eSTRANGER
    eSTRANGER --> eREQUESTED: "Apply (A -> B)"
    eSTRANGER --> eRECEIVED: "Apply (B -> A)"
    eREQUESTED --> eFRIEND: "B Accept"
    eRECEIVED --> eFRIEND: "A Accept"
    eFRIEND --> eSTRANGER: "Delete"
    eSTRANGER --> eMUTE: "IgnoreAdd"
    eREQUESTED --> eMUTE: "IgnoreAdd"
    eRECEIVED --> eMUTE: "IgnoreAdd"
    eFRIEND --> eMUTE: "IgnoreAdd"
    eMUTE --> eSTRANGER: "IgnoreDelete"
```
- Giới hạn mặc định OG: `FRND = 50`, `IGNR = 50`, `RCNT = 30` (đã có trong `GlobalConfig.csv`).
- Giá trị `EFriendState`: `0=eSTRANGER`, `1=eFRIEND`, `2=eREQUESTED`, `3=eRECEIVED`, `4=eMUTE`.

### 5.2 Hệ thống Chat (`com/chat/*` + `RpcChatData`)
- **`eChatTab`:** `0=Useful`, `1=Communication`, `2=Field`, `3=Battle`, `4=Stamp`, `5=Log`, `6=EnumMax`.
- **`eChatType`:** `0=Phrase`, `1=Stamp`, `2=System`.
- **`eSystemChat`:** `0=Join`, `1=Left`, `2=UseItem`, `3=Alchemy`, `4=Dead`, `5=FairyPowder`, `6=DungeonEnter`, `7=ExqOwnerInfo`, `8=ExqReady`, `9=ExqSelectedQuest`, `10=EnumMax`.
- **Không dùng `Photon.Chat`:** Toàn bộ tin nhắn phòng gửi qua `RpcChatData` (có thể log kiểm duyệt bằng `com/chat/Message` / `com/chat/Lobby`).

### 5.3 Takeover & Bỏ NHN HSP (`title/user/*`)
- OG ràng buộc mạnh vào **NHN Hangame (`HSP_SNO`)** qua `title/user/mapping/{Info,Save,ForceMapping}` và trường `sno` trong `Takeover`.
- Trong **`Project AO`**: **loại bỏ hoàn toàn NHN HSP SDK**, thay bằng bảng `auth_accounts` (username/email + Argon2id + refresh token / JWT) + `takeover_codes` (mã 8–12 ký tự 1 lần dùng, TTL 24h).

---

## Phần 6 — MasterData Online & Bản đồ Khoảng trống `E:\PostGitHub\AO`

### 6.1 `roomPlan.json` (`7` mục `[Xác minh OG]`)
| `iDf` | `sTitle` | `iSort` |
|---:|---|---:|
| `0` | 指定なし | `0` |
| `1` | だれでも歓迎！ | `1` |
| `2` | ガチ攻略 | `2` |
| `3` | BA持ちキャラ限定 | `3` |
| `4` | 初心者OK！ | `4` |
| `5` | ヘルプ希望 | `5` |
| `6` | 回復手段持ち限定 | `6` |

### 6.2 `roomMemberNum.json` (`3` mục `[Xác minh OG]`)
| `iDf` | `sTitle` | `iSort` |
|---:|---|---:|
| `1` | ４人まで | `0` |
| `2` | ３人まで | `1` |
| `3` | ２人まで | `2` |

### 6.3 `chat.json` (`76` mục `[Xác minh OG]`)
| `eTab` | Tên Tab (`eChatTab`) | Số mục | Ghi chú / Ví dụ |
|---:|---|---:|---|
| `0` | `Useful` | `13` | 「よろしくね」 / 「ありがとう！」 / 「おめでとうー！」 |
| `1` | `Communication` | `23` | 「おめでとうー！」 / 「いいね！」 / 「素敵！」 |
| `2` | `Field` | `14` | 「どんどん行こう！」 / 「こっちきてー」 / 「今行くねー」 |
| `3` | `Battle` | `8` | 「回復してください！」 / 「回復スキル使うよ！」 / 「連携狙っていこう！」 |
| `4` | `Stamp` | `18` | Stamp ID `1..18` |

### 6.4 `areaInfo.json` — Quy tắc `eMultiKind` (`16` vùng `[Xác minh OG]`)
| `AreaID` | Tên JP (`fieldName.json`) | `eMultiKind` | `iHardMode` | Ghi chú |
|---:|---|---:|---:|---|
| `1` | オルビュース | `0` | `0` | Chơi mạng tự do (max 4) |
| `2` | リブルム | `0` | `0` | Chơi mạng tự do (max 4) |
| `3` | アーテリア | `0` | `0` | Chơi mạng tự do (max 4) |
| `4` | ルーゲント | `0` | `0` | Chơi mạng tự do (max 4) — debug/unused |
| `5` | エルレウム | `0` | `0` | Chơi mạng tự do (max 4) |
| `6` | フラーレス | `0` | `0` | Chơi mạng tự do (max 4) |
| `7` | カヌス | `0` | `0` | Chơi mạng tự do (max 4) |
| `8` | リンド=ザスビア | `0` | `0` | Chơi mạng tự do (max 4) — debug/unused |
| `9` | アーラの煉獄 | `0` | `0` | Chơi mạng tự do (max 4) — debug/unused |
| `10` | 妖精郷 | `0` | `0` | Chơi mạng tự do (max 4) |
| `90` | 訓練場 | `1` | `0` | Chỉ Solo (`Single=1`) |
| `99` | オルビュース | `1` | `0` | Chỉ Solo (`Single=1`) |
| `101` | 鏡界オルビュース | `0` | `1` | Chơi mạng tự do (max 4) |
| `102` | 鏡界リブルム | `0` | `1` | Chơi mạng tự do (max 4) |
| `106` | 鏡界フラーレス | `0` | `1` | Chơi mạng tự do (max 4) |
| `107` | 鏡界カヌス | `0` | `1` | Chơi mạng tự do (max 4) |

### 6.5 `enemy.json` — `24` Boss `bOnlyOnline=1` `[Xác minh OG]`
> Trên bản Offline `AOPrivateServer`, toàn bộ `24` Boss này đã được ghi đè `OnlyOnline=0` qua `config/master_override/MasterOverride_Enemy.csv` (`AllowSoloOnlineBoss=true`). Trên bản Online `Project AO`, nên giữ `bOnlyOnline=1` cho phòng Co-op hoặc cho phép bật cấu hình linh hoạt.
- **24 `EnemyDF` (`MasterOverride_Enemy.csv`):** `200002012`, `900000001`, `900000002`, `200006006`, `200008007`, `200011007`, `200013007`, `200014005`, `200015007`, `200016012`, `900000003`, `900000004`, `900000005`, `900000006`, `900000007`, `900000008`, `900000009`, `900000010`, `900000011`, `900000012`, `900000043`, `900000044`, `900000051`, `900000052`

### 6.6 Hiện trạng Script Online trong Repo `E:\PostGitHub\AO` (`Unity 6000.6.7f1`)
> **Cảnh báo:** `Assets/Plugins/Photon3Unity3D.dll` là **Photon PUN Classic v1** (.NET 3.5 / Unity 2017, đã bị Exit Games ngừng hỗ trợ EOL). Chỉ có **`4` script gameplay** ngoài lớp `Photon*` gọi trực tiếp `PhotonManager`/`PhotonView_MultiPlay` (`BattleCharaData`, `CinemaManager`, `SyncData_MultiPlay`, `System_MenuManager`) → rất dễ thay thế bằng `IMultiPlayTransport`.

| Script (`Assembly-CSharp/`) | Số dòng | Dòng lệnh (`~stmt`) | Đánh giá hiện trạng |
|---|---:|---:|---|
| `PhotonManager.cs` | `409` | `88` | Khung trung bình (cần bổ sung) |
| `PhotonMatching.cs` | `151` | `23` | Stub AssetRipper (cần viết lại) |
| `PhotonView_MultiPlay.cs` | `2087` | `127` | Khung trung bình (cần bổ sung) |
| `SyncData_MultiPlay.cs` | `225` | `58` | Stub AssetRipper (cần viết lại) |
| `Game_BattleArea_MultiPlay.cs` | `5102` | `2497` | Đã dựng nền logic lớn |
| `Game_Chara_MA_MultiPlay.cs` | `114` | `4` | Stub AssetRipper (cần viết lại) |
| `Game_Enemy_MA_MultiPlay.cs` | `770` | `278` | Khung trung bình (cần bổ sung) |
| `BattleTurnIcon_MultiPlay.cs` | `257` | `71` | Khung trung bình (cần bổ sung) |
| `ExqRoomManager.cs` | `325` | `19` | Stub AssetRipper (cần viết lại) |
| `ExqRoomListWindow.cs` | `175` | `5` | Stub AssetRipper (cần viết lại) |
| `ExqRoomPartyManager.cs` | `194` | `5` | Stub AssetRipper (cần viết lại) |
| `ExqRoomCreateRoomWindow.cs` | `87` | `0` | Stub AssetRipper (cần viết lại) |
| `ExqRoomDetailWindow.cs` | `142` | `0` | Stub AssetRipper (cần viết lại) |
| `ExqRoomMemberWindow.cs` | `132` | `0` | Stub AssetRipper (cần viết lại) |
| `ExqResultManager.cs` | `134` | `3` | Stub AssetRipper (cần viết lại) |
| `FriendListManager.cs` | `189` | `4` | Stub AssetRipper (cần viết lại) |
| `Game_UI_Chat_Manager.cs` | `150` | `10` | Stub AssetRipper (cần viết lại) |
| `Game_UI_Chat_Input_Manager.cs` | `17` | `0` | Stub AssetRipper (cần viết lại) |
| `Game_UI_Chat_Window_Manager.cs` | `135` | `5` | Stub AssetRipper (cần viết lại) |
| `TakeoverCodeWindow.cs` | `42` | `1` | Stub AssetRipper (cần viết lại) |
| `TakeoverCodeExecWindow.cs` | `65` | `1` | Stub AssetRipper (cần viết lại) |
| `NetworkManager.cs` | `2028` | `553` | Đã dựng nền logic lớn |

---

## Phần 7 — Blueprint Thiết kế Server + Client cho `Project AO` (`2C` + `2A` Host Máy Vật Lý Windows 10)

### 7.1 Bảng So sánh Nhanh Công nghệ Realtime (`2C`)

| Tiêu chí | **`2A` — Self-Hosted `.NET 9` (WebSocket + MessagePack)** *(Đề xuất chốt)* | `2B` — Photon Cloud / PUN2 / Fusion 2 / Photon Server v5 | LiteNetLib (UDP C#) |
|---|---|---|---|
| **Tương thích Unity `6000.6.7f1`** | Rất tốt (`ClientWebSocket` sẵn trong .NET, **0** plugin native) | Phải bỏ `Photon3Unity3D.dll` EOL, port lại lên PUN2/Fusion 2 | Tốt, nhưng cần gói UDP library + xử lý NAT riêng |
| **Kiến trúc Server** | **1 tiến trình `.NET 9` duy nhất** (REST + WS `/ws/multiplay` trên **1 cổng**) | 2 server tách rời (REST + Photon) + phải viết Webhook cầu nối | 1 tiến trình nhưng cần mở cả HTTP + UDP port riêng |
| **Chi phí & Trần CCU** | **0 đ, không giới hạn CCU** (chỉ phụ thuộc RAM/Upload máy Win 10) | Cloud free **20 CCU**; Server v5 free **100 CCU** (chỉ Windows, closed-source) | **0 đ, không giới hạn CCU** |
| **Xuyên NAT / Wi-Fi Mobile** | Cực tốt (HTTP/WSS cổng `443`, dùng được Cloudflare Tunnel miễn phí) | UDP `5055` đôi khi bị chặn (cần fallback WS) | UDP dễ bị chặn trên mạng doanh nghiệp/4G |
| **Authoritative / Chống cheat** | **Dễ nhất:** Server giữ RAM phòng + DB trực tiếp | Mặc định MasterClient (dễ hack nếu không mua Enterprise) | Dễ, tương tự `2A` |
| **Độ phù hợp *Atelier Online*** | **Tối ưu 100%** (Field `10 Hz` + ATB RPC rời rạc, độ trễ 50–100ms mượt) | Thừa tính năng FPS, tốn chi phí/bảo trì | Hợp game action 60Hz hơn là ATB RPG |

### 7.2 Kiến trúc Đề xuất `2A`: `AO.OnlineServer` (`.NET 9`) + Unity 6 `IMultiPlayTransport`

```mermaid
flowchart TB
    subgraph Unity6["Project AO Client (Unity 6000.6.7f1)"]
        Gameplay["Gameplay: Field / Dungeon / Battle / ExqRoom / Chat"]
        Facade["Adapter Facade: PhotonManager & PhotonView_MultiPlay"]
        IFace["interface IMultiPlayTransport"]
        WS["WsMultiPlayTransport (System.Net.WebSockets.ClientWebSocket)"]
        Interp["MultiPlayTransformInterpolator (10 Hz lerp/extrapolation)"]
    end
    subgraph Server["AO.OnlineServer (.NET 9 — 1 Port HTTP/HTTPS + WSS)"]
        EP["REST Endpoints (Reuse AOPrivateServer + Friend/Chat/Auth)"]
        Hub["WebSocket Hub (/ws/multiplay) + Binary Frame Router"]
        RoomMgr["OnlineRoomManager (In-Memory Rooms, Locks, Host Election)"]
        DB["SQLite WAL (nho/vua) hoac PostgreSQL (lon)"]
    end
    Gameplay --> Facade --> IFace --> WS
    Gameplay --> Interp --> WS
    WS <-->|"WSS Binary [FrameType|OpCode|SenderId|Target|MsgPack]"| Hub
    Hub --> RoomMgr
    EP <--> RoomMgr
    EP <--> DB
    RoomMgr <--> DB
```

#### Khung nhị phân WebSocket (Binary Frame Protocol)
```text
+------------+------------+----------------+------------+------------------------+
| FrameType  | OpCode     | SenderActorId  | TargetMode | MsgPackPayload         |
| 1 byte     | 2 byte LE  | 4 byte LE      | 1 byte     | N bytes (0-based OG)   |
+------------+------------+----------------+------------+------------------------+
```
- `FrameType`: `1=Auth`, `2=CreateOrJoinRoom`, `3=LeaveRoom`, `4=RoomPropsPatch` (`EPhotonHashKey`), `5=RpcCall` (`OpCode = idx` trong `RpcList[0..130]`), `6=TransformSync` (`10 Hz`, latest-wins: `[actorId, x, y, z, yaw, animState]`), `7=Heartbeat` (mỗi `20s`), `8=Error/SystemNotice`.
- `TargetMode`: khớp 1:1 với `PhotonTargets` (`0=All, 1=Others, 2=MasterClient, 3=AllBuffered, 4=OthersBuffered, 5=AllViaServer, 6=AllBufferedViaServer, 7=SingleActor`).

#### Giao diện Unity 6 Client (`IMultiPlayTransport.cs` + `MultiPlayTransformInterpolator.cs`)
```csharp
public interface IMultiPlayTransport
{
    bool IsConnected { get; }
    bool IsInRoom { get; }
    int LocalActorId { get; }
    int MasterActorId { get; }
    Task ConnectAsync(string wsUrl, string sessionToken, CancellationToken ct);
    Task DisconnectAsync();
    Task JoinOrCreateRoomAsync(string roomId, bool forceCreate, Dictionary<int, object> props);
    Task LeaveRoomAsync();
    Task PatchRoomPropertiesAsync(Dictionary<int, object> deltaProps);
    Task SendRpcAsync(ushort opCode, byte targetMode, byte[] msgPackPayload, int targetActorId = 0);
    Task SendTransformAsync(int actorId, Vector3 pos, float yaw, byte animState);
    event Action<ushort, int, byte[]> OnRpcReceived;
    event Action<int, Vector3, float, byte> OnTransformReceived;
    event Action<int> OnMasterClientSwitched;
    event Action<int> OnActorJoined;
    event Action<int> OnActorLeft;
}
```
- **`MultiPlayTransformInterpolator` (~60 dòng C#):** Thay thế `PhotonTransformView` cũ. Client gửi mẫu `10 Hz` khi `Vector3.Distance > 0.05f` hoặc góc xoay đổi `> 3°`; máy nhận nội suy tuyến tính `Vector3.Lerp` / `Mathf.LerpAngle` với bộ đệm `~120 ms` (chịu jitter Wi-Fi/4G mượt mà, có clamp extrapolating tối đa `250 ms`).
- **Lợi thế tách lớp:** Nếu tương lai muốn thử lại Photon PUN2 / Fusion 2, chỉ cần viết `PhotonTransportAdapter : IMultiPlayTransport` mà **không sửa gameplay**.

### 7.3 Thiết kế Các Thành phần `[Thiếu Data OG / Server-Only]`

| Thành phần thiếu OG | Thiết kế Đề xuất cho `AO.OnlineServer` |
|---|---|
| **Matchmaking & Cấp phòng (`room/Info`, `Create`)** | `OnlineRoomManager` lưu `ConcurrentDictionary<string, OnlineRoom>` lọc theo `AreaID`, `ERoomFriendOnly`, `eRoomPlan`, số slot trống (`< MaxPlayers`). Token `PHO` do REST ký và WebSocket kiểm tra khi `JoinRoom`. Tự thu hồi phòng rỗng sau `60s`. |
| **Chống gian lận & Khóa xung đột** | Server giữ khóa nguyên tử (`TryReserveGimmick`, `TryClaimSpot`, `TryLockEnemyBattle`): chỉ người đầu tiên nhận thành công; người sau nhận `POP`/`DENY`. Phần thưởng `BattleFinish` & tiến độ quest đồng đội được server xác thực theo `room.ActiveBattleActors`. |
| **Host Migration** | Khi `MasterClient` rớt mạng quá `20s` heartbeat, server chọn actor kế tiếp (`min(JoinedOrder)`), tự nhả mọi khóa gimmick/enemy của Host cũ, phát `OnMasterClientSwitched(newHost)` + `eSystemChat.Left`. |
| **Chat Moderation & Rate-Limit** | `com/chat/*` và `RpcChatData` qua bộ lọc độ dài (`<=120`), từ cấm CSV, rate-limit `1 tin / 1.5s` (tối đa `20 tin / phút`). Friend Apply giới hạn `10 lượt / giờ`. |
| **Auth tự chủ (thay NHN HSP)** | Đăng ký/đăng nhập Username+Password (`Argon2id`) → cấp JWT Access + Refresh Token; `TakeoverCode` sinh CSPRNG 10 ký tự, băm SHA-256 trong DB, TTL `24h`, vô hiệu ngay sau 1 lần dùng. |

### 7.4 Schema Cơ sở Dữ liệu Bổ sung (SQLite WAL / PostgreSQL)

```sql
-- Bổ sung vào DB của AO.OnlineServer (giữ nguyên bảng players/player_tutorials hiện có)
CREATE TABLE IF NOT EXISTS auth_accounts (
    player_id       INTEGER PRIMARY KEY REFERENCES players(id),
    username        TEXT NOT NULL UNIQUE,
    password_hash   TEXT NOT NULL,          -- Argon2id
    email           TEXT UNIQUE,
    created_utc     TEXT NOT NULL,
    last_login_utc  TEXT
);
CREATE TABLE IF NOT EXISTS friends (
    user_id         INTEGER NOT NULL,
    friend_id       INTEGER NOT NULL,
    created_utc     TEXT NOT NULL,
    PRIMARY KEY (user_id, friend_id)
);
CREATE TABLE IF NOT EXISTS friend_requests (
    from_user_id    INTEGER NOT NULL,
    to_user_id      INTEGER NOT NULL,
    created_utc     TEXT NOT NULL,
    PRIMARY KEY (from_user_id, to_user_id)
);
CREATE TABLE IF NOT EXISTS user_blocks (
    user_id         INTEGER NOT NULL,
    blocked_user_id INTEGER NOT NULL,
    created_utc     TEXT NOT NULL,
    PRIMARY KEY (user_id, blocked_user_id)
);
CREATE TABLE IF NOT EXISTS recent_players (
    user_id         INTEGER NOT NULL,
    peer_user_id    INTEGER NOT NULL,
    last_met_utc    TEXT NOT NULL,
    PRIMARY KEY (user_id, peer_user_id)
);
CREATE TABLE IF NOT EXISTS takeover_codes (
    code_hash       TEXT PRIMARY KEY,       -- SHA-256 của mã 1 lần dùng
    player_id       INTEGER NOT NULL,
    expires_utc     TEXT NOT NULL,
    used_utc        TEXT
);
CREATE TABLE IF NOT EXISTS chat_audit_log (
    id              INTEGER PRIMARY KEY AUTOINCREMENT,
    room_id         TEXT,
    sender_id       INTEGER NOT NULL,
    chat_type       INTEGER NOT NULL,       -- eChatType 0..2
    message_text    TEXT NOT NULL,
    created_utc     TEXT NOT NULL
);
```

### 7.5 Hướng dẫn Triển khai trên Máy Vật Lý Windows 10 (`Host Guide`)

1. **Ước lượng tài nguyên:**
   - **`10–50` CCU:** `150–300 MB` RAM, `<5%` CPU, băng thông upload `~10–30 KB/s` mỗi người (`~8–12 Mbps` tổng).
   - **`100–300` CCU:** `0.5–1 GB` RAM, `1–2` CPU cores, nên bật `PostgreSQL` thay SQLite khi vượt `>100` ghi/giây.
2. **3 phương án cho người chơi kết nối (tất cả chỉ cần `1` cổng duy nhất):**
   - **Cloudflare Tunnel (`cloudflared`) — *Khuyên dùng*:** Miễn phí, tự động HTTPS/WSS cổng `443`, không cần mở port router / không lộ IP nhà / vượt CGNAT. Bắt buộc gửi `Heartbeat` mỗi **`20s`** (thấp hơn idle timeout `100s` của Cloudflare).
   - **Caddy / Nginx + Port Forward + DDNS:** Nếu mạng nhà có IP Public riêng, forward đúng 1 cổng `443` → máy Win 10 (`Kestrel`).
   - **LAN / Tailscale / ZeroTier:** Dành cho test nội bộ hoặc nhóm bạn bè kín.
3. **Vận hành Windows 10 ổn định:**
   - Publish self-contained (`dotnet publish -c Release -r win-x64 --self-contained false`).
   - Chạy nền dạng **Windows Service** qua **NSSM** hoặc `sc.exe` (tự khởi động lại khi crash / sau reboot).
   - Tắt Sleep/Hibernate, cố định IP LAN cho máy host, tạo Task Scheduler sao lưu SQLite bằng `.backup` (an toàn khi đang bật `WAL`) mỗi ngày sang ổ đĩa phụ.
   - Mở firewall nội bộ chỉ đúng port Kestrel (ví dụ `18180` nếu sau Tunnel).

### 7.6 Lộ trình 4 Chặng Triển khai Online trên Repo `Project AO`

| Chặng | Mục tiêu | Đầu việc chính | Điều kiện hoàn tất |
|---|---|---|---|
| **`O1`** | Auth, Friend & Chat REST | Bỏ NHN HSP; làm `auth_accounts` + `Takeover`, `7` API `com/friend/*`, `com/chat/{Message,Lobby}` | 2 tài khoản kết bạn/chặn/tìm kiếm/chuyển máy thành công |
| **`O2`** | WS Hub & Field Co-op | Xây `AO.OnlineServer` `/ws/multiplay` + `WsMultiPlayTransport` + `MultiPlayTransformInterpolator` + Gimmick/Spot locks | 2–4 client gặp nhau mượt trên Albus, chat/stamp/Bột Tiên/rương đồng bộ |
| **`O3`** | Co-op ATB Battle & Dungeon | Nối `battle/Join`, `RpcBattle*` interrupt/continue/escape, `MultiPlay_DungeonData`, `CharaDungeonReady` | 2 người nhảy vào cùng đánh `900000001` & leo tầng Dungeon không lệch trạng thái |
| **`O4`** | `ExqRoom`, Alchemy & Stress | Dựng `ExqRoomManager` (`eExqPunStep 0..15`), Co-op Alchemy, Host Migration test, giả lập 20–50 bot trên máy Win 10 | Kiểm thử rớt mạng Host giữa trận + đo RAM/CPU/Mbps ổn định |

