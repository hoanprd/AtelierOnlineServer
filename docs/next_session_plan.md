# Kế Hoạch Tiếp Theo — Sẵn Sàng Phát Hành Cộng Đồng (`v3.15.3 Offline`)

> **Cập nhật lúc:** 2026-12-25  
> **Trạng thái:** **GO — ĐÃ ĐÓNG GÓI & ĐẨY GITHUB** (Nhánh `Develop`, `1` commit gộp `4A` phủ 14 bản vá Pre-Public QA + Polish cuối `1A/2A/3A` + Launcher EN-Only).  
> Chi tiết đầy đủ xem tại §36–§37 [docs/session_report.md](file:///e:/PostGitHub/AOPrivateServer/docs/session_report.md) và [HANDOFF.md](file:///e:/PostGitHub/AOPrivateServer/HANDOFF.md).

---

## Snapshot Artifacts Cuối Đã Xác Minh (`Cleanliness PASS`, `21,002` files, `locEn=1,692`)

- **Dev DB baseline (bảo toàn 100%):** `src/AOPrivateServer/bin/Debug/net9.0/data/ao_private.db` (`606,208 B`, `SHA-256 = 317E3C207A6FBC14A9D4F5B705E2AC4C761E173FBF4714E447350D537D157898`).
- **`dist/AOOfflineServer_Win64_v1.0.zip`:** `293,764,863 B` | `SHA-256 = 873445242F0490BBD0A55E5CDD1C11A47A8A5AC91F4E2DF8BABA9245013D7849`
- **`dist/AO_BundlePack.zip.001`:** `1,992,294,400 B` | `SHA-256 = FCD40EC72EA7936F60AD914774B91C666EE757C042AA0F9728FAC3791EA7AE3F`
- **`dist/AO_BundlePack.zip.002`:** `1,108,197,284 B` | `SHA-256 = 6888B6080060817E5E84B57D72A69E14526F9A1850D81FC0F3CC598B532A8579`
- **`dist/AOOfflineServer_Release/client/AO_JP_v3.15.3_Offline.apk`:** `95,314,237 B` | `SHA-256 = 49B72C620BBD3EAF41A9BB7FD8959B6671BC15528598B4FDA55E9AC3BF106541`
- **`dist/AOOfflineServer_Release/client/AO_EN_v3.15.3_Offline.apk`:** `95,387,965 B` | `SHA-256 = C6C839BE5DA1B6C4A86E7CD2B1E66D7A900404FD56ED4477A33BB8BB9219B466`
- **`localization/compiled/loc_table.bin`:** `245,104 B` (`7,901` keys) | `SHA-256 = B7C76F5FA87E9C93B1DC89ABD1D5E08ACE73C516BBBDE8D015A92273DC498B21`

---

## Bước Tiếp Theo Đề Xuất
1. **Phát hành cộng đồng:** Upload `AOOfflineServer_Win64_v1.0.zip`, `AO_BundlePack.zip.001`, và `AO_BundlePack.zip.002` kèm bảng SHA-256 ở trên (người dùng giải nén Launcher, tạo/import tài khoản, bơm Bundle từ `.001`, chọn `Game Lang: English` hoặc `日本語 (Japanese)`).
2. **Polish tùy chọn sau phát hành (rất nhỏ, không chặn):**
   - Rút gọn `Select All` trên Container (hiện 2 dòng hơi sát khung do prefab dùng mã `APK_LBL_*` khác `_3308/_3479`).
   - Localize ~55 dòng log nội bộ `AppendLauncherLog` của Launcher sang EN hoàn toàn nếu muốn đồng nhất 100%.
3. **Hướng phát triển tiếp theo:** Chuyển sang repo `E:\PostGitHub\AO` để bắt đầu chặng `O1` của `AO.OnlineServer` theo đặc tả GĐ 5 ([docs/online_protocol_reference.md](file:///e:/PostGitHub/AOPrivateServer/docs/online_protocol_reference.md), [docs/online_rpc_catalog.md](file:///e:/PostGitHub/AOPrivateServer/docs/online_rpc_catalog.md)).
