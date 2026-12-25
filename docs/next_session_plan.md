# Kế Hoạch Tiếp Theo — Sau Khi Hoàn Tất Localization JP/EN/VI (`L2/C2/H2/P1-A`)

> **Cập nhật lúc:** 2026-12-25  
> **Trạng thái:** **HOÀN TẤT & NGHIỆM THU 2 TẦNG** (`Sandbox Launcher` + `Live MuMu VM #2 Zero-Root` + `SmokeTest PASS=188/188` + `build_release.py --skip-apk` `Cleanliness PASS`).  
> Chi tiết đầy đủ về 9 lỗi đã bắt/vá, bằng chứng ảnh và kiểm toán xem tại §35 [docs/session_report.md](file:///e:/PostGitHub/AOPrivateServer/docs/session_report.md) và [HANDOFF.md](file:///e:/PostGitHub/AOPrivateServer/HANDOFF.md).

---

## Snapshot Artifacts Cuối Đã Xác Minh

- **Nhánh Git:** `Develop`, `HEAD = 3f96abd` (**chưa `git commit` / `git push`** — chờ người dùng yêu cầu).
- **Dev DB baseline (bảo toàn 100%):** `src/AOPrivateServer/bin/Debug/net9.0/data/ao_private.db` (`606,208 B`, `SHA-256 = 317E3C207A6FBC14A9D4F5B705E2AC4C761E173FBF4714E447350D537D157898`).
- **`dist/AOOfflineServer_Win64_v1.0.zip`:** `292,044,175 B` (`278.52 MB`, `489` files, `SHA-256 = E16E0506ED239EE92C25A6375F7FAFF84B528CEB3388CE288428048D76128BB9`).
- **`dist/AO_BundlePack.zip.001`:** `1,992,294,400 B` (`1,900.00 MB`, `SHA-256 = 313E9BC0225AA8E6A1A60802D6571DF69DA6CBCB7FBF8ED5992B43B708507810`).
- **`dist/AO_BundlePack.zip.002`:** `1,104,459,539 B` (`1,053.29 MB`, `SHA-256 = 6E675AB4F768BC378A4F7AF4D8CF8DC0A0F0110413ABA858F411949D319CE4CB`).
- **`dist/AOOfflineServer_Release/client/AO_JP_v3.15.3_Offline.apk`:** `95,314,237 B`, `SHA-256 = 998EC3E207B5DBAD66CF7F0388B831B88C72C067D2ED5024F4A09B19EF8C9EF0`.
- **`dist/AOOfflineServer_Release/client/AO_EN_v3.15.3_Offline.apk`:** `95,387,965 B`, `SHA-256 = 5C83BB1E1174BA0D6B3B004261CC9BEB1973EEB8B57A522E2F531190BB075DDA`.
- **`localization/compiled/loc_table.bin`:** `32,112 B` (`1,000` runtime keys, `SHA-256 = 841AEA0DB1FD340DB339FD9F470BB7D087DDA17BAB6EFECCD3D5B13B636B08DC`).

---

## Bước Tiếp Theo Đề Xuất
1. **Commit & Push (khi người dùng yêu cầu):** Rà soát `git status --short` để không stage `dist/`, `tools/release_tools/`, `appsettings.Local.json`, `launcher_settings.json`, `config/compiled/`, `localization/compiled/`, `*.db`, `*.apk`, `*.zip`.
2. **Tùy chọn polish nhỏ (không chặn):**
   - Gắn query cache-bust `?lang=en|jp` vào URL banner trong `HomeEnter.BNRS` để `banner_ev_14.png` làm mới tức thì khi đổi nóng `EN ↔ JP`.
   - Localize thêm ~55 dòng log nội bộ `AppendLauncherLog` của Launcher nếu cần tiếng Anh/Nhật hoàn toàn trong khung log.
   - Rà soát độ sát lề nhẹ trên một số label phụ (ví dụ Quest Board EN, `ATK Physical/Magic`).
3. **Hướng phát triển tiếp:** Chuyển sang repo `E:\PostGitHub\AO` để bắt đầu chặng `O1` của `AO.OnlineServer` theo đặc tả GĐ 5 ([docs/online_protocol_reference.md](file:///e:/PostGitHub/AOPrivateServer/docs/online_protocol_reference.md), [docs/online_rpc_catalog.md](file:///e:/PostGitHub/AOPrivateServer/docs/online_rpc_catalog.md)).
