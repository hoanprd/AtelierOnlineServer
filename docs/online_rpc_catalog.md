# Từ điển Giao thức Realtime Multiplayer (`RpcList`, `Send_*`, `Rpc*`, `MultiPlay_*`) — Atelier Online JP `v3.15.3`

> **Tài liệu chính:** Quay về [online_protocol_reference.md](./online_protocol_reference.md) để xem kiến trúc tổng quan, sơ đồ tuần tự Mermaid, đặc tả `26` HTTP REST APIs, State Machines và Blueprint `.NET 9` WebSocket (`2A`) + hướng dẫn host Windows 10.
>
> **Nguồn trích xuất `[Xác minh OG]`:**
> - `AssetRipperExportFinal/ExportedProject/Assets/Resources/PhotonServerSettings.asset` (`131` entries `RpcList[0..130]`, `HostType=1`, `PreferredRegion=3`, `ServerPort=5055`, `ChatAppID=""`, `VoiceAppID=""`).
> - `tools/dump_arm64/dump.cs` (`8,055` classes; `66/66` `Rpc*`, `79` `PhotonView_MultiPlay.Send_*`, `80` `Receive_*/Func_*/Chat`, `22` `MultiPlay_*`).
> - `E:\ProjectAO\GhỉraExport\exportAOJP.c` (`MessagePack_Formatters_Rpc*Formatter__Serialize` — **đã kiểm chứng chéo `66/66` khớp chính xác `WriteFixedArrayHeaderUnsafe` == số lượng `[KeyAttribute]` theo thứ tự kế thừa cha → con, `0` sai lệch**).
> - `E:\PostGitHub\AO\Assets\Scripts\Assembly-CSharp\PhotonManager.cs` (`sr_str*` custom room property keys).

---

## 1. Bảng Custom Room Properties — `EPhotonHashKey` (`0..17`, `eEnumMax = 18`)

> `[Xác minh OG]` Trích từ `EPhotonHashKey.cs`, `EPhotonHashKeyDataType.cs` và `PhotonManager.cs` (`sr_str*`). Trong Blueprint `2A`, `OnlineRoom.Properties` giữ nguyên đúng `18` khóa này dưới dạng Dictionary lọc phòng.

| Idx | Enum `EPhotonHashKey` | Chuỗi khóa thực tế (Photon Hashtable) | Kiểu `EPhotonHashKeyDataType` | Lọc Lobby | Công dụng |
|---:|---|---|---|:---:|---|
| `0` | `eRoomID` | `"RoomId"` | `eTypeString` | Yes | Mã định danh phòng (tương ứng `ExploreRoomCreate.PHO`). |
| `1` | `eRoomIndex` | `GetRoomIndexHashKey(playerId)` | `eTypeInteger` | No | Slot vị trí người chơi trong phòng (`0..3`), khóa động theo `playerId` (không dùng hằng `sr_str*` tĩnh). |
| `2` | `eAreaID` | `"AreaId"` | `eTypeInteger` | Yes | `AreaID` hiện tại của phòng (`areaInfo.json`). |
| `3` | `eRoomNameID` | `"RoomName"` | `eTypeString` | Yes | Tên phòng hiển thị (ExqRoom / Field). |
| `4` | `eUserIDList` | `"UserId"` | `eTypeObject (`long[]`)` | Yes | Danh sách `UID` các thành viên đang ở trong phòng. |
| `5` | `eFriendIDList` | `"FriendId"` | `eTypeObject (`long[]`)` | Yes | Danh sách `UID` bạn bè của chủ phòng (lọc phòng bạn bè). |
| `6` | `eQuestID` | `"QuestId"` | `eTypeInteger` | Yes | `QuestDF` mục tiêu của phòng (0 = đi tự do / `DEFAULT_ROOM_QUEST_ID`). |
| `7` | `eLeaderCharaIDList` | `"LeaderCharaID"` | `eTypeObject (`int[]`)` | Yes | Danh sách `CharaDF` trưởng nhóm của từng người chơi. |
| `8` | `eLeaderCharaLvList` | `"LeaderCharaLvList"` | `eTypeObject (`int[]`)` | Yes | Danh sách cấp độ `LV` trưởng nhóm của từng người chơi. |
| `9` | `eUserNameList` | `"UserNameList"` | `eTypeObject (`string[]`)` | Yes | Danh sách tên hiển thị người chơi trong phòng. |
| `10` | `eRoomPlan` | `"RoomPlan"` | `eTypeInteger` | Yes | Chính sách tuyển đội (`roomPlan.json`, `iDf=0..6`). |
| `11` | `eExqReadySTT` | `"ExqReadySTT"` | `eTypeInteger` | Yes | Trạng thái phòng `ExqRoom` (`EExqReadySTT`: `0=eNONE, 1=ePREPARATION, 2=ePROGRESS`). |
| `12` | `eRoomComment` | `"RoomComment"` | `eTypeString` | Yes | Lời nhắn tuyển thành viên do chủ phòng đặt. |
| `13` | `eExqOwnerUserID` | `"ExqOwnerUserID"` | `eTypelong` | Yes | `UID` chủ phòng `ExqRoom` hiện tại. |
| `14` | `eExqFriendOnly` | `"ExqFriendOnly"` | `eTypeInteger` | Yes | Cờ giới hạn bạn bè (`ERoomFriendOnly`: `0=eAll, 1=eFriendOnly`). |
| `15` | `eExqNGUserIDList` | `"ExqNGUserIDList"` | `eTypeObject (`long[]`)` | Yes | Danh sách `UID` bị chặn/kick khỏi phòng `ExqRoom`. |
| `16` | `eExqRetireUserIDList` | `"ExqRetireUserIDList"` | `eTypeObject (`long[]`)` | Yes | Danh sách `UID` đã rút lui khỏi lượt `ExqRoom` đang chạy. |
| `17` | `eExqLockQuestIDList` | `"ExqLockQuestIDList"` | `eTypeObject (`int[]`)` | No | Danh sách `QuestDF` bị khóa trong phòng `ExqRoom`. |

---

## 2. Danh sách `PhotonServerSettings.RpcList` (`0..130`, tổng `131` entry)

> `[Xác minh OG]` Thứ tự chính xác trong `PhotonServerSettings.asset`. Trong Photon PUN Classic, client gửi **chỉ số byte** `idx` thay vì chuỗi tên RPC để tiết kiệm băng thông; khi thiết kế `2A` (WebSocket `.NET 9`), có thể giữ nguyên bảng `ushort OpCode` `0..130` (1:1 với `RpcList`) để dễ đối chiếu debug với bản gốc.

| Idx | Tên RPC (`RpcList`) | Phân nhóm Domain | Trạng thái sử dụng OG |
|---:|---|---|---|
| `0` | `Chat` | Realtime Chat | Active OG |
| `1` | `DestroyRpc` | PUN Classic Built-in (Legacy) | Built-in PUN (có thể bỏ ở `2A`) |
| `2` | `Func_BattleCharaData` | Co-op ATB Battle | Active OG |
| `3` | `Func_BattleData` | Co-op ATB Battle | Active OG |
| `4` | `Func_BattleEncount` | Co-op ATB Battle | Active OG |
| `5` | `Func_BattleFinish` | Co-op ATB Battle | Active OG |
| `6` | `Func_BattleLogData` | Co-op ATB Battle | Active OG |
| `7` | `Func_BattleMemberData` | Co-op ATB Battle | Active OG |
| `8` | `Func_BattleStrategy` | Co-op ATB Battle | Active OG |
| `9` | `Func_BattleTurn` | Co-op ATB Battle | Active OG |
| `10` | `Func_CharaAnimation` | Field Chara, Time & Weather | Active OG |
| `11` | `Func_CharaData` | Field Chara, Time & Weather | Active OG |
| `12` | `Func_CharaLeaderMemberIndex` | Field Chara, Time & Weather | Active OG |
| `13` | `Func_CharaMemberData` | Field Chara, Time & Weather | Active OG |
| `14` | `Func_ChatData` | Realtime Chat | Active OG |
| `15` | `Func_EnemyData` | Field Enemy, Gimmick & Effect | Active OG |
| `16` | `Func_EnemyMemberData` | Field Enemy, Gimmick & Effect | Active OG |
| `17` | `Func_GimmickBreak` | Field Enemy, Gimmick & Effect | Active OG |
| `18` | `Func_GimmickData` | Field Enemy, Gimmick & Effect | Active OG |
| `19` | `Func_JoinRoom` | Room, Presence & Sync | Active OG |
| `20` | `InstantiateRpc` | PUN Classic Built-in (Legacy) | Built-in PUN (có thể bỏ ở `2A`) |
| `21` | `OnAwakeRPC` | PUN Classic Built-in (Legacy) | Built-in PUN (có thể bỏ ở `2A`) |
| `22` | `PickupItemInit` | PUN Classic Built-in (Legacy) | Built-in PUN (có thể bỏ ở `2A`) |
| `23` | `PunPickup` | PUN Classic Built-in (Legacy) | Built-in PUN (có thể bỏ ở `2A`) |
| `24` | `PunPickupSimple` | PUN Classic Built-in (Legacy) | Built-in PUN (có thể bỏ ở `2A`) |
| `25` | `PunRespawn` | PUN Classic Built-in (Legacy) | Built-in PUN (có thể bỏ ở `2A`) |
| `26` | `RequestForPickupItems` | Co-op Quest & ExqRoom | Typo/Legacy OG (đã có bản mới tương ứng) |
| `27` | `RequestForPickupTimes` | Co-op Quest & ExqRoom | Typo/Legacy OG (đã có bản mới tương ứng) |
| `28` | `SetSyncData` | Room, Presence & Sync | Active OG |
| `29` | `Func_BattleTimeScale` | Co-op ATB Battle | Active OG |
| `30` | `Func_CharaRoomIndex` | Field Chara, Time & Weather | Active OG |
| `31` | `Func_DayTime` | Field Chara, Time & Weather | Active OG |
| `32` | `Func_Test` | Other / Utility | Typo/Legacy OG (đã có bản mới tương ứng) |
| `33` | `Func_CharaMemberEquipmentData` | Field Chara, Time & Weather | Active OG |
| `34` | `Func_QuestData` | Co-op Quest & ExqRoom | Active OG |
| `35` | `Func_EnemyMemberList` | Field Enemy, Gimmick & Effect | Active OG |
| `36` | `Update_BattleLogData` | Co-op ATB Battle | Active OG |
| `37` | `Receive_BattleData` | Co-op ATB Battle | Active OG |
| `38` | `RPC_GimmickData` | Field Enemy, Gimmick & Effect | Typo/Legacy OG (đã có bản mới tương ứng) |
| `39` | `Receive_Mew_BattleData` | Co-op ATB Battle | Typo/Legacy OG (đã có bản mới tương ứng) |
| `40` | `Receive_New_BattleData` | Co-op ATB Battle | Active OG |
| `41` | `Receive_New_AlchemyData` | Co-op Field Alchemy | Active OG |
| `42` | `Receive_Update_AlchemyData` | Co-op Field Alchemy | Active OG |
| `43` | `Receive_New_AlchemyMaterialData` | Co-op Field Alchemy | Active OG |
| `44` | `Receive_AlchemyData` | Co-op Field Alchemy | Active OG |
| `45` | `Receive_AlchemyData_Update` | Co-op Field Alchemy | Active OG |
| `46` | `Receive_AlchemyMaterialSelectStart` | Co-op Field Alchemy | Active OG |
| `47` | `Receive_QuestData` | Co-op Quest & ExqRoom | Active OG |
| `48` | `Receive_QuestData_Update` | Co-op Quest & ExqRoom | Active OG |
| `49` | `Receive_QuestOrder` | Co-op Quest & ExqRoom | Active OG |
| `50` | `Receive_CharaData` | Field Chara, Time & Weather | Active OG |
| `51` | `Receive_CharaAnimation` | Field Chara, Time & Weather | Active OG |
| `52` | `Receive_InfomationMessage` | Room, Presence & Sync | Typo/Legacy OG (đã có bản mới tương ứng) |
| `53` | `Receive_CharaItemUse` | Field Chara, Time & Weather | Active OG |
| `54` | `Receive_JoinRoom` | Room, Presence & Sync | Active OG |
| `55` | `Receive_BattleJoin` | Co-op ATB Battle | Active OG |
| `56` | `Receive_CharaAreaChange` | Field Chara, Time & Weather | Active OG |
| `57` | `Receive_Dungeon` | Co-op Dungeon | Active OG |
| `58` | `Receive_DungeonData` | Co-op Dungeon | Active OG |
| `59` | `Func_BattleInterruptSkill` | Co-op ATB Battle | Active OG |
| `60` | `Receive_BattleData_Update` | Co-op ATB Battle | Active OG |
| `61` | `Receive_BattleEncount` | Co-op ATB Battle | Active OG |
| `62` | `Receive_EnemyData` | Field Enemy, Gimmick & Effect | Active OG |
| `63` | `Func_BattleInterruptSkillUpdate` | Co-op ATB Battle | Active OG |
| `64` | `Func_BattleInterruptItem` | Co-op ATB Battle | Active OG |
| `65` | `Func_BattleInterruptItemUpdate` | Co-op ATB Battle | Active OG |
| `66` | `Receive_MakeCharaEffect` | Field Enemy, Gimmick & Effect | Active OG |
| `67` | `Receive_RemoveCharaEffect` | Field Enemy, Gimmick & Effect | Active OG |
| `68` | `Receive_CreateCharaEffect` | Field Enemy, Gimmick & Effect | Active OG |
| `69` | `Receive_EffectData` | Field Enemy, Gimmick & Effect | Active OG |
| `70` | `Receive_EnemyCheck` | Field Enemy, Gimmick & Effect | Active OG |
| `71` | `Func_GimmickExec` | Field Enemy, Gimmick & Effect | Active OG |
| `72` | `Receive_CharaWarpFlag` | Field Chara, Time & Weather | Active OG |
| `73` | `Func_BattleInterruptSkillCancel` | Co-op ATB Battle | Active OG |
| `74` | `Receive_RoomData` | Room, Presence & Sync | Active OG |
| `75` | `Receive_UseFairyPowder` | Field Chara, Time & Weather | Active OG |
| `76` | `Receive_DungeonExit` | Co-op Dungeon | Active OG |
| `77` | `Receive_SetRoomIndex` | Room, Presence & Sync | Active OG |
| `78` | `Func_BattleInterruptItemCancel` | Co-op ATB Battle | Active OG |
| `79` | `Receive_EnemyIDTable` | Field Enemy, Gimmick & Effect | Active OG |
| `80` | `Receive_GimmickIDTable` | Field Enemy, Gimmick & Effect | Active OG |
| `81` | `Receive_CharaRck` | Field Chara, Time & Weather | Active OG |
| `82` | `Func_BattleContinue` | Co-op ATB Battle | Active OG |
| `83` | `Func_BattleContinueJoin` | Co-op ATB Battle | Active OG |
| `84` | `Func_RestContinue` | Co-op ATB Battle | Active OG |
| `85` | `Receive_InformationMessage` | Room, Presence & Sync | Active OG |
| `86` | `Receive_ChangeLeader` | Field Chara, Time & Weather | Active OG |
| `87` | `Receive_UpdateAbnormalState` | Co-op ATB Battle | Active OG |
| `88` | `Receive_CoroutineEnd` | Room, Presence & Sync | Active OG |
| `89` | `Receive_CoroutineStart` | Room, Presence & Sync | Active OG |
| `90` | `Receive_MasterLiving` | Room, Presence & Sync | Active OG |
| `91` | `Receive_FinishRoomIndex` | Room, Presence & Sync | Active OG |
| `92` | `Receive_Living` | Room, Presence & Sync | Active OG |
| `93` | `Func_GimmickReserve` | Field Enemy, Gimmick & Effect | Active OG |
| `94` | `Func_BattleEscapeGuest` | Co-op ATB Battle | Active OG |
| `95` | `Func_BattleInterruptJoin` | Co-op ATB Battle | Active OG |
| `96` | `Receive_CharaForceWarpFlag` | Field Chara, Time & Weather | Active OG |
| `97` | `Receive_CharaDungeonReady` | Co-op Dungeon | Active OG |
| `98` | `Receive_CharaWarpSwitch` | Field Chara, Time & Weather | Active OG |
| `99` | `Receive_FinishJoinRoom` | Room, Presence & Sync | Active OG |
| `100` | `Receive_NotCharaExist` | Field Chara, Time & Weather | Active OG |
| `101` | `Receive_FinishLeaveRoom` | Room, Presence & Sync | Active OG |
| `102` | `Receive_LeaveRoom` | Room, Presence & Sync | Active OG |
| `103` | `Func_GimmickReserveListAdd` | Field Enemy, Gimmick & Effect | Active OG |
| `104` | `Func_GimmickReserveListRemove` | Field Enemy, Gimmick & Effect | Active OG |
| `105` | `Receive_RequestProfile` | Co-op Quest & ExqRoom | Active OG |
| `106` | `Receive_MyProfile` | Room, Presence & Sync | Active OG |
| `107` | `Func_RainTime` | Field Chara, Time & Weather | Active OG |
| `108` | `Func_BattleEscapeRemove` | Co-op ATB Battle | Active OG |
| `109` | `Func_BattleStartSkill` | Co-op ATB Battle | Active OG |
| `110` | `Receive_PerfectDungeonData` | Co-op Dungeon | Active OG |
| `111` | `Receive_PerfectEffectData` | Field Enemy, Gimmick & Effect | Active OG |
| `112` | `Receive_PerfectGimmickData` | Field Enemy, Gimmick & Effect | Active OG |
| `113` | `Receive_RequestDungeonData` | Co-op Quest & ExqRoom | Active OG |
| `114` | `Receive_RequestEffectData` | Co-op Quest & ExqRoom | Active OG |
| `115` | `Receive_RequestGimmickData` | Co-op Quest & ExqRoom | Active OG |
| `116` | `Func_ZoneChange` | Field Chara, Time & Weather | Active OG |
| `117` | `Receive_PhotonMessage` | Room, Presence & Sync | Active OG |
| `118` | `Func_BattleTurnCountUpdate` | Co-op ATB Battle | Active OG |
| `119` | `Func_BattleUseItem` | Co-op ATB Battle | Active OG |
| `120` | `Receive_ExqRoomInfo` | Co-op Quest & ExqRoom | Active OG |
| `121` | `Receive_ExqDeparture` | Co-op Quest & ExqRoom | Active OG |
| `122` | `Receive_ExqQuestClear` | Co-op Quest & ExqRoom | Active OG |
| `123` | `Receive_ExqBreakup` | Co-op Quest & ExqRoom | Active OG |
| `124` | `Receive_ExqOwnerQuestFailed` | Co-op Quest & ExqRoom | Active OG |
| `125` | `Receive_ExqReturnRoom` | Co-op Quest & ExqRoom | Active OG |
| `126` | `Receive_ExqOwnerRoomCreate` | Co-op Quest & ExqRoom | Active OG |
| `127` | `Func_ExtraQuestContinue` | Co-op Quest & ExqRoom | Active OG |
| `128` | `Func_ExtraWithdrawalJoin` | Co-op Quest & ExqRoom | Active OG |
| `129` | `Receive_ExqCancelOrder` | Co-op Quest & ExqRoom | Active OG |
| `130` | `Func_SnowTime` | Field Chara, Time & Weather | Active OG |

---

## 3. Ánh xạ `PhotonView_MultiPlay.Send_*` → `[PunRPC]` Receiver (`79` method)

> `[Xác minh OG]` Chữ ký trích từ `dump.cs`; `PhotonTargets` và payload `Rpc*` trích từ `exportAOJP.c`. Các method không gọi trực tiếp `PhotonView__RPC` (như `Send_All`, `Send_Time`, `Send_BattleEncountLocal`) là wrapper/coroutine điều phối nội bộ, hoặc helper `static` chưa xuất riêng nhánh gọi trong Ghidra (`Send_*` gọi lại overload).

| # | Method `Send_*` (`dump.cs`) | Receiver `[PunRPC]` | `PhotonTargets` | Payload `Rpc*` | Thẩm quyền gửi |
|---:|---|---|---|---|---|
| `1` | `Send_InformationMessage(string msg)` | `Receive_InformationMessage` | `Others` | `RpcInformationMessage___ctor` | Any / Member |
| `2` | `Send_DayTime(float daytime)` | `Func_DayTime` | `Others` | `RpcTime___ctor` | MasterClient / Host |
| `3` | `Send_RainTime(float raintime)` | `Func_RainTime` | `Others` | `RpcTime___ctor` | MasterClient / Host |
| `4` | `Send_SnowTime(float snowtime)` | `Func_SnowTime` | `Others` | `RpcTime___ctor` | MasterClient / Host |
| `5` | `Send_Living()` | `Receive_Living` | `Others` | `RpcLiving___ctor` | Any / Member |
| `6` | `Send_NotCharaExist()` | `Receive_NotCharaExist` | `Others` | `RpcNotCharaExist___ctor` | Any / Member |
| `7` | `Send_ExqRoomInfo(ExqRoom_SendArgParam arg)` | `Receive_ExqRoomInfo` | `All` | `RpcExqRoomInfo___ctor` | Any / Member |
| `8` | `Send_ExqBreakup()` | `Receive_ExqBreakup` | — | — | MasterClient / Host |
| `9` | `Send_ExqDeparture()` | `Receive_ExqDeparture` | — | — | MasterClient / Host |
| `10` | `Send_ExqCancelOrder(int questID)` | `Receive_ExqCancelOrder` | `All` | `RpcExqCancelOrderData___ctor` | Any / Member |
| `11` | `Send_ExqQuestClear(int inkeyCharaMatchCount)` | `Receive_ExqQuestClear` | `All` | `RpcExqQuestClear___ctor` | Any / Member |
| `12` | `Send_ExqOwnerQuestFailed()` | `Receive_ExqOwnerQuestFailed` | `All` | — | MasterClient / Host |
| `13` | `Send_ExqReturnRoom(string sendRoomName)` | `Receive_ExqReturnRoom` | `Others` | `RpcExqReturnRoom___ctor` | Any / Member |
| `14` | `Send_ExqOwnerRoomCreate()` | `Receive_ExqOwnerRoomCreate` | `Others` | — | MasterClient / Host |
| `15` | `Send_AlchemyData(int key, Dictionary<string, object> obj, bool bNew = False)` | `Receive_AlchemyData` | — | — | Any / Member |
| `16` | `Send_AlchemyMaterialSelectStart(int key, int index, int charaID)` | `Receive_AlchemyMaterialSelectStart` | `AllViaServer` | `RpcAlchemyMaterialSelectStart___ctor` | Any / Member |
| `17` | `Send_BattleData(int key, Dictionary<string, object> obj, bool bNew = False, int targetId = -1)` | `Receive_BattleData` | `Others`, `Actor/Var(iVar2)` | `RpcBattleData___ctor` | Any / Member |
| `18` | `Send_BattleEncount(MultiPlay_CharaData chara, MultiPlay_EnemyData enemy)` | `Receive_BattleEncount` | — | — | MasterClient / Host |
| `19` | `Send_BattleEncountLocal(MultiPlay_CharaData chara, long enemyId, int enemyNo, bool isStrike, bool localFlag = True)` | (Coroutine wrapper -> `Func_BattleEncount`) | — | *(coroutine)* | MasterClient / Host |
| `20` | `Send_BattleTurn(MultiPlay_BattleData data, MultiPlay_CharaData chara, int turn)` | `Func_BattleTurn` | `AllViaServer` | `RpcBattleTurn___ctor` | Any / Member |
| `21` | `Send_BattleStrategy(MultiPlay_CharaData data, int strategy, bool isReset)` | `Func_BattleStrategy` | `All` | `RpcBattleStrategy___ctor` | Any / Member |
| `22` | `Send_BattleInterruptSkill(MultiPlay_BattleMemberData data, int skillListID)` | `Func_BattleInterruptSkill` | `AllViaServer` | `RpcBattleInterruptSkill___ctor` | Guest / Any |
| `23` | `Send_BattleInterruptSkillCancel(MultiPlay_BattleMemberData data)` | `Func_BattleInterruptSkillCancel` | `AllViaServer` | `RpcBattleInterruptSkillCancel___ctor` | Guest / Any |
| `24` | `Send_BattleInterruptItem(MultiPlay_BattleCharaData data, int itemListID, int df)` | `Func_BattleInterruptItem` | `AllViaServer` | `RpcBattleInterruptItem___ctor` | Guest / Any |
| `25` | `Send_BattleInterruptItemCancel(MultiPlay_BattleCharaData data)` | `Func_BattleInterruptItemCancel` | `AllViaServer` | `RpcBattleInterruptItemCancel___ctor` | Guest / Any |
| `26` | `Send_BattleUseItem(int charaID, long itemID)` | `Func_BattleUseItem` | `Others` | `RpcBattleUseItem___ctor` | Any / Member |
| `27` | `Send_BattleStartSkill(int index, int skillID)` | `Func_BattleStartSkill` | `AllViaServer` | `RpcBattleStartSkill___ctor` | Any / Member |
| `28` | `Send_ZoneChange(int index, int zoneID)` | `Func_ZoneChange` | `AllViaServer` | `RpcZoneChange___ctor` | Any / Member |
| `29` | `Send_BattleTurnCountUpdate(int id, int count)` | `Func_BattleTurnCountUpdate` | — | — | Any / Member |
| `30` | `Send_BattleEscapeRemove(int charaID, int uniqueID)` | `Func_BattleEscapeRemove` | `MasterClient` | `RpcBattleEscapeRemove___ctor` | Guest -> MasterClient |
| `31` | `Send_ExtraQuestRetire(int charaID, bool isHost, int df = 0)` | (Xem `RpcList` mục 2 / overload nội bộ) | `AllViaServer` | `RpcExqContinue___ctor` | Any / Member |
| `32` | `Send_BattleContinue(int charaID, bool cont, int df = 0)` | `Func_BattleContinue` | `AllViaServer` | `RpcBattleContinue___ctor` | Any / Member |
| `33` | `Send_ExtraWithdrawalJoin(int charaID, bool isHost)` | `Func_ExtraWithdrawalJoin` | — | — | Any / Member |
| `34` | `Send_BattleContinueJoin(int charaID)` | `Func_BattleContinueJoin` | — | — | Any / Member |
| `35` | `Send_BattleJoin(MultiPlay_CharaData chara1, MultiPlay_CharaData chara2)` | `Receive_BattleJoin` | `AllViaServer` | `RpcBattleJoin___ctor` | Guest / Any |
| `36` | `Send_CharaData(int key, Dictionary<string, object> obj, int targetId = -1)` | `Receive_CharaData` | `Others`, `Actor/Var(iVar2)` | `RpcCharaData___ctor` | Any / Member |
| `37` | `Send_CharaWarpFlag(int charaID, bool flag)` | `Receive_CharaWarpFlag` | `Others` | `RpcCharaWarpFlag___ctor` | Any / Member |
| `38` | `Send_CharaWarpSwitch(int charaID, bool sw)` | `Receive_CharaWarpSwitch` | `Others` | `RpcCharaWarpSwitch___ctor` | Any / Member |
| `39` | `Send_CharaDungeonReady(int charaID, bool ready)` | `Receive_CharaDungeonReady` | `All` | `RpcCharaDungeonReady___ctor` | Any / Member |
| `40` | `Send_CharaItemUse(int charaID, float[] healHpRate, int[] healState, int useType, int range, bool others)` | `Receive_CharaItemUse` | `All` | `RpcCharaItemUse___ctor` | Any / Member |
| `41` | `Send_UpdateAbnormalState(int charaID)` | `Receive_UpdateAbnormalState` | `AllViaServer` | `RpcUpdateAbnormalState___ctor` | Any / Member |
| `42` | `Send_CharaAnimation()` | `Receive_CharaAnimation` | `Others` | `RpcCharaAnimation___ctor` | Any / Member |
| `43` | `Send_RequestProfile(int charaID, int requesterCharaID)` | `Receive_RequestProfile` | `Actor/Var(iVar6)` | `RpcRequestProfile___ctor` | Guest / Any |
| `44` | `Send_MyProfile(int charaID, int targetCharaID, PartyMember leader)` | `Receive_MyProfile` | `Actor/Var(iVar2)` | `RpcMyProfile___ctor` | Any / Member |
| `45` | `Send_ChatData(int type, string text, int situation = 0)` | `Func_ChatData` | `AllViaServer` | `RpcChatData___ctor` | Any / Member |
| `46` | `Send_DungeonData(int key, Dictionary<string, object> obj, int targetId = -1)` | `Receive_DungeonData` | `Others`, `Actor/Var(iVar2)` | `RpcDungeonData___ctor` | Any / Member |
| `47` | `Send_RequestDungeonData(int key, int playerId)` | `Receive_RequestDungeonData` | `Others` | `RpcRequestDungeonData___ctor` | Guest / Any |
| `48` | `Send_PerfectDungeonData(int key, int playerId, Dictionary<string, object> obj)` | `Receive_PerfectDungeonData` | `Others` | `RpcPerfectDungeonData___ctor` | MasterClient / Host |
| `49` | `Send_Dungeon(int charaID, int dungeonID, int dungeonFloor, bool fieldDungeon, int areaId, int stageId, int spawnId)` | `Receive_Dungeon` | `AllViaServer` | `RpcDungeon___ctor` | Any / Member |
| `50` | `Send_DungeonExit(int charaID, int dungeonID, int dungeonFloor, int stageID)` | `Receive_DungeonExit` | `AllViaServer` | `RpcDungeonExit___ctor` | Any / Member |
| `51` | `Send_CoroutineStart(int kind, int charaId, int dungeonId, int floorId)` | `Receive_CoroutineStart` | `AllViaServer` | `RpcDungeonCoroutine___ctor` | Any / Member |
| `52` | `Send_CoroutineEnd(int kind, int charaId, int dungeonId, int floorId)` | `Receive_CoroutineEnd` | `AllViaServer` | `RpcDungeonCoroutine___ctor` | Any / Member |
| `53` | `Send_EnemyData(long key, Dictionary<string, object> obj, int targetId = -1)` | `Receive_EnemyData` | `Others`, `Actor/Var(iVar2)` | `RpcEnemyData___ctor` | MasterClient / Host |
| `54` | `Send_EnemyCheck(long enemyId)` | `Receive_EnemyCheck` | `AllViaServer` | `RpcEnemyCheck___ctor` | Any / Member |
| `55` | `Send_EffectData(int key, Dictionary<string, object> obj, int targetId = -1)` | `Receive_EffectData` | `Others`, `Actor/Var(iVar2)` | `RpcEffectData___ctor` | Any / Member |
| `56` | `Send_RequestEffectData(int key, int playerId)` | `Receive_RequestEffectData` | — | — | Guest / Any |
| `57` | `Send_PerfectEffectData(int key, int playerId, Dictionary<string, object> obj)` | `Receive_PerfectEffectData` | `Others` | `RpcPerfectEffectData___ctor` | MasterClient / Host |
| `58` | `Send_CreateCharaEffect(int charaID, int effectId, Vector3 localOffset, int soundId = -1)` | `Receive_CreateCharaEffect` | `AllViaServer` | `RpcCreateCharaEffect___ctor` | Any / Member |
| `59` | `Send_RemoveCharaEffect(int charaID, int effectId, eSoundID sound = -1)` | `Receive_RemoveCharaEffect` | `AllViaServer` | `RpcRemoveCharaEffect___ctor` | Any / Member |
| `60` | `Send_GimmickData(long key, Dictionary<string, object> obj, int targetId = -1)` | `Func_GimmickData` | `Others`, `Actor/Var(iVar2)` | `RpcGimmickData___ctor` | Any / Member |
| `61` | `Send_RequestGimmickData(long key, int playerId)` | `Receive_RequestGimmickData` | `Others` | `RpcRequestGimmickData___ctor` | Guest / Any |
| `62` | `Send_PerfectGimmickData(long key, int playerId, Dictionary<string, object> obj)` | `Receive_PerfectGimmickData` | `Others` | `RpcPerfectGimmickData___ctor` | MasterClient / Host |
| `63` | `Send_GimmickExec(int charaID, MultiPlay_GimmickData data)` | `Func_GimmickExec` | `AllViaServer` | `RpcGimmickExec___ctor` | Any / Member |
| `64` | `Send_GimmickReserveListAdd(MultiPlay_GimmickData data, int charaID)` | `Func_GimmickReserveListAdd` | — | — | Any / Member |
| `65` | `Send_GimmickReserveListRemove(long gimmickID, int charaID)` | `Func_GimmickReserveListRemove` | `AllViaServer` | `RpcGimmickReserveListRemove___ctor` | Any / Member |
| `66` | `Send_QuestData(int key, Dictionary<string, object> obj, bool bNew = False)` | `Receive_QuestData` | — | — | Any / Member |
| `67` | `Send_QuestOrder(int df, int charaID)` | `Receive_QuestOrder` | — | — | Any / Member |
| `68` | `Send_SetRoomIndex()` | `Receive_SetRoomIndex` | `AllViaServer` | `RpcRoomIndex___ctor` | Any / Member |
| `69` | `Send_FinishRoomIndex(int playerId)` | `Receive_FinishRoomIndex` | `AllViaServer` | `RpcRoomIndex___ctor` | MasterClient / Host |
| `70` | `Send_JoinRoom(int key, Dictionary<string, object> obj)` | `Receive_JoinRoom` | `AllViaServer` | `RpcJoinRoom___ctor` | Guest / Any |
| `71` | `Send_FinishJoinRoom(int key)` | `Receive_FinishJoinRoom` | `AllViaServer` | `RpcFinishJoinRoom___ctor` | Guest / Any |
| `72` | `Send_LeaveRoom(int playerId)` | `Receive_LeaveRoom` | `AllViaServer` | `RpcLeaveRoom___ctor` | Any / Member |
| `73` | `Send_FinishLeaveRoom(int playerId)` | `Receive_FinishLeaveRoom` | `AllViaServer` | `RpcLeaveRoom___ctor` | Any / Member |
| `74` | `Send_SuspendRequest(int sendCharaId, int suspendCharaId)` | `Receive_SuspendRequest` | — | — | Guest / Any |
| `75` | `Send_FinishSuspend(int sendCharaId, int suspendCharaId)` | `Receive_FinishSuspend` | — | — | Any / Member |
| `76` | `Send_RoomData(Dictionary<string, object> obj)` | `Receive_RoomData` | `Others` | `RpcRoomData___ctor` | Any / Member |
| `77` | `Send_All(int targetId)` | (Local orchestrator -> `Send_BattleData`, `Send_CharaData`, `Send_DungeonData`, `Send_EffectData`, `Send_Time`) | — | — | Any / Member |
| `78` | `Send_Time()` | (Wrapper -> `Send_DayTime`, `Send_RainTime`, `Send_SnowTime`) | — | — | Any / Member |
| `79` | `Send_ExistKey(int targetCharaId)` | (Helper / Local state) | — | — | Any / Member |

---

## 4. Đặc tả đầy đủ `66` DTO `Rpc*` (MessagePack 0-based `[Key(0..N)]`)

> `[Xác minh OG]` Toàn bộ `[Key(0..N)]` đều đã kiểm chứng **1:1** giữa `[KeyAttribute]` trong `dump.cs` (lớp cha trước, lớp con sau) và `WriteFixedArrayHeaderUnsafe` của `MessagePack_Formatters_<T>Formatter__Serialize` trong `exportAOJP.c` (**`66/66` PASS, `0` sai lệch**).
> Lưu ý: Trong `AOPrivateServer` và `Project AO`, luôn serialize theo **mảng 0-based** `[MessagePackObject]` + `[Key(0..N)]` (không dùng string key).

### 4.1 Room, Presence & Sync (`8` DTO)

#### `RpcFinishJoinRoom` — `array[1]` (kế thừa: `RpcFinishJoinRoom`; `exportAOJP.c:2263543`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `key` | `int` | `RpcFinishJoinRoom` |

#### `RpcInformationMessage` — `array[1]` (kế thừa: `RpcInformationMessage`; `exportAOJP.c:2264289`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `msg` | `string` | `RpcInformationMessage` |

#### `RpcJoinRoom` — `array[2]` (kế thừa: `RpcJoinRoom`; `exportAOJP.c:2264436`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `key` | `int` | `RpcJoinRoom` |
| `1` | `obj` | `Dictionary<string, object>` | `RpcJoinRoom` |

#### `RpcLeaveRoom` — `array[1]` (kế thừa: `RpcLeaveRoom`; `exportAOJP.c:2264597`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `playerId` | `int` | `RpcLeaveRoom` |

#### `RpcLiving` — `array[1]` (kế thừa: `RpcLiving`; `exportAOJP.c:2264701`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `userId` | `int` | `RpcLiving` |

#### `RpcMyProfile` — `array[8]` (kế thừa: `RpcMyProfile`; `exportAOJP.c:2264805`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcMyProfile` |
| `1` | `targetCharaID` | `int` | `RpcMyProfile` |
| `2` | `isNull` | `bool` | `RpcMyProfile` |
| `3` | `equ` | `string` | `RpcMyProfile` |
| `4` | `cd_equ` | `string` | `RpcMyProfile` |
| `5` | `cd_v` | `int[]` | `RpcMyProfile` |
| `6` | `equInvList` | `string[]` | `RpcMyProfile` |
| `7` | `cd_equInvList` | `string[]` | `RpcMyProfile` |

#### `RpcRoomData` — `array[1]` (kế thừa: `RpcRoomData`; `exportAOJP.c:2266710`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `obj` | `Dictionary<string, object>` | `RpcRoomData` |

#### `RpcRoomIndex` — `array[1]` (kế thừa: `RpcRoomIndex`; `exportAOJP.c:2266848`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `playerId` | `int` | `RpcRoomIndex` |

### 4.2 Field Chara, Time & Weather (`10` DTO)

#### `RpcCharaAnimation` — `array[17]` (kế thừa: `RpcCharaAnimation`; `exportAOJP.c:2665710`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `playerID` | `int` | `RpcCharaAnimation` |
| `1` | `isSP_PickUp` | `bool` | `RpcCharaAnimation` |
| `2` | `isSP_Boring` | `bool` | `RpcCharaAnimation` |
| `3` | `isSP_Bomb` | `bool` | `RpcCharaAnimation` |
| `4` | `isSP_Surprise` | `bool` | `RpcCharaAnimation` |
| `5` | `isAlchemy` | `bool` | `RpcCharaAnimation` |
| `6` | `motionStep` | `int` | `RpcCharaAnimation` |
| `7` | `pickUpKind` | `int` | `RpcCharaAnimation` |
| `8` | `pickUpLook` | `int` | `RpcCharaAnimation` |
| `9` | `bombKind` | `int` | `RpcCharaAnimation` |
| `10` | `targetX` | `float` | `RpcCharaAnimation` |
| `11` | `targetY` | `float` | `RpcCharaAnimation` |
| `12` | `targetZ` | `float` | `RpcCharaAnimation` |
| `13` | `bombScale` | `float` | `RpcCharaAnimation` |
| `14` | `isClimb` | `bool` | `RpcCharaAnimation` |
| `15` | `isCarriage` | `bool` | `RpcCharaAnimation` |
| `16` | `isWind` | `bool` | `RpcCharaAnimation` |

#### `RpcCharaData` — `array[2]` (kế thừa: `RpcCharaData`; `exportAOJP.c:2665957`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `key` | `int` | `RpcCharaData` |
| `1` | `obj` | `Dictionary<string, object>` | `RpcCharaData` |

#### `RpcCharaItemUse` — `array[6]` (kế thừa: `RpcCharaItemUse`; `exportAOJP.c:2666225`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcCharaItemUse` |
| `1` | `healHpRate` | `float[]` | `RpcCharaItemUse` |
| `2` | `healState` | `int[]` | `RpcCharaItemUse` |
| `3` | `useType` | `int` | `RpcCharaItemUse` |
| `4` | `range` | `int` | `RpcCharaItemUse` |
| `5` | `others` | `bool` | `RpcCharaItemUse` |

#### `RpcCharaWarpFlag` — `array[2]` (kế thừa: `RpcCharaWarpFlag`; `exportAOJP.c:2666432`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcCharaWarpFlag` |
| `1` | `flag` | `bool` | `RpcCharaWarpFlag` |

#### `RpcCharaWarpSwitch` — `array[2]` (kế thừa: `RpcCharaWarpSwitch`; `exportAOJP.c:2666548`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcCharaWarpSwitch` |
| `1` | `sw` | `bool` | `RpcCharaWarpSwitch` |

#### `RpcDayTime` — `array[1]` (kế thừa: `RpcDayTime`; `exportAOJP.c:2667054`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `daytime` | `float` | `RpcDayTime` |

#### `RpcNotCharaExist` — `array[2]` (kế thừa: `RpcNotCharaExist`; `exportAOJP.c:2265107`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `userId` | `int` | `RpcNotCharaExist` |
| `1` | `time` | `float` | `RpcNotCharaExist` |

#### `RpcRainTime` — `array[1]` (kế thừa: `RpcRainTime`; `exportAOJP.c:2266042`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `raintime` | `float` | `RpcRainTime` |

#### `RpcTime` — `array[1]` (kế thừa: `RpcTime`; `exportAOJP.c:2266943`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `time` | `float` | `RpcTime` |

#### `RpcZoneChange` — `array[2]` (kế thừa: `RpcZoneChange`; `exportAOJP.c:2267142`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `index` | `int` | `RpcZoneChange` |
| `1` | `zoneID` | `int` | `RpcZoneChange` |

### 4.3 Field Enemy, Gimmick & Effect (`11` DTO)

#### `RpcCreateCharaEffect` — `array[4]` (kế thừa: `RpcCreateCharaEffect`; `exportAOJP.c:2666840`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcCreateCharaEffect` |
| `1` | `effectId` | `int` | `RpcCreateCharaEffect` |
| `2` | `localOffset` | `Vector3` | `RpcCreateCharaEffect` |
| `3` | `soundId` | `int` | `RpcCreateCharaEffect` |

#### `RpcEffectData` — `array[2]` (kế thừa: `RpcEffectData`; `exportAOJP.c:2667765`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `key` | `int` | `RpcEffectData` |
| `1` | `obj` | `Dictionary<string, object>` | `RpcEffectData` |

#### `RpcEnemyCheck` — `array[2]` (kế thừa: `RpcEnemyCheck`; `exportAOJP.c:2667917`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaId` | `int` | `RpcEnemyCheck` |
| `1` | `enemyId` | `long` | `RpcEnemyCheck` |

#### `RpcEnemyData` — `array[2]` (kế thừa: `RpcEnemyData`; `exportAOJP.c:2668032`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `key` | `long` | `RpcEnemyData` |
| `1` | `obj` | `Dictionary<string, object>` | `RpcEnemyData` |

#### `RpcGimmickData` — `array[2]` (kế thừa: `RpcGimmickData`; `exportAOJP.c:2263638`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `key` | `long` | `RpcGimmickData` |
| `1` | `obj` | `Dictionary<string, object>` | `RpcGimmickData` |

#### `RpcGimmickExec` — `array[3]` (kế thừa: `RpcGimmickExec`; `exportAOJP.c:2263801`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcGimmickExec` |
| `1` | `gimmickID` | `long` | `RpcGimmickExec` |
| `2` | `obj` | `Dictionary<string, object>` | `RpcGimmickExec` |

#### `RpcGimmickReserveListAdd` — `array[3]` (kế thừa: `RpcGimmickReserveListAdd`; `exportAOJP.c:2263983`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcGimmickReserveListAdd` |
| `1` | `gimmickID` | `long` | `RpcGimmickReserveListAdd` |
| `2` | `obj` | `Dictionary<string, object>` | `RpcGimmickReserveListAdd` |

#### `RpcGimmickReserveListRemove` — `array[2]` (kế thừa: `RpcGimmickReserveListRemove`; `exportAOJP.c:2264174`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcGimmickReserveListRemove` |
| `1` | `gimmickID` | `long` | `RpcGimmickReserveListRemove` |

#### `RpcPerfectEffectData` — `array[3]` (kế thừa: `RpcPerfectEffectData`; `exportAOJP.c:2265410`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `key` | `int` | `RpcPerfectEffectData` |
| `1` | `playerId` | `int` | `RpcPerfectEffectData` |
| `2` | `obj` | `Dictionary<string, object>` | `RpcPerfectEffectData` |

#### `RpcPerfectGimmickData` — `array[3]` (kế thừa: `RpcPerfectGimmickData`; `exportAOJP.c:2265591`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `key` | `long` | `RpcPerfectGimmickData` |
| `1` | `playerId` | `int` | `RpcPerfectGimmickData` |
| `2` | `obj` | `Dictionary<string, object>` | `RpcPerfectGimmickData` |

#### `RpcRemoveCharaEffect` — `array[3]` (kế thừa: `RpcRemoveCharaEffect`; `exportAOJP.c:2266146`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcRemoveCharaEffect` |
| `1` | `effectId` | `int` | `RpcRemoveCharaEffect` |
| `2` | `soundId` | `int` | `RpcRemoveCharaEffect` |

### 4.4 Co-op ATB Battle (`16` DTO)

#### `RpcBattleContinue` — `array[3]` (kế thừa: `RpcBattleContinue`; `exportAOJP.c:2663852`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcBattleContinue` |
| `1` | `flag` | `bool` | `RpcBattleContinue` |
| `2` | `df` | `int` | `RpcBattleContinue` |

#### `RpcBattleContinueJoin` — `array[1]` (kế thừa: `RpcBattleContinueJoin`; `exportAOJP.c:2663995`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcBattleContinueJoin` |

#### `RpcBattleData` — `array[2]` (kế thừa: `RpcBattleData`; `exportAOJP.c:2664099`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `key` | `int` | `RpcBattleData` |
| `1` | `obj` | `Dictionary<string, object>` | `RpcBattleData` |

#### `RpcBattleEncount` — `array[2]` (kế thừa: `RpcBattleEncount`; `exportAOJP.c:2664255`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcBattleEncount` |
| `1` | `enemyID` | `long` | `RpcBattleEncount` |

#### `RpcBattleEscapeRemove` — `array[2]` (kế thừa: `RpcBattleEscapeRemove`; `exportAOJP.c:2664374`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcBattleEscapeRemove` |
| `1` | `uniqueID` | `int` | `RpcBattleEscapeRemove` |

#### `RpcBattleInterruptItem` — `array[3]` (kế thừa: `RpcBattleInterruptItem`; `exportAOJP.c:2664593`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcBattleInterruptItem` |
| `1` | `itemListID` | `int` | `RpcBattleInterruptItem` |
| `2` | `df` | `int` | `RpcBattleInterruptItem` |

#### `RpcBattleInterruptItemCancel` — `array[1]` (kế thừa: `RpcBattleInterruptItemCancel`; `exportAOJP.c:2664485`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcBattleInterruptItemCancel` |

#### `RpcBattleInterruptSkill` — `array[3]` (kế thừa: `RpcBattleInterruptSkill`; `exportAOJP.c:2664847`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcBattleInterruptSkill` |
| `1` | `memberID` | `int` | `RpcBattleInterruptSkill` |
| `2` | `skillListNo` | `int` | `RpcBattleInterruptSkill` |

#### `RpcBattleInterruptSkillCancel` — `array[2]` (kế thừa: `RpcBattleInterruptSkillCancel`; `exportAOJP.c:2664730`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcBattleInterruptSkillCancel` |
| `1` | `memberID` | `int` | `RpcBattleInterruptSkillCancel` |

#### `RpcBattleJoin` — `array[2]` (kế thừa: `RpcBattleJoin`; `exportAOJP.c:2664981`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcBattleJoin` |
| `1` | `battleID` | `int` | `RpcBattleJoin` |

#### `RpcBattleStartSkill` — `array[2]` (kế thừa: `RpcBattleStartSkill`; `exportAOJP.c:2665088`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `index` | `int` | `RpcBattleStartSkill` |
| `1` | `skillID` | `int` | `RpcBattleStartSkill` |

#### `RpcBattleStrategy` — `array[4]` (kế thừa: `RpcBattleStrategy`; `exportAOJP.c:2665195`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `battleID` | `int` | `RpcBattleStrategy` |
| `1` | `charaID` | `int` | `RpcBattleStrategy` |
| `2` | `strategy` | `int` | `RpcBattleStrategy` |
| `3` | `isReset` | `bool` | `RpcBattleStrategy` |

#### `RpcBattleTurn` — `array[3]` (kế thừa: `RpcBattleTurn`; `exportAOJP.c:2665452`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `battleID` | `int` | `RpcBattleTurn` |
| `1` | `charaID` | `int` | `RpcBattleTurn` |
| `2` | `turn` | `int` | `RpcBattleTurn` |

#### `RpcBattleTurnCountUpdate` — `array[2]` (kế thừa: `RpcBattleTurnCountUpdate`; `exportAOJP.c:2665336`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcBattleTurnCountUpdate` |
| `1` | `count` | `int` | `RpcBattleTurnCountUpdate` |

#### `RpcBattleUseItem` — `array[2]` (kế thừa: `RpcBattleUseItem`; `exportAOJP.c:2665595`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcBattleUseItem` |
| `1` | `itemID` | `long` | `RpcBattleUseItem` |

#### `RpcUpdateAbnormalState` — `array[1]` (kế thừa: `RpcUpdateAbnormalState`; `exportAOJP.c:2267038`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcUpdateAbnormalState` |

### 4.5 Co-op Dungeon (`6` DTO)

#### `RpcCharaDungeonReady` — `array[2]` (kế thừa: `RpcCharaDungeonReady`; `exportAOJP.c:2666109`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcCharaDungeonReady` |
| `1` | `ready` | `bool` | `RpcCharaDungeonReady` |

#### `RpcDungeon` — `array[7]` (kế thừa: `RpcDungeon`; `exportAOJP.c:2667601`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcDungeon` |
| `1` | `dungeonID` | `int` | `RpcDungeon` |
| `2` | `dungeonFloor` | `int` | `RpcDungeon` |
| `3` | `fieldDungeon` | `bool` | `RpcDungeon` |
| `4` | `areaId` | `int` | `RpcDungeon` |
| `5` | `stageId` | `int` | `RpcDungeon` |
| `6` | `spawnId` | `int` | `RpcDungeon` |

#### `RpcDungeonCoroutine` — `array[4]` (kế thừa: `RpcDungeonCoroutine`; `exportAOJP.c:2667149`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `kind` | `int` | `RpcDungeonCoroutine` |
| `1` | `charaId` | `int` | `RpcDungeonCoroutine` |
| `2` | `dungeonId` | `int` | `RpcDungeonCoroutine` |
| `3` | `floorId` | `int` | `RpcDungeonCoroutine` |

#### `RpcDungeonData` — `array[2]` (kế thừa: `RpcDungeonData`; `exportAOJP.c:2667299`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `key` | `int` | `RpcDungeonData` |
| `1` | `obj` | `Dictionary<string, object>` | `RpcDungeonData` |

#### `RpcDungeonExit` — `array[4]` (kế thừa: `RpcDungeonExit`; `exportAOJP.c:2667460`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaID` | `int` | `RpcDungeonExit` |
| `1` | `dungeonID` | `int` | `RpcDungeonExit` |
| `2` | `dungeonFloor` | `int` | `RpcDungeonExit` |
| `3` | `stageID` | `int` | `RpcDungeonExit` |

#### `RpcPerfectDungeonData` — `array[3]` (kế thừa: `RpcPerfectDungeonData`; `exportAOJP.c:2265220`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `key` | `int` | `RpcPerfectDungeonData` |
| `1` | `playerId` | `int` | `RpcPerfectDungeonData` |
| `2` | `obj` | `Dictionary<string, object>` | `RpcPerfectDungeonData` |

### 4.6 Co-op Field Alchemy (`2` DTO)

#### `RpcAlchemyData` — `array[2]` (kế thừa: `RpcAlchemyData`; `exportAOJP.c:2663566`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `key` | `int` | `RpcAlchemyData` |
| `1` | `obj` | `Dictionary<string, object>` | `RpcAlchemyData` |

#### `RpcAlchemyMaterialSelectStart` — `array[3]` (kế thừa: `RpcAlchemyMaterialSelectStart`; `exportAOJP.c:2663718`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `key` | `int` | `RpcAlchemyMaterialSelectStart` |
| `1` | `index` | `int` | `RpcAlchemyMaterialSelectStart` |
| `2` | `charaID` | `int` | `RpcAlchemyMaterialSelectStart` |

### 4.7 Co-op Quest & ExqRoom (`12` DTO)

#### `RpcExqCancelOrderData` — `array[1]` (kế thừa: `RpcExqCancelOrderData`; `exportAOJP.c:2262759`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `questDF` | `int` | `RpcExqCancelOrderData` |

#### `RpcExqContinue` — `array[3]` (kế thừa: `RpcExqContinue`; `exportAOJP.c:2262854`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaDF` | `int` | `RpcExqContinue` |
| `1` | `isRoomHost` | `bool` | `RpcExqContinue` |
| `2` | `df` | `int` | `RpcExqContinue` |

#### `RpcExqQuestClear` — `array[1]` (kế thừa: `RpcExqQuestClear`; `exportAOJP.c:2262988`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `keyCharaMatchCount` | `int` | `RpcExqQuestClear` |

#### `RpcExqReturnRoom` — `array[1]` (kế thừa: `RpcExqReturnRoom`; `exportAOJP.c:2263092`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `roomName` | `string` | `RpcExqReturnRoom` |

#### `RpcExqRoomInfo` — `array[8]` (kế thừa: `RpcExqRoomInfo`; `exportAOJP.c:2263239`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `userId` | `long` | `RpcExqRoomInfo` |
| `1` | `roomPlan` | `int` | `RpcExqRoomInfo` |
| `2` | `roomMemNum` | `int` | `RpcExqRoomInfo` |
| `3` | `roomComment` | `string` | `RpcExqRoomInfo` |
| `4` | `transferOwnerId` | `long` | `RpcExqRoomInfo` |
| `5` | `isReady` | `bool` | `RpcExqRoomInfo` |
| `6` | `questId` | `int` | `RpcExqRoomInfo` |
| `7` | `forceKickUserId` | `long` | `RpcExqRoomInfo` |

#### `RpcExqWithdrawalJoin` — `array[2]` (kế thừa: `RpcExqWithdrawalJoin`; `exportAOJP.c:2263436`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `charaDF` | `int` | `RpcExqWithdrawalJoin` |
| `1` | `isRoomHost` | `bool` | `RpcExqWithdrawalJoin` |

#### `RpcQuestData` — `array[2]` (kế thừa: `RpcQuestData`; `exportAOJP.c:2265774`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `key` | `int` | `RpcQuestData` |
| `1` | `obj` | `Dictionary<string, object>` | `RpcQuestData` |

#### `RpcQuestOrder` — `array[2]` (kế thừa: `RpcQuestOrder`; `exportAOJP.c:2265935`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `df` | `int` | `RpcQuestOrder` |
| `1` | `charaID` | `int` | `RpcQuestOrder` |

#### `RpcRequestDungeonData` — `array[2]` (kế thừa: `RpcRequestDungeonData`; `exportAOJP.c:2266280`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `key` | `int` | `RpcRequestDungeonData` |
| `1` | `playerId` | `int` | `RpcRequestDungeonData` |

#### `RpcRequestEffectData` — `array[2]` (kế thừa: `RpcRequestEffectData`; `exportAOJP.c:2266387`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `key` | `int` | `RpcRequestEffectData` |
| `1` | `playerId` | `int` | `RpcRequestEffectData` |

#### `RpcRequestGimmickData` — `array[2]` (kế thừa: `RpcRequestGimmickData`; `exportAOJP.c:2266503`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `key` | `long` | `RpcRequestGimmickData` |
| `1` | `playerId` | `int` | `RpcRequestGimmickData` |

#### `RpcRequestProfile` — `array[1]` (kế thừa: `RpcRequestProfile`; `exportAOJP.c:2266615`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `requesterCharaID` | `int` | `RpcRequestProfile` |

### 4.8 Realtime Chat (`1` DTO)

#### `RpcChatData` — `array[5]` (kế thừa: `RpcChatData`; `exportAOJP.c:2666655`)

| Key | Tên trường | Kiểu C# | Lớp sở hữu |
|---:|---|---|---|
| `0` | `playerId` | `int` | `RpcChatData` |
| `1` | `type` | `int` | `RpcChatData` |
| `2` | `text` | `string` | `RpcChatData` |
| `3` | `situation` | `int` | `RpcChatData` |
| `4` | `userId` | `long` | `RpcChatData` |

---

## 5. Đặc tả `22` lớp trạng thái Client `MultiPlay_*`

> `[Xác minh OG]` Các lớp này **không có** `MessagePack Formatter` riêng (chúng là container trạng thái RAM trên Unity client, đọc/ghi bởi `PhotonView_MultiPlay` & `SyncData_MultiPlay` thông qua các gói `Rpc*` ở mục 4).

### `MultiPlay_AlchemyData` (kế thừa: `PhotonView_SyncData` → `MultiPlay_AlchemyData`)

| Tên trường | Kiểu C# | Access | Offset ARM64 |
|---|---|---|---|
| `MaterialList` | `Dictionary<int, MultiPlay_AlchemyMaterialData>` | `public` | `0x40` |
| `ResultList` | `Dictionary<int, MultiPlay_AlchemyResultData>` | `public` | `0x48` |
| `m_charaData` | `MultiPlay_CharaData` | `private` | `0x50` |

### `MultiPlay_AlchemyMaterialData` (kế thừa: `PhotonView_SyncData` → `MultiPlay_AlchemyMaterialData`)

| Tên trường | Kiểu C# | Access | Offset ARM64 |
|---|---|---|---|
| `m_charaData` | `MultiPlay_CharaData` | `private` | `0x40` |

### `MultiPlay_AlchemyResultData` (kế thừa: `PhotonView_SyncData` → `MultiPlay_AlchemyResultData`)
- *(Không có instance field riêng — kế thừa hoàn toàn từ lớp cha hoặc giữ method logic)*

### `MultiPlay_BattleCharaData` (kế thừa: `PhotonView_SyncData` → `MultiPlay_BattleCharaData`)

| Tên trường | Kiểu C# | Access | Offset ARM64 |
|---|---|---|---|
| `StealEtherList` | `Dictionary<int, APIBattleFinish.Request.UseSkill>` | `public` | `0x40` |
| `killEnemyList` | `List<int>` | `public` | `0x48` |
| `useItemList` | `List<long>` | `public` | `0x50` |
| `RckList` | `Dictionary<long, MultiPlay_InventoryInfo>` | `public` | `0x58` |
| `m_charaData` | `MultiPlay_CharaData` | `private` | `0x60` |

### `MultiPlay_BattleData` (kế thừa: `PhotonView_SyncData` → `MultiPlay_BattleData`)

| Tên trường | Kiểu C# | Access | Offset ARM64 |
|---|---|---|---|
| `IsCreatePopup` | `bool` | `public` | `0x40` |
| `InterruptSkillList` | `Dictionary<int, MultiPlay_BattleData.InterruptSkill>` | `public` | `0x48` |
| `InterruptItemList` | `Dictionary<int, MultiPlay_BattleData.InterruptItem>` | `public` | `0x50` |
| `m_ActionTurnList` | `List<MultiPlay_BattleData.MultiPlay_BattleActionTurnData>` | `private` | `0x58` |
| `m_ActionTurnData` | `MultiPlay_BattleData.MultiPlay_BattleActionTurnData` | `private` | `0x60` |
| `IsAdventBattle` | `bool` | `public` | `0x70` |
| `IsAdventBattleStop` | `bool` | `public` | `0x71` |
| `IsAdventBattleGiveup` | `bool` | `public` | `0x72` |
| `AdventRankingID` | `int` | `public` | `0x74` |
| `AdventEnemyDF` | `int` | `public` | `0x78` |
| `AdventSelectMemberList` | `List<int>` | `public` | `0x80` |
| `StartSkillList` | `List<int>` | `public` | `0x88` |
| `AdventBattleScoreList` | `Dictionary<int, int>` | `public` | `0x90` |
| `m_abLoader` | `AssetLoader` | `private` | `0x98` |
| `m_isTargetAbnormalStateFlag` | `bool` | `public` | `0xA0` |
| `m_isRecoverUpFlag` | `bool` | `public` | `0xA1` |
| `m_isAttackItemFlag` | `bool` | `public` | `0xA2` |
| `m_isRecoverItemFlag` | `bool` | `public` | `0xA3` |
| `m_isLevelAttackFlag` | `bool` | `public` | `0xA4` |
| `m_isLevelItemAttackFlag` | `bool` | `public` | `0xA5` |
| `m_isLevelDamagedFlag` | `bool` | `public` | `0xA6` |
| `m_isDesignUpFlag` | `bool` | `public` | `0xA7` |
| `m_isTurnPhysicalAttackUpFlag` | `bool` | `public` | `0xA8` |
| `m_isTurnMagicAttackUpFlag` | `bool` | `public` | `0xA9` |
| `m_isChainSkillFlag` | `bool` | `public` | `0xAA` |
| `m_isSkillFlag` | `bool` | `public` | `0xAB` |
| `m_startResponse` | `BattleStart` | `public` | `0xB0` |
| `m_joinResponse` | `BattleJoin` | `public` | `0xB8` |
| `m_startCommon` | `ResponseDataCommon` | `public` | `0xC0` |
| `CharaList` | `Dictionary<int, MultiPlay_BattleCharaData>` | `public` | `0xC8` |
| `MemberList` | `Dictionary<int, MultiPlay_BattleMemberData>` | `public` | `0xD0` |
| `EnemyMemberList` | `Dictionary<int, MultiPlay_EnemyMemberData>` | `public` | `0xD8` |
| `SmokeEffect` | `GameObject` | `public` | `0xE0` |
| `SoundEffect` | `Sound_Loop` | `public` | `0xE8` |

### `MultiPlay_BattleMemberData` (kế thừa: `PhotonView_SyncData` → `MultiPlay_BattleMemberData`)

| Tên trường | Kiểu C# | Access | Offset ARM64 |
|---|---|---|---|
| `StateList` | `List<AbnormalState>` | `public` | `0x40` |
| `m_HitPos` | `Vector3` | `private` | `0x48` |
| `IsInit` | `bool` | `public` | `0x54` |
| `BattleObject` | `GameObject` | `public` | `0x58` |

### `MultiPlay_CharaData` (kế thừa: `PhotonView_SyncData` → `MultiPlay_CharaData`)

| Tên trường | Kiểu C# | Access | Offset ARM64 |
|---|---|---|---|
| `IsUpdateInfoUI` | `bool` | `public` | `0x40` |
| `MemberList` | `Dictionary<int, MultiPlay_CharaMemberData>` | `public` | `0x48` |
| `IsDungeonReady` | `bool` | `public` | `0x50` |
| `IsDungeonError` | `bool` | `public` | `0x51` |
| `DungeonReadyProgress` | `float` | `public` | `0x54` |
| `IsAccess` | `bool[]` | `public` | `0x58` |
| `WarpFlag` | `bool` | `public` | `0x60` |
| `Send_WarpFlag` | `bool` | `public` | `0x61` |
| `WarpSwitch` | `bool` | `public` | `0x62` |
| `IsStop` | `bool` | `public` | `0x63` |
| `TryJoinBattle` | `MultiPlay_BattleData` | `public` | `0x68` |
| `TryJoinBattleIdLog` | `int` | `public` | `0x70` |
| `CharaMA` | `Game_Chara_MA_MultiPlay` | `public` | `0x78` |
| `InvisibleTime` | `float` | `public` | `0x80` |

### `MultiPlay_CharaMemberData` (kế thừa: `PhotonView_SyncData` → `MultiPlay_CharaMemberData`)

| Tên trường | Kiểu C# | Access | Offset ARM64 |
|---|---|---|---|
| `EquipData` | `EquipData` | `public` | `0x40` |
| `UpdateAbnormalState` | `bool` | `public` | `0x48` |
| `m_ActiveSkillList` | `List<ActiveSkill>` | `private` | `0x50` |
| `m_BlazeArtsSkillList` | `List<ActiveSkill>` | `private` | `0x58` |
| `m_PassiveSkillList` | `List<ActiveSkill>` | `private` | `0x60` |
| `IsUpdateEquipment` | `bool` | `public` | `0x68` |
| `PartyCharaData` | `PartyCharaData` | `public` | `0x70` |
| `BattleCharaData` | `BattleCharaData` | `public` | `0x78` |

### `MultiPlay_ChatData` (kế thừa: `MultiPlay_ChatData`)

| Tên trường | Kiểu C# | Access | Offset ARM64 |
|---|---|---|---|
| `PlayerID` | `int` | `public` | `0x10` |
| `UserID` | `long` | `public` | `0x18` |
| `Type` | `int` | `public` | `0x20` |
| `Text` | `string` | `public` | `0x28` |
| `Situation` | `int` | `public` | `0x30` |

### `MultiPlay_DungeonData` (kế thừa: `PhotonView_SyncData` → `MultiPlay_DungeonData`)

| Tên trường | Kiểu C# | Access | Offset ARM64 |
|---|---|---|---|
| `<Info>k__BackingField` | `DungeonInfo` | `private` | `0x40` |

### `MultiPlay_EnemyData` (kế thừa: `PhotonView_SyncData` → `MultiPlay_EnemyData`)

| Tên trường | Kiểu C# | Access | Offset ARM64 |
|---|---|---|---|
| `IsStop` | `bool` | `public` | `0x40` |
| `IsCheckedRandom` | `bool` | `public` | `0x41` |
| `IsAIStop` | `bool` | `public` | `0x42` |
| `IsUpdateNameInfo` | `bool` | `public` | `0x43` |
| `BattleDataTemp` | `MultiPlay_BattleData` | `private` | `0x48` |
| `SearchBattleData` | `bool` | `private` | `0x50` |
| `State` | `int` | `public` | `0x54` |
| `EnemyMA` | `Game_Enemy_MA_MultiPlay` | `public` | `0x58` |
| `EnemyInfo` | `EnemyInfo` | `public` | `0x60` |
| `TargetPlayerID` | `int` | `public` | `0x68` |
| `EnemyMemberList` | `List<MultiPlay_EnemyData.EnemyMemberData>` | `public` | `0x70` |

### `MultiPlay_EnemyMemberData` (kế thừa: `PhotonView_SyncData` → `MultiPlay_EnemyMemberData`)

| Tên trường | Kiểu C# | Access | Offset ARM64 |
|---|---|---|---|
| `m_ActiveSkillList` | `List<ActiveSkill>` | `private` | `0x40` |
| `m_PassiveSkillList` | `List<ActiveSkill>` | `private` | `0x48` |
| `BattleCharaData` | `BattleCharaData` | `public` | `0x50` |

### `MultiPlay_FieldEffectData` (kế thừa: `PhotonView_SyncData` → `MultiPlay_FieldEffectData`)

| Tên trường | Kiểu C# | Access | Offset ARM64 |
|---|---|---|---|
| `IsCreated` | `bool` | `public` | `0x40` |
| `IsDestroyed` | `bool` | `public` | `0x41` |
| `DestroyTime` | `float` | `private` | `0x44` |
| `RemoveOKSec` | `float` | `private` | `0x0` |
| `Obj` | `GameObject` | `public` | `0x48` |

### `MultiPlay_GimmickData` (kế thừa: `PhotonView_SyncData` → `MultiPlay_GimmickData`)

| Tên trường | Kiểu C# | Access | Offset ARM64 |
|---|---|---|---|
| `IsCreated` | `bool` | `public` | `0x40` |
| `IsPerform` | `bool` | `public` | `0x41` |
| `ExecWaitTime` | `float` | `public` | `0x44` |
| `ExecWaitTimeMax` | `float` | `private` | `0x0` |
| `Spawner` | `Game_Spawner_Prefab` | `public` | `0x48` |
| `Gimmick` | `Game_Gimmick_Base` | `public` | `0x50` |

### `MultiPlay_IDTable` (kế thừa: `PhotonView_SyncData` → `MultiPlay_IDTable`)
- *(Không có instance field riêng — kế thừa hoàn toàn từ lớp cha hoặc giữ method logic)*

### `MultiPlay_InventoryInfo` (kế thừa: `PhotonView_SyncData` → `MultiPlay_InventoryInfo`)
- *(Không có instance field riêng — kế thừa hoàn toàn từ lớp cha hoặc giữ method logic)*

### `MultiPlay_Manager` (kế thừa: `Menu_Base` → `Game_Manager` → `MultiPlay_Manager`)
- *(Không có instance field riêng — kế thừa hoàn toàn từ lớp cha hoặc giữ method logic)*

### `MultiPlay_QuestCharaData` (kế thừa: `PhotonView_SyncData` → `MultiPlay_QuestCharaData`)
- *(Không có instance field riêng — kế thừa hoàn toàn từ lớp cha hoặc giữ method logic)*

### `MultiPlay_QuestData` (kế thừa: `PhotonView_SyncData` → `MultiPlay_QuestData`)

| Tên trường | Kiểu C# | Access | Offset ARM64 |
|---|---|---|---|
| `CharaList` | `Dictionary<int, MultiPlay_QuestCharaData>` | `public` | `0x40` |
| `QuestDetail` | `QuestDetail` | `public` | `0x48` |

### `MultiPlay_RckData` (kế thừa: `PhotonView_SyncData` → `MultiPlay_RckData`)
- *(Không có instance field riêng — kế thừa hoàn toàn từ lớp cha hoặc giữ method logic)*

### `MultiPlay_RoomData` (kế thừa: `PhotonView_SyncData` → `MultiPlay_RoomData`)
- *(Không có instance field riêng — kế thừa hoàn toàn từ lớp cha hoặc giữ method logic)*

### `MultiPlay_SpawnerData` (kế thừa: `MultiPlay_SpawnerData`)

| Tên trường | Kiểu C# | Access | Offset ARM64 |
|---|---|---|---|
| `Index` | `int` | `public` | `0x10` |
| `SpawnerData` | `SpawnerData` | `public` | `0x18` |

