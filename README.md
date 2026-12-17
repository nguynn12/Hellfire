# HELLFIRE

HELLFIRE is a first-person dark fantasy dungeon crawler for solo and cooperative play. Explore a seeded Lava or Ice dungeon, clear locked encounters, collect loot and Souls, use shops and shrines, and defeat the Hellfire Lord. Hold **E** at the boss chest to claim the reward and reveal the Ultimate Relic. From the result screen, the host can return the group to the lobby and start another run.

The integration branch includes three official maps. Choose **Independent Map** in the lobby to select Infected Excavation, Infernal Dungeon or Citadel. **Campaign** starts at the excavation and continues through the dungeon and Citadel. Operators are available in the lobby for Mine and Citadel; the procedural dungeon uses the original production loadout. **About** lists the Group 09 members and supervisor.

## Play

Use the same build on every machine. The macOS release is a standalone Unity Player. This release is validated on Apple Silicon when accompanied by its matching QA report.

- **Solo** — Select **Host**, create a room, then select **Start Solo Game** in the lobby.
- **LAN** — The host creates a room and shares their reachable IP address and game port. Each client selects **Join by IP** and enters those values. The default game port is UDP **7777**. Clients select **Ready**, then the host selects **Start Game**. If the connection fails, check that the host firewall allows incoming game traffic and that the peers can reach the same network.
- **Virtual LAN** — A third-party VPN can provide a reachable private IP address for direct connections. Connect the peers to the same VPN, then use the host's VPN IP and game port. The game uses direct IP connections. It includes no matchmaking, relay, or cloud multiplayer.

| Input | Action |
| --- | --- |
| **WASD** or arrow keys | Move |
| **Shift** | Sprint |
| **Space** | Jump |
| Mouse | Look |
| Left / right mouse | Fire / aim down sights |
| **1–4**, **R** | Select weapon / reload |
| **E**, or hold **E** when prompted | Interact / open a chest / revive a teammate |
| **Tab**, **Esc** | Dungeon map / pause or close the active modal |

## Build

1. Open the repository in Unity **6000.5.6f1** with the project-pinned URP **17.5.0**. Let Unity complete its package and asset import.
2. Open **File → Build Profiles** and select macOS. Use the enabled scenes in order: MainMenu, Lobby, Gameplay, Floor01Coop, Floor4.
3. Disable **Development Build** and build Hellfire.app to a new folder under Builds/. Keep build binaries outside Git. Windows x86-64 builds require the matching Windows Build Support module. See [the Windows submission and validation instructions](Documentation/QA/Final-Integration.md).

## Release limitations

- The performance gate remains **FAIL**. The frame-stall root cause remains **unknown**. **Settings → Graphics → Performance** is available for lower GPU load.
- Physical LAN, third-party VPN, Windows runtime, Intel Mac runtime, and a cold Metal cache require separate verification.
- The original story videos contain embedded Vietnamese captions. The campaign presents synchronized English story cards when localized footage is unavailable.
