# HELLFIRE — Group 09

Unity 6000.5.6f1. The team release is based on Benz's `codex/hellfire-minimap` at `4a821e1`. The production art and stabilization changes are drawn from `0915413`.

- **Solo Campaign** starts the original Mine story. The campaign continues through Floor02 and Citadel.
- **Host Game** opens the Lobby. Cycle **Select Floor** to **Infernal Dungeon** for the separate procedural Lava/Ice map. Start with one player or have peers join by IP and mark Ready. The default host transport port is UDP 7777.
- **About** lists the members and supervisor. A bundled SIL OFL fallback provides the missing name glyphs.
- The original story videos and Floor03 remain in the project.

## Windows x86-64

Open the integration branch in Unity 6000.5.6f1 with **Windows Build Support (Mono)**. Run **Hellfire → Build → Windows Team Release**. Unity writes a standalone to `Builds/HELLFIRE_Nhom09_Windows/Hellfire.exe`. The equivalent batch method is `-executeMethod Hellfire.EditorTools.TeamReleaseBuild.Windows`. Use `HELLFIRE_SUBMISSION_OUTPUT` to select a new absolute executable path.

Test the executable on Windows, then zip the entire `HELLFIRE_Nhom09_Windows` folder. Include the executable, its data directory, UnityPlayer.dll and the other generated runtime files. The older ZIP pointers under `Releases/` identify prior Benz builds.
