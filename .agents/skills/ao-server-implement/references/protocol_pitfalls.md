# Verified Atelier Online JP v3.15.3 Protocol & Client Pitfalls

Read before editing any DTO, Endpoint, or Starter/Progression state:

1. **`UserInfoData.URL` MUST be `""` (empty string, NOT null):**
   `Menu_Title.<MenuUpdate>m__7` opens the End-of-Service Refund window if `USER.URL != ""` (including `null`!).
2. **`HomeEnterResponse.QST` MUST be `null`:**
   OG uses delta-only `QST` in `home/Enter` (full list comes from `quest2/Summary`). Sending full `QST` in `home/Enter` re-queues `QuestAcheiveManager` on every load.
3. **`PartyMemberData.ROLE` MUST be non-null (`ROLETYPE = 1` for active party):**
   `EquipmentManager.<GetEditableMemberList>m__3` reads `x.ROLE.ROLETYPE` without a null-check. `null` causes an NRE black/empty freeze when opening `着がえ`.
4. **Other mandatory non-null collections:**
   - `HomeGachaBadgeInfo.GI`: non-null empty `Dictionary<string, List<object>>`
   - `HuntStatusData.STS`: non-null empty `List<HuntInfoData>`
   - `PartyMemberData.CD_V` & `CharaDetailExactData.CD_V`: fixed length `9` (`new int[9]`)
   - `BattleStartResponse.INV`: required (`MultiPlay_CharaMemberData.UpdateBattleChara` dereferences `INV`)
5. **Request nullable gotcha (`PartyEquipChooseRequest.CD_V`):**
   Main equip updates send `nil` for `CD_V`; keep `int[]? CD_V` nullable on requests and detect visual-only changes via `req.CD_V is { Length: 9 }`.
6. **Client route casing (`APIBase.GetActionName()`):**
   Client lowercases all path segments except the last token, e.g. `/aoserver/nat/api/home/party/equip/fav/Info`, `/sub/Info`, `/fav/Register`, `/fav/Erase`. Always map lowercase routes alongside any PascalCase variants (`/FavInfo`, etc.).
7. **Inherit + Key Order (`PossessionInfo.CNT` / `RewardInfoExt` / `EquipFavorite`):**
   Always verify base fields vs `[IgnoreMember]` in `exportAOJP.c` (`WealthInfo` has `[0]=DF, [1]=CHG`; `CNT` is `[IgnoreMember]`).
8. **New Game Starter State:**
   - Single hero only (`MMB.Count == 1`) until story quests recruit companions (`3=Sorel`, `4=Anise`, `5=Cresson`).
   - Rookie T-shirt & Shorts is `30029999` (`CATEG=32`, works for both `GEN=1` and `GEN=2`).
   - Manual battle item tray starts with `LIM = 2` and `LIST = []` (empty so tutorial populates it cleanly).
9. **Area 1 / Battle RNG Rules:**
   - `StartBattle`: forced solo (`1` enemy) for `areaId == 99`, `bBoss`, `eSize >= 2`, `3112`, or Lv1 starter `12001`; `1..3` wave otherwise; pre-roll chest tier `DR` in `{0, 1, 3}`.
   - `PickSpot` Area 1: unbuffed low quality `10..34` (`85%` `1★`, `15%` low `2★`), Fairy Powder buffed `40..72`, tool durability decrements `QUA -= 1`.
10. **`ReceivePresents` `PRD` semantics:**
    `PresentManager.CreateReceivedMessage` treats `PRD` entries as *failed* items (reason codes `97`, `113`, `99999`). Return empty `PRD = []` on success.
