# HELLFIRE · Brute — model chờ duyệt

## Thiết kế

Tank cận chiến của HELLFIRE. Concept mới được dựng trực tiếp trong Blender sau khi rà soát các tài nguyên hợp lệ của dự án. Cùng một concept 3D dùng cho sáu góc. Tư thế trung lập có thân hơi khom, đầu thấp so với vai, hai cẳng tay lớn, bàn chân rộng và hai vai bất đối xứng. Gờ xương ngực tạo nhịp vòm nhọn và nối với hình khối giáp vai, cẳng tay và sống lưng. Khối nặng của Brute đến từ vai, thân và tay, với chân thấp và vững. Đầu có hàm bè, lông mày xương và sừng quét ra sau.

## File nguồn và topology

- Nguồn chỉnh sửa được tại `Blender/Blender_Assets/Enemies/Brute_Model.blend`. Blender 5.2.3 LTS. Mét, (+Z) hướng lên, (-Y) hướng trước, origin tại sàn giữa hai bàn chân. Bounds (X × Y × Z) là **2,247 × 1,078 × 2,248 m**.
- `SM_Brute_Body` là một mesh kín, liền từ đầu tới ngón tay và bàn chân. Có 2.448 đỉnh, 2.532 mặt gồm 2.360 quad, và 4.892 tam giác sau triangulation. Vòng cạnh đi qua vai, khuỷu, hông, gối, cổ tay và cổ chân. Lòng bàn tay nối ba ngón chính và ngón cái bằng topology liền.
- Toàn bộ 59 mesh có **5.121 đỉnh, 5.622 mặt và 10.006 tam giác**. Giáp xương, mắt, răng và móng giữ riêng để có thể gộp hoặc gắn vào các xương tương ứng về sau. Preview shader procedural dùng để đánh giá hình khối, có da tro, xương ngả nâu và mắt màu than hồng. UV và vật liệu Unity thuộc giai đoạn sau.
- Kiểm tra topology sau khi mở lại file cho thấy mỗi mesh có 0 cạnh hở, 0 cạnh non-manifold, 0 cạnh sai chiều pháp tuyến, 0 mặt suy biến. Kiểm tra tam giác không kề trong từng mesh bằng BVH cho 0 cặp tự cắt. QA toàn bộ file với blender-agent-skills không báo mảng rời hoặc z-fighting theo ngưỡng 1–2 mm. Các mảng giáp lấn vào da tại đế để biểu hiện phần xương mọc từ cơ thể.

## Vùng cần kiểm tra khi rig được duyệt

- **Vai, cổ và ngực:** phần giáp cao có thể vướng đầu khi nâng tay qua vai. Cần thử biên độ vung đòn với giáp vai gắn riêng; kiểm tra trượt lớp da ở nách và vùng sát cổ. Các nếp quanh mặt dành cho pose trung lập, chưa được xác minh cho rig biểu cảm.
- **Khuỷu, cổ tay và ngón:** cần giữ thể tích cẳng tay khi gập nhiều. Ngón cái ngắn và gập cạnh lòng bàn tay; cần tránh giao điểm với ngón chính khi nắm.
- **Hông, gối, cổ chân:** cần kiểm tra háng ở bước dài, giữ thể tích gối khi co sâu, và đo tiếp xúc sàn của bàn chân bè dưới NavMesh.
- **Gameplay:** chiều ngang lớn nhất 2,247 m. Khi tích hợp, cần so sánh với vùng NavMeshAgent bán kính 0,72 m và thử hành lang, cửa, khoảng cách tay tới target. Kết quả quan sát ánh sáng Lava/Ice là từ studio Blender.

Quy trình modeling, topology theo skill arjun988. Kiểm tra mesh, trình bày bằng blender-agent-skills. Giai đoạn này bàn giao để duyệt silhouette và topology. Rig, skin weights, UV, animation, xuất FBX và kiểm thử Unity chưa thực hiện.
