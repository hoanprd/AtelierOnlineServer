# PROJECT AOPRIVATESERVER RULES & GUIDELINES

Áp dụng cho toàn bộ Agent chính và Subagent khi làm việc trong workspace `E:\PostGitHub\AOPrivateServer` (kế thừa và bổ sung cho Global Agent Rules).

---

## 1. Đồng bộ Ngữ cảnh Riêng của `AOPrivateServer`
Trước khi phân tích, thêm API, sửa protocol hay chỉnh sửa dữ liệu gameplay:
1. Đọc kỹ [HANDOFF.md](file:///e:/PostGitHub/AOPrivateServer/HANDOFF.md) để nắm trạng thái mới nhất của server `.NET 9`, script Frida hook, cấu hình MuMu Player 12 và các cạm bẫy kỹ thuật đã xử lý (MessagePack 0-based, kế thừa lớp cha-con, các trường bắt buộc non-null).
2. Kiểm tra các file báo cáo phiên gần nhất (nếu có) để tránh lặp lại lỗi đã fix hoặc làm sai lệch kiến trúc đã chốt.

---

## 2. Nguồn Tư liệu Bắt buộc Đối chiếu (Đa nguồn — Chuẩn OG 100%)
Để đảm bảo **Private Server vận hành đúng chuẩn game Atelier Online (JP v3.15.3) theo lối chơi gốc (OG)**, mọi tác vụ phát triển tính năng, thêm endpoint, dựng dữ liệu người chơi/quest/field/battle/alchemy hay sửa lỗi **bắt buộc** phải đối chiếu chéo từ **2 nhóm nguồn** sau:

### Nhóm A — 5 Nguồn Dữ liệu & RE Gốc của AO (`v3.15.3`)
1. **Workspace hiện tại (`E:\PostGitHub\AOPrivateServer`)**:
   - Code server (`src\AOPrivateServer\`), hook (`hooks\ao_frida_hook.js`), và đặc biệt **`tools\dump_arm64\`** (`dump.cs`, `script.json`, `il2cpp.h`, `stringliteral.json`) trích xuất trực tiếp từ `lib/arm64-v8a/libil2cpp.so`.
2. **Kho Full JP Export từ AssetRipper (`E:\PostGitHub\LastestAtelierOnlineDataJP\AssetRipperExportFinal`)**:
   - Đối chiếu prefab, scene, script gốc và đặc biệt thư mục `ExportedProject\Assets\Resources\tutorialserverdata\` (chứa các file JSON response mẫu gốc từ server NHN như `PartyInfo.json`, `PartyInv.json`, `AlchemyInfo.json`, `GachaInfo.json`, ...).
3. **Kho Lastest JP (AssetStudio + Raw APK + Phone Cache)**:
   - `E:\PostGitHub\LastestAtelierOnlineDataJP\jp.nhnpa.SJAO\files\Caches` (`3,946` file cache thật), `AOFullJPData`, `AssetStudioExport`, và APK gốc `E:\ProjectAO\ProjectAOJP\APK\ｱﾄﾘｴｵﾝﾗｲﾝ2_3.15.3.apk`.
4. **Repo Data Unpack (`E:\PostGitHub\atelier_online_data_unpack`)**:
   - MasterData JSON (`38` bảng), ADV scripts (`1,496` file), SpawnList (`73` file), Voice, BGM, ảnh gốc để lấy đúng ID vật phẩm, trang bị, nhân vật, quest, thoại cốt truyện, chỉ số và bảng rơi đồ chuẩn OG.
5. **Ghidra RE / Logic Dump (`E:\ProjectAO\GhỉraExport\exportAOJP.c`, `dump.txt`, `part_*.txt`)**:
   - Nguồn chân lý cao nhất cho logic client IL2CPP `v3.15.3`: kiểm tra `*Formatter__Serialize` / `*Formatter__Deserialize` (thứ tự `[Key(0..n)]`, kế thừa lớp cha-con), luồng gọi API, enum và công thức xử lý.

### Nhóm B — Lịch sử Khui dọc Source Tự Build & Thảo luận Thiết kế (Bắt buộc tham khảo)
Không chỉ dựa vào data nguồn thô, Agent **phải tham khảo thêm** các repo và lịch sử phiên làm việc trước đó của hệ sinh thái AO để hiểu rõ quá trình khui dọc source tự build, các cơ chế gameplay gốc đã được giải mã và những sai lệch/cạm bẫy từng gặp:
6. **Repo Backup Unity Rebuild (`E:\PostGitHub\AO`)**:
   - Chứa ~469 file `.cs` đã khui dọc và phục dựng logic thật (qua 63 phiên, chốt tới Part 7 Tutorial/Academy/Field). Dùng để tra nhanh state machine, luồng UI/Manager, cách client đọc/xử lý dữ liệu thay vì phải dịch ngược lại từ đầu.
7. **Khung chat `Project AO Main` (ID: `b548421c-7dad-4de4-8dab-f81b9bc4f0a8`)**:
   - **Báo cáo & Artifacts:** `C:\Users\DELL\.gemini\antigravity\brain\b548421c-7dad-4de4-8dab-f81b9bc4f0a8\` (đặc biệt `handoff.md` tổng hợp 63 phiên khui dọc source tự build, các `*_report.md`, `session_summary*.md` và frame đối chiếu bản gốc OG).
   - **Transcript:** `C:\Users\DELL\.gemini\antigravity\brain\b548421c-7dad-4de4-8dab-f81b9bc4f0a8\.system_generated\logs\transcript.jsonl` (tra cứu bằng từ khóa khi cần chi tiết cách giải mã từng cơ chế gameplay gốc: Tutorial, Academy, Field, Combat, Quest, Animation, Cutscene...).
8. **Khung chat `Trợ lý` (ID: `77fc9913-7b90-4a04-a511-8695cb9cf48a`)**:
   - **Báo cáo tóm tắt:** `C:\Users\DELL\.gemini\antigravity\brain\77fc9913-7b90-4a04-a511-8695cb9cf48a\session_summary.md` (ghi nhận quá trình kiểm toán chuyển hướng từ Rebuild Client sang APK Hook + Private Server, trích xuất cache JP `jp.nhnpa.SJAO`, RVA hook ARM64/ARMv7, và PoC vượt Title trên MuMu 12).
   - **Transcript:** `C:\Users\DELL\.gemini\antigravity\brain\77fc9913-7b90-4a04-a511-8695cb9cf48a\.system_generated\logs\transcript.jsonl`.

*(Lưu ý: Với file lớn như `handoff.md` hay `transcript.jsonl`, luôn dùng công cụ tìm kiếm từ khóa trước rồi đọc đúng đoạn liên quan để tiết kiệm context.)*

---

## 3. Nguyên tắc Thực thi Chuẩn Lối chơi Gốc (OG Gameplay Fidelity)
1. **Đúng 100% Schema MessagePack 0-based:** Mọi model trong `Protocol/` phải đối chiếu 1:1 với `dump.cs` và `*Formatter__Serialize`/`Deserialize` trong `exportAOJP.c` (lưu ý thứ tự field lớp cha trước lớp con, các thuộc tính `[IgnoreMember]`, độ dài mảng cố định như `CD_V` dài `9` phần tử, và các collection/string bắt buộc non-null để tránh NRE phía client).
2. **Dữ liệu & Tiến trình Chuẩn OG (Không dùng mock sai lệch):**
   - Mọi vật phẩm, trang bị, nhân vật, công thức giả kim, quest, tutorial, điểm thu thập (`Spot`), quái vật và phần thưởng phải lấy đúng ID và thông số từ MasterData / `atelier_online_data_unpack` / `tutorialserverdata` (ví dụ: đồng phục học viện chuẩn OG là `30020001`/`30020002`, không dùng đồ placeholder `30029999`).
   - Giữ đúng nhịp độ mở khóa tính năng, cốt truyện, quest và cơ chế chiến đấu/giả kim/thu thập theo đúng lối chơi gốc của bản JP `v3.15.3`.
3. **Kiểm chứng & Bàn giao:**
   - Sau khi sửa code server, phải `dotnet build` sạch lỗi/cảnh báo; khi có chỉnh sửa protocol hoặc luồng gameplay, ưu tiên kiểm chứng thực tế trên APK gốc (`jp.nhnpa.SJAO`) qua MuMu Player 12 + Frida hook (nếu môi trường đang chạy) và cập nhật lại `HANDOFF.md` / báo cáo phiên.
