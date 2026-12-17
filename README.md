# Control Company Remake

Take over monsters in Lethal Company. As host, you can leave your character, move around as a ghost, and spawn a monster to control. Supported monsters can stay in the round under their own AI when you leave them.

Only the host needs the mod. Voice chat stays with your character.

## Install

Use a Lethal Company profile with BepInEx 5. Disable the original **ControlCompany** and **SpawnedEnemiesFix** in that profile. The Remake registers spawned enemies itself.

Build the DLL, copy `ControlCompanyRemake.dll` into `BepInEx/plugins/ControlCompanyRemake/`, and select **Start modded** in r2modman. Look for `Completed initialization.` in `BepInEx/LogOutput.log`.

## Controls

Host a game and land on a moon. The HUD shows the shortcuts for your current mode.

| Mode | Key | Action |
| --- | --- | --- |
| Player | F1 | Enter Ghost mode near the selected player. |
| Player | O / P | Select the previous or next player. |
| Player, extended | 8 / 9 | Return to the ship with your items / teleport inside the main entrance. |
| Ghost | F1–F12 | Spawn and control the enemy listed next to that key. |
| Ghost | O / P | Change enemy page. |
| Ghost | Page Up | Cycle through Auto, Interior, and Exterior. |
| Ghost or Monster | E | Open a nearby door. |
| Ghost | Esc | Return to your character. |
| Monster | Left / right click | Use the abilities shown on the HUD. |
| Monster | F1 | Switch between manual control and AI. |
| Monster | Hold right Alt | Lock monster rotation. |
| Monster | L | Toggle the camera light. |
| Monster | Esc | Return to Ghost mode and remove the spawned monster if alive. |
| Monster | Shift+Esc | Exit to Ghost mode and leave the monster in the round when **Leave with AI** is shown. |
| Ghost or Monster | Hold left Alt | Listen from your character while they're alive. |
| Any | Ctrl+Insert | Open shortcut settings. |
| Any | 0 | Toggle the extended enemy catalog. |
| Any | U | Show or hide the HUD. |

Movement and sprint use your Lethal Company bindings. In Ghost mode, **Auto** follows your current area. **Interior** and **Exterior** choose which enemies to list. The HUD shows the actual spawn area.

Press **0** to browse enemies from every moon. Both catalogs work indoors and outdoors without enabling individual enemies. Cross-area spawns need navigable ground near the ghost and stay under manual control. Press **Esc** to remove them. Some enemies still depend on native terrain, nests or other game logic. The Company Monster remains at its desk.

To keep a supported monster in the round, press **F1** in Monster mode to hand control to the AI, then **Shift+Esc**. If the handoff is unavailable, the HUD explains why. Returning to Ghost mode keeps your catalog page.

## Build

Run `dotnet build ControlCompanyRemake.sln -c Release` with the .NET 8 SDK. The build uses the managed assemblies from your Lethal Company install and the core assemblies from BepInEx 5. By default, it looks in the Linux Steam install and the r2modman `Default` profile.

If your game or profile is elsewhere, pass both directories.

```sh
dotnet build ControlCompanyRemake.sln -c Release \
  -p:GameManagedDir="/path/to/Lethal Company_Data/Managed" \
  -p:BepInExCoreDir="/path/to/profile/BepInEx/core"
```

The DLL is written to `src/ControlCompanyRemake/bin/Release/net48/ControlCompanyRemake.dll`.

## Testing

BepInEx loaded an earlier 0.2.0 build. The latest input and HUD changes still need an in-round check. Enemy movement and AI handoff still need to be checked from a guest running the base game. Ghost Girl control is a known issue.

## Credits

Based on ControlCompany 1.3.3, recovered from the original plugin DLL with ILSpy. The enemy registration fix comes from atomicjuno's SpawnedEnemiesFix. [ControlCompany](https://github.com/ControlCompany/ControlCompany) · [SpawnedEnemiesFix](https://thunderstore.io/c/lethal-company/p/atomicjuno/SpawnedEnemiesFix/)
