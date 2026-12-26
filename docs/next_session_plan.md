# Kế Hoạch Tiếp Theo — Sẵn Sàng Phát Hành Cộng Đồng & Ra Bản Vá 1 Lệnh (`v1.0.0` Live)

> **Cập nhật lúc:** 2026-12-26  
> **Trạng thái:** **HOÀN TẤT 100%** — Hoàn tất cả tái thiết kế **WinForms Launcher chuẩn A25 (`B1 + M1 + A2`)**, **Hybrid Updater (`1B/2A/3A/4A`)**, **Tái cấu trúc kiến trúc/portability `P3 + N1 + S1 + R1`** (`AOOfflineServer.sln`, `AOOfflineServer.Core`, SQLite WAL/FK, Layer 0–4 Acyclic DAG `16` Domain Services + Facade, `48` bảng CSV, `0` hardcoded paths / `0` bare `catch { }`, `R1` release strip) và repo Public `https://github.com/hoanprd/AOOfflineServer-Updates` + Release gốc `v1.0.0` (`latest.json` **HTTP 200 OK**)! (`SmokeTest PASS=204/204`, `0W/0E`, `test_hybrid_updater.py` exit `0`, `base_snapshot_v1.0.0.json.gz` `612.9 KB`.)  
> Chi tiết đầy đủ xem tại §36–§40 [docs/session_report.md](file:///e:/PostGitHub/AOPrivateServer/docs/session_report.md) và [HANDOFF.md](file:///e:/PostGitHub/AOPrivateServer/HANDOFF.md).

---

## Quy Trình Phát Hành Bản Vá Sau Này (1 Lệnh)
1. **Commit & push thay đổi mã nguồn** của repo `Develop` khi sẵn sàng (hiện chưa commit).
2. **Phát hành gói cài đặt đầu tiên cho cộng đồng (`v1.0.0`):** Upload `dist/AOOfflineServer_Win64_v1.0.zip`, `dist/AO_BundlePack.zip.001`, và `dist/AO_BundlePack.zip.002` (kèm `client/AO_*_v3.15.3_Offline.apk` trên Discord nếu phát riêng APK).
3. **Mỗi khi có bản vá mới (`v1.0.1`, `v1.0.2`, ...):**
   ```powershell
   python scripts\build_patch.py --version 1.0.1 --changelog "Fix ..." --publish
   ```
   - Tự diff cộng dồn từ `release_baselines/base_snapshot_v1.0.0.json.gz` (bỏ qua runtime `.NET 9` không đổi, **`2A`** chỉ đính kèm `Launcher.exe` khi SHA-256 đổi).
   - Muốn ép file `<10 MB` up trực tiếp Discord thường: thêm `--skip-launcher`.
   - Muốn bật cảnh báo nhắc user tải APK mới trên Discord: thêm `--min-apk-version 1.1.0 --apk-notice "Download APK v1.1.0 from Discord..."`.

---

## Snapshot Artifacts Release `v1.0.0` (Đang lưu cục bộ tại `dist/`, gitignored)
- **`dist/AOOfflineServer_Win64_v1.0.zip`:** `280.25 MB` (`489` files, đã gồm `AOOfflineServer.Core.dll`, `R1` strip bỏ `createdump.exe`/`web.config`/`appsettings.Local.example.json`/`*.pdb`, `server/version.json`, giao diện WinForms chuẩn A25 bản V2, và Hybrid Updater).
- **`dist/AO_BundlePack.zip.001` / `.002`:** `1900.00 MB` + `1056.86 MB`.
- **`dist/patches/v1.0.0/latest.json`:** feed gốc `v1.0.0`.
- **`release_baselines/base_snapshot_v1.0.0.json.gz`:** `10,513 files, 612.9 KB` (track trên Git).
