# Moon Sweepers Toggle Broom

A Windows BepInEx 6 IL2CPP plugin for Moon Sweepers. Toggle forward walking and sweeping independently. The plugin requests background updates so the toggles can stay on when you switch windows. It applies movement and sweep state inside the game and sends no mouse clicks or keystrokes to other apps.

**Experimental.** Built against local BepInEx 6.0.0-be.791 interop assemblies. Toggle logic tested separately. Gameplay, background behavior and compatibility with newer game builds remain unverified. Back up your saves before testing.

## Install

1. Close Moon Sweepers and set up BepInEx 6 IL2CPP for Windows x64. Start the game once with BepInEx enabled to generate interop assemblies, then close it.
2. Download **MoonSweepers.ToggleBroom.dll** from [Releases](https://github.com/petneato/MoonSweepers.ToggleBroom/releases).
3. Place the DLL in the active BepInEx plugins directory. Launch with that loader enabled. Look for "Toggle Broom loaded" in its LogOutput.log.

## Controls

| Key | Action |
| --- | --- |
| Insert | Toggle sweep |
| Delete | Toggle walk |
| Escape | Stop both while the game is focused |
| Move backward | Cancel automatic walking |

Equip a broom and aim at dust. Enable one or both toggles before switching windows. Return to the game to stop them. Menus, typing in game, building, riding and some other modes can clear the toggles. A paused game cannot advance. This plugin does not unload a full broom or navigate to a station.

Change Sweep and Walk in config/local.moonsweepers.togglebroom.cfg after first launch using decimal Windows virtual-key codes. Restart after editing. To uninstall, close the game and remove the plugin DLL.

## Build

With a .NET SDK and the .NET 6 targeting pack installed, run:

    dotnet build ToggleBroom.csproj -c Release

For a custom installation, add `-p:Bep="D:\Games\Moon Sweepers\BepInEx"`. Use your own generated interop files. The game, mod loader and other plugins are not bundled.
