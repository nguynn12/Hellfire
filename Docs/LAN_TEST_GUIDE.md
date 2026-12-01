# HELLFIRE · Hướng dẫn kiểm thử LAN

## Chuẩn bị và vào phòng

1. Dùng hai máy vật lý trên cùng mạng Wi‑Fi hoặc Ethernet riêng. Cả hai cần bản build từ cùng commit. Mở `Hellfire.app` trực tiếp trên macOS.
2. Trên máy Host, chọn **Tạo phòng (Host)**, nhập tên phòng và giữ cổng mặc định **UDP 7777**. Chờ màn hình Lobby. Có thể dùng **Sao chép IP** ở Lobby. Nếu máy có nhiều kết nối, chọn IPv4 của card Wi‑Fi hoặc Ethernet đang dùng với máy Client.
3. Xem IPv4 trực tiếp trên Host nếu cần. Trên macOS, mở **System Settings → Network → Wi‑Fi hoặc Ethernet → Details → TCP/IP**. Trên Windows, mở **Settings → Network & internet → Wi‑Fi hoặc Ethernet → Properties** và xem **IPv4 address**. Địa chỉ nhập cho Client là IPv4 của máy Host, ví dụ `192.168.1.25`. [Apple](https://support.apple.com/en-ca/guide/mac-help/mh141292/mac) · [Microsoft](https://support.microsoft.com/en-gb/windows/experience/connectivity-networking/essential-network-settings-and-tasks-in-windows)
4. Trên Client, chọn **Nhập IP vào phòng**, nhập địa chỉ Host và cùng cổng, rồi chọn **Kết nối ngay**. Cả hai kiểm tra tên phòng và danh sách hai người. Client chọn **Sẵn sàng** rồi Host bắt đầu.
5. Nếu không vào được, xác nhận cả hai đang trên cùng mạng riêng và kiểm tra lại IP, cổng và phiên bản build. Có thể dùng **Quét phòng LAN**. Tính năng dò phòng dùng UDP **47777** và kết nối bằng IP vẫn dùng UDP **7777** mặc định.

## Kiểm tra firewall qua giao diện

- macOS. Mở **System Settings → Network → Firewall → Options** và kiểm tra HELLFIRE có được phép nhận kết nối hay không. [Apple](https://support.apple.com/en-gb/guide/mac-help/mh11783/mac)
- Windows. Mở **Windows Security → Firewall & network protection → Allow an app through firewall** và kiểm tra quyền của HELLFIRE trên mạng riêng. [Microsoft](https://support.microsoft.com/en-us/windows/security/firewall/risks-of-allowing-apps-through-windows-firewall)
- Giữ firewall đang bật. Thử qua mạng nội bộ và dùng quyền dành riêng cho ứng dụng khi cần.

## Checklist cho mỗi lượt

Điền **PASS**, **FAIL** hoặc **NOT TESTED** từ kết quả quan sát trên cả hai máy. Ghi commit, hệ điều hành và kiến trúc của từng máy, cổng, seed và thời điểm gặp lỗi.

| Kiểm tra | Kết quả |
|---|---|
| Tạo phòng, Join IPv4, hai người hiện đúng trong Lobby, Ready và Start | NOT TESTED |
| Hai máy vào Gameplay cùng seed, hết Loading, mỗi người spawn một lần | NOT TESTED |
| Nhìn thấy đồng đội và vị trí đồng bộ trong phòng, hành lang | NOT TESTED |
| Cổng khóa khi vào phòng, quái nhận sát thương, cổng mở sau khi dọn quái | NOT TESTED |
| Mở rương, nhặt đúng một lần, cả hai thấy vật phẩm đã biến mất | NOT TESTED |
| ADS, bắn, reload, đổi vũ khí, stamina, hitmarker và HUD đạn | NOT TESTED |
| Đồng đội Downed, giữ E cứu và quan sát HP cập nhật trên hai máy | NOT TESTED |
| Boss → Victory → Lobby trên hai máy | NOT TESTED |
| Cả đội bị hạ → GameOver → Lobby trên hai máy | NOT TESTED |
| IP không hợp lệ và không có Host trả lỗi rõ ràng | NOT TESTED |
| Client rời Lobby hoặc Dungeon, Host thấy người chơi biến mất | NOT TESTED |
| Host rời phiên, Client nhận thông báo và về Main Menu | NOT TESTED |
| Tạo và tham gia phiên mới, không có player trùng, không kẹt Loading | NOT TESTED |

## Thu thập lỗi

- Lấy `Player.log` từ cả Host lẫn Client ngay sau lỗi. macOS lưu tại `~/Library/Logs/DefaultCompany/Hellfire/Player.log`. Trên Windows, dán `%USERPROFILE%\AppData\LocalLow` vào Explorer rồi mở thư mục `DefaultCompany\Hellfire` để lấy `Player.log`. [Unity](https://docs.unity3d.com/6000.0/Documentation/Manual/log-files.html)
- Kèm các bước tái hiện, thời gian, vai trò Host/Client, scene cuối, seed nếu đã vào dungeon, và ảnh thông báo nếu có. Che phần IP nội bộ và tên máy trong bản log chia sẻ rộng.

## Tạo bản Development cho Windows nếu cần

Mở project tại đúng commit của gói macOS bằng Unity `6000.5.6f1`. Trong **File → Build Profiles → Add Build Profile**, chọn **Windows**. Nếu Unity hiện **Install with Unity Hub**, dùng Hub để thêm Windows Build Support cho bản Editor đó, rồi mở lại Editor. Trong Windows Build Profile, chọn **Intel 64-bit (x86_64)**, bật **Development Build** và kiểm tra danh sách có **MainMenu**, **Lobby**, **Gameplay** trước khi Build. Gửi nguyên thư mục build cho người thử. [Unity Platform Browser](https://docs.unity3d.com/6000.0/Documentation/Manual/platform-browser-reference.html) · [Unity Windows Build Settings](https://docs.unity3d.com/6000.0/Documentation/Manual/WindowsStandaloneBinaries.html)
