# Hellfire Lord

Boss cuối HELLFIRE, phong cách Infernal Gothic. Prefab trước dùng capsule. Model mới dùng dáng đứng thẳng, vương miện bốn chóp, mặt nạ xương, giáp than rèn và áo tế đỏ đen. Mắt, vương miện và ấn ngực có kênh hổ phách. Hai tay để trống để đọc rõ đòn quét và động tác phóng cầu lửa.

## Nguồn và rig

- Blender dùng mét, trục đứng +Z, hướng trước −Y. Model rest cao 3,742 m. Chiều cao ở pose Idle trong Unity đo được 3,67 m.
- Mesh thân có vòng cạnh quanh cổ, vai, khuỷu, cổ tay, hông và gối. Giáp khớp, mặt nạ và vải có thể chỉnh riêng. Source có 5.440 đỉnh và 10.500 tam giác. Bản Unity dùng một SkinnedMeshRenderer, hai submesh.
- Rig 31 xương gồm root, cột sống, hai chuỗi tay/chân, bốn xương vạt áo và socket `cast_origin`. Tất cả trọng số chuẩn hóa, tối đa bốn xương ảnh hưởng. Root Motion tắt.
- URP Lit dùng atlas albedo 2048² và atlas metallic/smoothness 1024², kênh R là metallic, A là smoothness. Emission là slot riêng cho các chi tiết hổ phách. Vải và than trên mặt giáp có roughness biến thiên.

| Clip | Frame ở 60 fps | Dùng trong gameplay |
|---|---:|---|
| Idle | 1–217 | Loop, thở và nhìn nhẹ |
| Move | 1–53 | Loop, cadence theo tốc độ NavMesh |
| Telegraph | 1–34 | Dồn vai và giơ tay phải trước vùng quét |
| Sweep | 1–41 | Tiếp xúc và hồi tay sau Telegraph |
| Fireball | 1–33 | Tay trái tụ lực rồi phóng từ socket |
| Hit | 1–23 | Phản ứng ngắn ở Idle/Move |
| PhaseChange | 1–119 | Co người, gầm và mở tay |
| Death | 1–115 | Gập gối, đổ về trước và hạ giáp ngực sát sàn |

## Gameplay có sẵn

Boss dùng 800 HP cơ sở nhân hệ số người chơi. Phase 1 chạy 3,5 m/s và quét 30 raw damage, xuyên giáp 15. AI bắt đầu quét ở tầm 4 m. Vùng trúng là sphere bán kính 2,5 m, lệch 2 m về trước. Server chờ 0,55 s. Phase 2 chạy 4,5 m/s, xen kẽ cửa sổ cận chiến 6 s và tầm xa 4 s. Cầu lửa kích hoạt trong tầm 16 m, 20 raw damage, xuyên giáp 20, sphere nổ bán kính 3 m sau 0,4 s. Cooldown 1,8 s. Boss chuyển pha ở 50% HP, miễn sát thương 2 s và giữ hệ thống gọi Imp có sẵn. Phần hiệu ứng lấy tọa độ AOE từ server, thêm vòng quét mảnh và đưa cầu lửa ra từ bàn tay. Kết quả hit và HP do server quyết định. Prefab giữ ba hitbox, NavMeshAgent, NetworkObject và các liên kết Boss chest/Imp. Khi phòng dọn quái triệu hồi, Boss đã chết hoàn tất clip trong bộ đếm despawn 3 s hiện có. Cổng, rương và điều kiện Victory giữ luồng hiện tại.

## Tệp

- `Blender/Blender_Assets/Enemies/HellfireLord_Rigged_Animated.blend`
- `Assets/_Project/Art/Characters/Enemies/HellfireLord/`
- `Assets/_Project/Prefabs/EnemyBossHellfireLord.prefab`

Dựng hình và rig theo arjun988. Vật liệu, lookdev và QA theo blender-agent-skills. FBX, Generic Avatar và phục hồi vật liệu URP theo hướng dẫn CoplayDev, dùng Blender background và Unity Editor API trên môi trường QA tách biệt.
