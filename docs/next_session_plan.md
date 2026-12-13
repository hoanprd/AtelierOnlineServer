# Kế Hoạch Bước Kế Tiếp

> **Cập nhật lúc:** 2026-12-13 13:05 (+07:00)  
> **Trạng thái:** Toàn bộ thay đổi (Bugfix #44 + Area 1 OG + Hệ thống Config `.csv` + `GameConfigEnums.cs` + Auto-Compile JSON + Portable đa máy) đã nghiệm thu và đẩy lên nhánh `Develop`.

## Hướng Dẫn Chạy Trên Máy Mới (`git clone` từ GitHub)
1. Clone nhánh `Develop` và đảm bảo có .NET 9 SDK + Python (`UnityPy`, `frida`).
2. Copy [src/AOPrivateServer/appsettings.Local.example.json](file:///E:/PostGitHub/AOPrivateServer/src/AOPrivateServer/appsettings.Local.example.json) thành `appsettings.Local.json` và điền đường dẫn thư mục `Caches`, `master`, `SpawnList` trên máy đó (hoặc đặt vào thư mục `data/` trong repo).
3. Chạy `Launch-AOServer.bat` (hoặc `dotnet build AOPrivateServer.sln`) để chơi và tự chỉnh trực tiếp các bảng trong `config/table/*.csv`.

## Phát Triển Tiếp (Khi User Yêu Cầu)
- Mở rộng nội dung Chapter 2+ / Khu vực Librum (`Area 2`) bằng cách đối chiếu OG theo skill `ao-og-research` và bổ sung trực tiếp dữ liệu vào `GatherDropPool.csv`, `FieldEnemyZone.csv`, `EnemyDropPool.csv`, `QuestConfig.csv`, `CompanionJoin.csv`.
