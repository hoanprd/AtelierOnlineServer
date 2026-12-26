# Hệ thống Bản địa hóa (`Localization.csv` — 4 Cột `IDText,JP,EN,VI`)

Thư mục này được tách riêng khỏi `config/table/` để dễ chỉnh sửa thủ công và đóng gói độc lập cùng bản phát hành `AOOfflineServer`.

## Cấu trúc `Localization.csv`
- **Mã hóa:** `UTF-8 with BOM`, dấu phân cách `,`, chuẩn quote RFC-4180.
- **Xuống dòng trong chuỗi:** Luôn biểu diễn bằng 2 ký tự `\n` (và `\r` nếu có) để **mỗi `IDText` luôn nằm gọn đúng 1 dòng** trong Excel / LibreOffice Calc / VS Code.
- **4 cột:**
  - `IDText`: Khóa định danh duy nhất (`LNC_*`, `SRV_*`, `UI_*`, `MST_*`, `ADV_*`, `APK_*`).
  - `JP`: Văn bản tiếng Nhật gốc (`v3.15.3`).
  - `EN`: Bản dịch tiếng Anh (`Boltrend EN` chính thức + dịch bổ sung `Season 2` & sự kiện cuối).
  - `VI`: Bản dịch tiếng Việt (hiện dùng đầy đủ cho Launcher `LNC_*`; bỏ trống cho text game do font gốc `FOT-CHIAROSTD-B.otf` chỉ có `19/74` dấu tiếng Việt).

## Quy tắc an toàn khi sửa tay
- **KHÔNG** xóa hoặc đổi tên `IDText`.
- **Giữ nguyên** các thẻ định dạng & placeholder: `{0}`, `{1}`, `[px]`, `[b]`, `[-]`, `[c][RRGGBBAA]`, `\n`, `\r`, `%s`, `%d`.
- Nếu cột `EN` của dòng nào để trống, hệ thống tự fallback về cột `JP`.

> **Lưu ý hiệu lực khi sửa tay trong bản Release (`H2`):**
> - Sửa các dòng `LNC_*` (Launcher) và `SRV_*` (thông báo/tên động từ Server) có hiệu lực ngay sau khi khởi động lại Launcher/Server.
> - Sửa các dòng `UI_*`, `MST_*`, `ADV_*`, `APK_*` (nhãn tĩnh/bundle/APK đã biên dịch sẵn) cần chạy lại `build_localization.py` và `build_patched_apk.py` trong repo Dev rồi phát hành bản vá mới.

## Tiền tố `IDText`
| Tiền tố | Phạm vi | Nơi áp dụng |
|---|---|---|
| `LNC_*` | Giao diện WinForms Launcher | `localization/compiled/loc_table.bin` (`VI / EN / JP`) |
| `SRV_*` | Thông báo động, Shop, Gacha, Mission, Hộp quà Server | `localization/compiled/loc_table.bin` (`JP / EN`) |
| `UI_TOWN_*` | Nhãn nút Làng (`townmap_map_01..08.dat`) | `localization/compiled/bundles/en/` |
| `UI_FTITLE_*` | Tên vùng (`00..10_field_title.dat`) | `localization/compiled/bundles/en/` |
| `MST_*` | 22 bảng MasterData (loại trừ `KANA`) | `localization/compiled/bundles/en/` (áp chồng lên `MasterOverride_*`) |
| `ADV_*` | 1,496 kịch bản hội thoại ADV (giữ nguyên Voice JP) | `localization/compiled/bundles/en/` |
| `APK_SL_*` | Chuỗi C# trong `global-metadata.dat` | `client/AO_EN_v3.15.3_Offline.apk` |
| `APK_LBL_*` | `UILabel` tĩnh trong `assets/bin/Data/*` | `client/AO_EN_v3.15.3_Offline.apk` |
| `APK_DU_*` | Thẻ hướng dẫn Tutorial `DataUnit` | `client/AO_EN_v3.15.3_Offline.apk` |

## Lệnh biên dịch & kiểm chứng (Dev Repo)
```powershell
# Biên dịch CSV -> loc_table.bin + AssetBundles EN + Banner EN + kiểm chứng toàn vẹn
python scripts\build_localization.py --compile --verify

# Rebuild APK Tiếng Anh sau khi sửa APK_* trong Localization.csv
python scripts\build_patched_apk.py --lang en --apk "<path_to_OG_JP_APK>"
```
