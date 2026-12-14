# Hellfire – chiến dịch ba tầng

Mở thư mục dự án bằng Unity 6000.5.6f1. Mở `Assets/_Project/Scenes/MainMenu.unity`, bấm Play rồi chọn **Solo Campaign**.

| Chặng | Nội dung | Đi tiếp |
| --- | --- | --- |
| 01 · Infected Excavation | Phòng bơm, Hellfire Lord, Ash Crypt, Abyss Warden và trạm tiếp tế | Hạ Warden cùng hộ vệ, đi tới thang máy rồi nhấn Enter |
| 02 · Lava Ember | Dungeon sinh theo seed, quái, vật phẩm, nâng cấp và boss của nhóm | Hoàn tất trận boss rồi nhấn Enter ở màn tổng kết |
| 03 · Frozen Mist | Một dungeon mới với bộ cảnh băng | Nhấn Enter để về menu sau màn tổng kết |

Các tầng là các lượt chơi riêng. Trang bị, tiền và nâng cấp không chuyển giữa các tầng. Thua trong chiến dịch sẽ về menu. Chưa có lưu giữa chừng.

## Chơi cùng nhóm

Các nút Host Game, Join Game và Local Games giữ đường chơi LAN qua Lobby của nhóm. Trong LAN, Lava và Ice vẫn xen kẽ theo seed. Floor 01 hiện dùng máy chủ cục bộ cho một người. Chế độ Solo dùng cổng loopback và không phát thông báo tìm phòng LAN.

## Cấu trúc

- `Assets/Floor01` lưu cảnh, prefab, script và tài nguyên đặc thù của bản đồ cá nhân. Scene nằm trong `_Project/Scenes` bên trong thư mục này. Mã sử dụng namespace ExcavationGame để tránh trùng các lớp cùng tên của nhóm. Một số tài nguyên chung vẫn nằm trong Assets của dự án.
- `Assets/_Project` chứa phần nhóm trên nền `integration/ui-hud-and-animation` tại b5ee7c4. Expedition điều phối chuyển cảnh, ExpeditionResult hiển thị kết quả và nhận dữ liệu từ MatchSummaryManager.
- Trình chỉnh đồ họa của nhóm vẫn có thể chạy bằng menu Unity. Dự án không tự ghi đè vật liệu của hai bộ cảnh khi mở Editor.

## Kiểm tra tích hợp

Đã dùng Play Mode với input tự động. Lượt kiểm tra chuyển cảnh dùng trạng thái hoàn thành giả lập ở thang máy và gọi TriggerVictory tại hai dungeon. Cần chơi trọn các trận boss, kiểm thử nhiều máy và thử bản build trước khi phát hành.
