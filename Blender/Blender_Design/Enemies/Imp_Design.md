# Hellfire · Imp

## Vai trò và trạng thái

Imp là quái cận chiến nhỏ, di chuyển nhanh. Prefab `EnemyImp.prefab` trước tích hợp dùng capsule dựng sẵn của Unity làm visual, với NavMeshAgent cao 1,20 m, bán kính 0,32 m và tốc độ chạy 5 m/s. Đo trong Unity Editor, visual capsule cao 2,40 m, chạy từ Y=−0,60 m đến Y=1,80 m so với root prefab. Lấy chân, NavMeshAgent và vùng hitbox thực tế làm mốc cho model mới. Vùng nhận đòn đầu, thân và chân tay là ba collider gameplay riêng. Capsule liền khối thiếu tay, chân và topology khớp để tạo skin đúng hình thái.

Blockout và sculpt gốc được giữ trong collection ẩn trong `Blender/Blender_Assets/Enemies/Imp_Animated.blend`. Đây là thiết kế mới để duyệt silhouette, với sừng kép cong về sau, đầu chúi, cẳng tay dài và chân gập. Chiều cao 1,235 m tính cả sừng. Mặt và chất liệu hiện là khối trung tính để xem tỷ lệ. Nguồn hình học được dựng mới trong Blender cho HELLFIRE, chưa dùng mesh hay clip của bên thứ ba.

## Mesh và tỷ lệ

- Bounds blockout khoảng 0,991 × 0,475 × 1,235 m theo X/Y/Z Blender. Mặt trước hướng −Y, sàn ở Z=0. Giữ root visual tại chân; kiểm tra chuyển sang Unity +Z/+Y, scale 1 và hướng nhìn trước khi đặt vào prefab.
- Mesh kiểm tra là một khối kín, 70.970 đỉnh và 141.936 tris, 0 cạnh non-manifold, 0 cạnh biên, 0 cạnh sai hướng pháp tuyến. Bộ loft chỉnh sửa được lưu trong collection ẩn. Bề mặt này là nguồn silhouette để dựng mesh game; bộ quét báo chưa có UV.
- Đặt vòng cạnh tại vai, nách, bẹn, khuỷu, gối và đoạn gập cổ chân. Kiểm lại silhouette, khối má bên và khoảng hở đầu–vai ở góc nhìn FPS trước khi chốt chi tiết. Đầu, sừng và các đầu ngón cần duy trì hình dáng ở khoảng cách combat.
- Đối chiếu visual với hitbox hiện hành trong Unity. Kiểm tra phần tay mở rộng khi tấn công và sừng ở phía trên đầu bằng hình chồng khung hình. Nếu sai lệch ảnh hưởng hit feedback, báo độ lệch trước khi đề nghị chỉnh collider.

## Đề xuất rig và clip

Root Generic tại sàn, pelvis điều khiển trọng tâm, hai đoạn spine nối cổ và đầu. Mỗi bên có clavicle, upper arm, forearm, hand, thigh, shin, foot và toe. Sừng theo xương đầu. Dùng IK chân ở bước chỉnh contact, bake vào bộ xương deform. Chỉ chốt số xương sau khi kiểm pose gập gối, duỗi tay và nắm tay. Mỗi đỉnh nhận tối đa bốn ảnh hưởng đã chuẩn hóa. Soát riêng ngón, nách, khuỷu và gối trái/phải để bắt weight rò sang chi đối diện.

| Clip | Yêu cầu |
|---|---|
| Idle | Hạ trọng tâm, thở nhỏ, cổ và tay có độ trễ nhẹ. |
| Move | Bước ngắn, nhanh và chuyển nhịp theo vận tốc quan sát; ghim chân ở pha tiếp đất, chu kỳ khớp đầu/cuối. |
| Attack | Chuyển trọng lượng và vung tay cận chiến từ tín hiệu server hiện hành; clip chỉ hiển thị pose. |
| Hit | Phản ứng ngắn gọn ở vai và ngực, trở lại locomotion. |
| Death | Mất thăng bằng rồi dừng tại pose cuối trước despawn. |

## Cổng nghiệm thu

1. Duyệt silhouette trước khi chuyển sang mesh game và skin.
2. Kiểm thực tế skin, vòng cạnh, đơn vị và biến dạng trong Blender. Duyệt asset trước handoff CoplayDev để xuất FBX.
3. Import Generic Avatar, gắn Animator vào visual child qua `CharacterAnimationPresentation`, tắt root motion. Xác minh năm clip trong Unity Player và ghi GIF qua gameplay.
4. Chạy Host/Client, đo số rig/Animator, CPU animation, skinning, GPU, GC và spike với cùng seed và camera. Giữ PR #15 ở Draft trong quá trình này. Chuyển sang Brute sau khi Imp đạt nghiệm thu.

## Kết quả retopology và rig đã kiểm

Silhouette đã được duyệt. Bản làm việc trước animation chứa một mesh đích `SM_Imp` và armature `ARM_Imp`. Bản QuadriFlow gây mất sừng và biến dạng ở chân đã bị loại. Bản giữ bề mặt hiện có 6.743 đỉnh, 13.482 tris sau triangulation, gồm 2.852 mặt quad trước triangulation, 0 cạnh non-manifold và 0 cạnh biên. Khoảng cách từ sculpt duyệt tới bề mặt game có p99 0,71 mm và cực đại 1,74 mm.

Armature có 30 xương, gồm root và 29 xương deform. Toàn bộ 6.743 đỉnh có weight, tối đa bốn ảnh hưởng mỗi đỉnh. Sai số chuẩn hóa nhỏ hơn 0,000001. Không thấy weight sang chi đối diện ngoài vùng giữa thân hay weight trực tiếp vào root. Đã chỉnh phân bố quanh vai, khuỷu, hông, gối và cổ chân.

Đã đọc lại file và thử pose vươn tay, gập chân và co ngón trong Blender. Sừng và các chi còn đầy đủ; nếp gập vẫn thấy ở một số pose vai/gối lớn. Đã kiểm cả Preserve Volume và linear skinning trong Blender. File bàn giao dùng linear skinning để đối chiếu gần hơn với Unity.

## Bản bàn giao animation

File chỉnh sửa `Blender/Blender_Assets/Enemies/Imp_Animated.blend` giữ rest mesh, armature và năm Action. FBX và controller nằm tại `Assets/_Project/Art/Characters/Enemies/Imp`. Blender và FBX dùng cùng 30 xương. UV tạo trên mesh mới. Unity import thành Generic Avatar hợp lệ, hướng +Z, cao khoảng 1,235 m và đứng tại gốc prefab. Import tạo thêm đỉnh tại seam UV và normal, tổng 9.885 đỉnh Unity.

Weight được phân bố lại dọc chuỗi cánh tay, cẳng tay, cổ tay, đùi, ống chân, cổ chân và bàn chân. Vai, hông và vùng ngón được làm mượt theo cạnh lưới. Đầu và sừng giữ theo xương đầu. Có 1.798 đỉnh thay đổi trên ngưỡng 0,02 tổng chênh lệch trọng số. Không đỉnh nào thiếu weight, không rò sang chi đối diện ngoài vùng giữa thân, tối đa 4 ảnh hưởng và sai số chuẩn hóa dưới 0,000001. Khung hình cực trị vẫn có nếp gấp cục bộ ở nách và đầu gối.

| Action | Frame Blender ở 30 fps | Thời lượng | Loop |
|---|---:|---:|---|
| AN_Imp_Idle | 1–81 | 2,667 s | Có |
| AN_Imp_Move | 1–19 | 0,600 s | Có |
| AN_Imp_Attack | 1–21 | 0,667 s | Không |
| AN_Imp_Hit | 1–12 | 0,367 s | Không |
| AN_Imp_Death | 1–38 | 1,233 s | Không |

Lấy mẫu Blender mỗi nửa frame. Sai lệch bề mặt ở seam Idle và Move dưới 0,001 mm. Sau lượt polish, điểm thấp nhất của Move xuống khoảng 4 mm dưới mặt sàn quy ước trong Blender. Hai chân dùng quỹ đạo đặt chân phẳng hơn, với pha trụ khoảng 40,5% chu kỳ. Ở runtime, Imp dùng tốc độ tham chiếu 2,5 m/s, hệ số playback tối đa 2,32 và blend Idle ↔ Move 75 ms. Cơ chế giữ chân trụ trong `ImpFootPlant` hiệu chỉnh tư thế sau Animator ở từng máy và nhả dần khi nhấc chân; root gameplay vẫn do NavMesh/Netcode điều khiển. Sau vòng duyệt trực quan, Death dồn trọng lượng xuống hông và thân thay cho pose chống trên tay. Ở pose cuối, điểm thấp nhất của hông và thân lần lượt nằm ở +4 mm và +12 mm so với sàn Blender. Toàn clip có điểm thấp nhất +1 mm khi lấy mẫu mỗi nửa frame. Các ngưỡng này được đo trên clip riêng ở mặt sàn phẳng.

`AnimatedVisual` nằm dưới root gameplay. `CharacterAnimationPresentation` đọc vận tốc quan sát, Health và tín hiệu tấn công hiện có. Root motion tắt. Với Imp, server phát tín hiệu chuẩn bị đòn, sau đó đợi 250 ms rồi xác nhận impact một lần nếu mục tiêu và trạng thái đánh còn hợp lệ. Pose tay vươn xa nhất nằm gần frame 8, khoảng 233 ms sau đầu Action. Any State → Attack blend cố định 33 ms, offset 0 và tắt Has Exit Time. Cooldown giữa các lần bắt đầu giữ 1 s; damage, HP và giới hạn tầm đánh giữ nguyên. Animation Events không điều khiển damage. Capsule cũ vẫn có trong prefab với renderer tắt. NavMeshAgent, collider và NetworkObject giữ nguyên.

Để chạy lại smoke test, tạo development build với `Hellfire.EditorTools.PhaseOneIntegrationChecks.VerifyAndBuild`. Chạy hai Unity Player với `-hfPhase1Host` và `-hfPhase1Client`, đặt `HELLFIRE_QA_IMP_ANIMATION=1` và tùy chọn `HELLFIRE_QA_MOTION_DIR`. Dùng `-hfVfxSolo`, `HELLFIRE_QA_IMP_STRESS=1` và `HELLFIRE_QA_PERF_DIR` cho phép đo cùng build luân phiên capsule và 12 rig.
