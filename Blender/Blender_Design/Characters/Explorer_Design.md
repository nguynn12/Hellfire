# Dungeon Explorer

Explorer is the shared, third-person player character for HELLFIRE. The short split coat, visible face, goggles and small backpack identify the explorer at a distance. The armband uses the existing player identity colour.

- Source: `Blender/Blender_Assets/Characters/Explorer_Rigged_Animated.blend`
- Units: metres. Exported height: approximately 1.79 m.
- Mesh: 5,344 vertices, 10,384 triangles, baked UV atlas and 2 material slots. The Blender source retains editable objects.
- Rig: 31 bones, Generic Avatar. Skin weights are normalized with at most four influences per vertex. The root stays in place, and Unity root motion is disabled.
- Clips: 20 skeletal actions. Lower body covers Idle, four walk directions, three sprint directions, Jump, Hit, DownStart, Downed, Revive and Death. The masked upper layer has Ready, Fire and Reload actions for pistols and long guns.
- Unity integration: `PlayerWorldPresentation` drives the remote rig. The existing owner camera, FPS rig and colliders remain in their original hierarchy. The server still decides hit results; the presentation reuses the accepted shot event. Aim, equipment, reload and locomotion flags update at most 12 times per second.
- Held weapons use reduced FBX meshes derived from the existing Pistol, SMG, Shotgun and Rifle assets, with their UVs and materials. Their meshes, muzzle and support points are calibrated on the Player prefab. The separate FPS viewmodels continue to use their original assets.
