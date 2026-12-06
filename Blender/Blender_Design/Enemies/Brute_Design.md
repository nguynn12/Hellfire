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

## Phase 2 · Rig và clip để duyệt trong Unity Player

Nguồn animation riêng tại `Blender/Blender_Assets/Enemies/Brute_Rigged_Animated.blend`. Toạ độ đỉnh và topology của cả 59 mesh trùng SHA-256 với file model đã duyệt. Rig có 28 xương, gồm root, pelvis, spine, chest, neck, head, chuỗi tay/chân hai bên và xương giáp vai riêng. Chuyển động bàn chân theo mục tiêu IK đã bake vào pose xương. Tay dùng xương bàn tay, cụm ngón chính và ngón cái. Toàn bộ 5.121 đỉnh có trọng số chuẩn hóa với 1–4 xương. Các mảng giáp và chi tiết cứng theo xương tương ứng.

| Clip | Phạm vi ở 30 fps | Thời lượng | Playback |
|---|---:|---:|---|
| `AN_Brute_Idle` | 1–97 | 3,20 s | Loop |
| `AN_Brute_Move` | 1–25 | 0,80 s | Loop |
| `AN_Brute_Attack` | 1–43 | 1,40 s | One-shot |
| `AN_Brute_Hit` | 1–16 | 0,50 s | One-shot |
| `AN_Brute_Death` | 1–55 | 1,80 s | One-shot |

Root giữ cố định. Unity dùng Generic Avatar và tắt Root Motion. Move dùng vận tốc do `CharacterAnimationPresentation` đo được để điều chỉnh nhịp quanh tốc độ thiết kế 2,5 m/s. FBX gộp 59 bộ phận thành một skinned mesh, hai submesh URP dùng atlas màu bake và material mắt emissive. Prefab giữ NavMeshAgent, collider, Health và Netcode ở gameplay root. Capsule cũ giữ dạng visual tắt để đối chiếu hiệu năng.

Attack ngửa thân và nhấc hai tay trước khi đập xuống. Server khởi động clip qua RPC ở đầu wind-up, chờ 0,60 s và xác nhận mục tiêu còn hợp lệ tại impact. Cooldown 2 s, tầm vào đòn 2,8 m, damage gốc 25 và xuyên giáp 15 giữ nguyên. `Health` tiếp tục tính HP mất thực tế. Trong mẫu loopback giáp 0, mỗi đòn trừ 29 HP. Khoảng cách giữa hai root có thể vượt tầm với tay và cần được đánh giá trực quan. Các clip không có Animation Event gây damage.

Kiểm tra từng frame trong Blender không phát hiện giao giữa giáp vai và mặt ở Attack đã author. Trượt chân còn rõ khi NavMeshAgent xoay gắt. Tư thế Death giữ ít nhất một điểm của thân chạm gần sàn (khoảng 6 mm trên mặt phẳng cuối clip). Các giới hạn này nằm trong gói QA để người dùng quyết định duyệt chuyển động.

## Alpha · Attack contact và Death

Chỉnh wind-up/impact để dịch hông và vai về phía trước, bổ sung bước chống trước trong pose đập. Tầm tay phải đo trong Unity Player tăng từ 1,28 m lên 1,76 m từ root. Trung vị đỉnh vung vẫn đi trước HP khoảng 35 ms trên Host. Tầm gameplay 2,8 m và điểm dừng NavMeshAgent giữ nguyên, nên vẫn có khoảng hở ở cuối tầm đánh.

Death đổi hướng ngã để hông, ngực và hai chân cùng gần sàn hơn. Trong pose cuối ở Blender, khoảng cách thấp nhất của hông và ngực so với sàn lần lượt 34,6 và 65,2 mm. Hai chân ở 20,8 và 3,0 mm, tay thả lỏng. Kiểm tra trước/sau xác nhận mesh, weights, 28 xương và ba clip Idle, Move, Hit giống nhau. Thử dùng giữ chân khi rẽ không giảm trượt trong fixture, nên bản Alpha giữ Move hiện hành.
