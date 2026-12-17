# HELLFIRE · Hellspawn Archer

## Thiết kế

Mesh nguồn được dựng mới vì prefab gameplay dùng capsule. Archer có dáng cao gầy, tay dài, cổ vươn ra trước và gối hơi co. Mũ trùm nhọn, mặt nạ xương, vạt áo rách và viền giáp mảnh giữ silhouette dễ phân biệt với Imp và Brute. Tay trái mang pháp khí dạng ngàm xương với lõi hổ phách, tay phải gom lực trước khi phát đòn. Pháp khí là điểm xuất phát của tracer hiện có.

## Nguồn và rig

- `Blender/Blender_Assets/Enemies/Archer_Rigged_Animated.blend` là nguồn chỉnh sửa, dùng mét, hướng trước −Y và trục đứng +Z. Thân là một mesh liền, có vòng cạnh ở vai, khuỷu, cổ tay, hông và gối. Giáp, vải và pháp khí có thể chỉnh riêng. Toàn bộ 42 mesh có 5.257 đỉnh và 10.346 tam giác.
- Rig skeletal 27 xương, gồm `root` và `shot_origin` dưới `hand.L`. Tất cả đỉnh có trọng số chuẩn hóa, tối đa bốn ảnh hưởng. FBX gộp thành một skinned mesh, hai submesh với atlas màu và material mắt/lõi phát sáng. Unity dùng Generic Avatar, Root Motion tắt.

| Clip | Frame ở 30 fps | Phát |
|---|---:|---|
| Idle | 1–84 | Loop |
| Move | 1–23 | Loop |
| Aim | 1–15 | One-shot chuyển sang Attack |
| Attack | 1–19 | One-shot |
| Hit | 1–15 | One-shot |
| Death | 1–46 | One-shot |

## Gameplay và tích hợp

Server bắt đầu Aim qua RPC, chờ 0,48 giây rồi raycast khi mục tiêu vẫn hợp lệ. Tốc độ 3,5 m/s, phạm vi chiến đấu, cooldown 1,6 s, damage gốc 12 và xuyên giáp 5 giữ nguyên. Raycast dùng gốc gameplay cũ và cùng hướng ngắm. Tracer 0,08 s dùng renderer có sẵn trong prefab, bắt đầu từ socket của pháp khí và kết thúc tại điểm raycast do server truyền. Animation điều khiển phần hiển thị. Prefab giữ Health, collider, NavMeshAgent và NetworkTransform ở root.

Modeling và rig theo skill arjun988. QA hình học và hình ảnh theo blender-agent-skills. FBX handoff theo CoplayDev. Các phép đo và bằng chứng Unity Player nằm trong ZIP review.
