# HELLFIRE · Bàn giao rig và clip nhân vật

Phạm vi là mesh hiển thị trong gameplay. Rig và clip cần được duyệt theo từng asset trước khi tích hợp. Giữ collider, NavMeshAgent, Health, camera FPS và NetworkTransform ở root gameplay. Đặt Animator, rig và renderer trong nhánh con chỉ phục vụ hiển thị. Dữ liệu hiện tại được kiểm trên project Unity ở PR #14, HEAD `392a591`.

| Đối tượng | Visual, rig và controller hiện tại | Đầu vào cần để làm animation |
|---|---|---|
| Player từ xa | `PlayerBodyMesh` là capsule cứng. `GunMesh` nằm ở nhánh camera. Chưa có Avatar toàn thân, Animator Controller hoặc clip gắn vào body. Có CharacterController, các collider gameplay và NetworkTransform thuộc owner. | Mesh humanoid được skin, Avatar hợp lệ, socket tay, idle, walk/run tiến lùi và strafe, fire, hit, downed, get-up/revive, death. Giữ bộ tay FPS hiện có riêng với body từ xa. |
| Imp | Một visual capsule cứng, vật liệu `M_EnemyImp`. Chưa có Avatar, Animator Controller hay clip. Có hitbox đầu/thân/tay chân, NavMeshAgent và NetworkTransform thuộc server. | Mesh nhỏ có tay chân tách rõ và rig Generic, idle, locomotion nhanh, attack, hit và death. |
| Archer | Một visual capsule cứng, vật liệu `M_EnemyArcher`. Chưa có Avatar, Animator Controller hay clip. Có hitbox đầu/thân/tay chân, NavMeshAgent và NetworkTransform thuộc server. | Rig thân trên có xương tay và socket vũ khí, idle, walk/strafe, aim, fire, hit và death. Giữ thời điểm phát hiệu ứng tracer hiện hành. |
| Brute | Một visual capsule cứng, vật liệu `M_EnemyBrute`. Chưa có Avatar, Animator Controller hay clip. Có hitbox đầu/thân/tay chân, NavMeshAgent và NetworkTransform thuộc server. | Mesh có khối trọng lượng rõ và rig Generic, idle, bước nặng, heavy attack với phần hồi, hit và death. |
| Hellfire Lord | Một visual capsule cứng, vật liệu `M_BossHellfireLord`. Chưa có Avatar, Animator Controller hay clip. Có hitbox đầu/thân/tay chân, NavMeshAgent và NetworkTransform thuộc server. | Rig Boss, idle/locomotion, telegraph cận chiến, đánh cận chiến, tấn công tầm xa, chuyển pha, hit và death. Dựng contact pose khớp cửa sổ telegraph 0,55 giây của server. |

## Điều kiện tích hợp

- Nguồn được duyệt có rest pose, hierarchy rõ, tỷ lệ mét và hướng tiến nhất quán. Giữ FBX và GUID gameplay hiện hành. Ưu tiên wrapper riêng cho visual, kiểm tra skin và Avatar trước khi tạo controller cuối.
- Clip di chuyển in-place. Dùng vận tốc local từ vị trí đã được nội suy để chọn walk, run, tiến/lùi và strafe. Giữ root motion tắt. Đo pose trên cả hai vai trò mạng.
- Đọc Downed, Revive và Death từ Health đã đồng bộ. Gắn Attack và Telegraph vào tín hiệu hiệu ứng đã được server điều khiển. Animation Event có thể phát hiệu ứng hiển thị nhưng damage và hitbox tiếp tục theo gameplay hiện hành.
- Bộ controller và clip Saiga dùng cho tay FPS. Các prefab hiện tại không có phần thân rời đủ cho walk, strafe hoặc downed bằng pivot. Một animation xoay capsule không kiểm chứng được skeletal animation.
- Visual QA cần footage Unity Player cho từng clip, hai góc quan sát mạng và số Animator hoạt động khi nhiều quái cùng xuất hiện. So sánh main thread, animation evaluation, GPU, GC và hitch với build PR #14.

## Bàn giao Blender → FBX → Unity

1. Dựng skin và rig trên bản nguồn Blender riêng đã được duyệt. Chốt bind pose và trục tiến trước khi tạo clip. Tách tên action và giữ clip locomotion in-place.
2. Xuất riêng mesh và xương deform cùng clip đã bake. Đối chiếu scale thực tế, hướng tiến, bone hierarchy và bind pose sau khi Unity import. Dùng Humanoid khi xương Player map được sang Avatar người. Dùng Generic với root bone rõ ràng cho sinh vật có hình thái riêng.
3. Kiểm tra số xương và skin weights trong `SkinnedMeshRenderer`. Dùng Avatar chung cho các FBX clip có cùng cấu trúc xương. Gắn lại material URP từ texture nguồn, kiểm tra normal và emission sau import.
4. Đặt visual prefab dưới root gameplay. Với Player, đặt dưới nhánh visual chỉ hiện trên máy quan sát. Gắn `CharacterAnimationPresentation` ở root với `Health`, trỏ `_rig` vào Animator của child. Chọn `_referenceSpeed` theo tốc độ bước chuẩn của clip. Không thêm NetworkObject hoặc NetworkAnimator cho visual.

- [Unity · Humanoid Avatar và clip FBX](https://docs.unity3d.com/Manual/ConfiguringtheAvatar.html)
- [Unity · Generic Animation](https://docs.unity.com/en-us/engine/6000.6/manual/assets-and-media/asset-types/models/importing/generic-animations)
- [Blender · FBX](https://docs.blender.org/manual/en/4.5/addons/import_export/scene_fbx.html)

## Tham số Animator

| Kiểu | Tham số | Chức năng |
|---|---|---|
| Float | `MoveX`, `MoveY`, `MoveSpeed` | Vận tốc ngang local theo tốc độ bước chuẩn. `MoveX` là strafe, `MoveY` là tiến/lùi, `MoveSpeed` là độ lớn. |
| Bool | `Downed`, `Dead` | Lấy từ Health đã đồng bộ. Ưu tiên `Dead` trước `Downed` trong controller. |
| Trigger | `Attack`, `Hit`, `Revive` | Đánh hoặc bắn đã được xác nhận, mất máu từ Health, và chuyển thoát Downed. |
| Trigger, Float | `Telegraph`, `Windup` | Cảnh báo Boss. Dùng `Windup` để khớp contact pose với lịch 0,55 giây đã có. |
| Trigger | `PhaseChange` | Tín hiệu Boss bắt đầu chuyển pha. |

Giữ các tham số trong controller, kể cả khi loại nhân vật không dùng trạng thái tương ứng. Transition từ Dead phải giữ pose chết cho đến khi đối tượng despawn. Với Archer, nhịp ngắm phải nối mượt với thời điểm phát tracer hiện tại. Khi có rig production, kiểm tra blend tree theo hướng, trượt chân, pose khi tái xuất hiện trong camera và timing trên Host/Client real input trước khi duyệt.

## Smoke test kỹ thuật

Đặt `HELLFIRE_QA_BUILD_CHARACTER_RIG=1` khi chạy `Hellfire.EditorTools.PhaseOneIntegrationChecks.VerifyAndBuild`. Chạy macOS Development player với `-hfPhase1Host -hfVfxSolo` và `HELLFIRE_QA_CHARACTER_RIG=1`. Có thể đặt `HELLFIRE_QA_CHARACTER_RIG_FRAMES` để lưu frame của clip locomotion trong gameplay. Fixture chỉ xuất hiện trong build QA được yêu cầu. Test xác nhận input di chuyển đưa Animator vào clip Run, xương skinned đổi góc local, tín hiệu tấn công đưa Animator vào clip Fire và root motion tắt.
