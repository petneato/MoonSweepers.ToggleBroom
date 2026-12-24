# Moon Sweepers Toggle Broom

A Windows BepInEx 6 IL2CPP plugin for Moon Sweepers. Toggle forward walking, vehicle throttle, on-foot sweeping, or steering along a swept edge. The plugin requests background updates so the toggles can stay on when you switch windows. It applies movement and sweep state inside the game and sends no mouse clicks or keystrokes to other apps.

**Experimental.** Built against local BepInEx 6.0.0-be.791 interop assemblies with MoonSweepers.ModEngine 1.0.2.0. Back up your saves before testing.

## Install

1. Close Moon Sweepers and set up BepInEx 6 IL2CPP for Windows x64. For BepInEx build 791 and game metadata 108, install the Moon Sweepers ModEngine compatibility patcher in the same profile. Start the game once with BepInEx enabled to generate interop assemblies, then close it.
2. Download **MoonSweepers.ToggleBroom.dll** from [Releases](https://github.com/petneato/MoonSweepers.ToggleBroom/releases).
3. Place the DLL in the active BepInEx plugins directory. Replace the previous copy if updating. Launch with that loader enabled. Look for "Toggle Broom 1.3.6 ready" in its LogOutput.log.

## Controls

Open the key bindings list in Settings. Under **On Foot**, look for **Toggle Sweep** and **Toggle Walk / Drive**. Under **Driving**, look for **Edge Lock**. Select the key next to the action and press the replacement. Changes take effect as soon as you return to play. Walk and vehicle throttle share one binding. Escape cancels automation.

| Default key | Action |
| --- | --- |
| Insert | Toggle sweep |
| Delete | Toggle walking or forward throttle in the driver seat |
| Page Up | Toggle Edge Lock in a sweeping vehicle |
| Escape | Cancel the active toggles while the game is focused |
| Move backward | Cancel automatic walking or vehicle throttle |

In a vehicle, press Toggle Walk / Drive once in the driver seat to drive forward and again to release the throttle. Steer normally. Brake or reverse to cancel. Releasing throttle permits coasting. Entering or exiting a vehicle clears the previous mode. This feature does not buy or change upgrades. On foot, equip a broom and aim at dust. Enable one or both toggles before switching windows. Return to the game to stop them. Menus, typing in game, building, changing seats and some other modes can clear the toggles. A paused game cannot advance. This plugin does not unload a full broom or navigate to a station.

Restart once after installing the DLL. The game handles remapping and saving. The legacy Sweep and Walk values in `config/local.moonsweepers.togglebroom.cfg` supply initial defaults for common keys and serve as a fallback if the native input system is unavailable. To uninstall, close the game and remove the plugin DLL.

## Edge Lock

1. Turn on the vehicle's cleaning tool. Line up parallel to a strip of cleared ground with the brush slightly overlapping it. Either side works.
2. Turn off cruise and the game's autopilot. Press **Page Up** and release steering. You can keep holding W while you line up. Edge Lock looks for a boundary for up to four seconds. During the search you drive manually.
3. Once the HUD says **EDGE clean left** or **EDGE clean right**, let go of W. Edge Lock requests full throttle and boost, including through turns. You can engage it at speed. Allow room for braking.
4. Steer, brake, reverse or press **Page Up** again to take over. Manual cancellation releases the controls, so the vehicle may coast. Keep the game focused and watch the first passes.

Edge Lock checks for a continuous dust boundary and previews terrain at the centre and both wheel tracks. In full-speed mode it carries more speed through rounded dips and steady slopes. It checks for a sharp rim under either wheel and looks ahead to the next rise even at the bottom of a crater.

During each lock, Edge Lock estimates how quickly the vehicle slows under sustained braking. Strong brakes let it approach moderate terrain faster. It keeps the original braking margin for sharp rims and cliffs, and allows more distance if braking is weak. The estimate resets each time you engage Edge Lock.

At boost speed the controller also checks for rounded crests that could lift the wheels. After a brief hop it checks the landing area and holds off on boost for 0.6 seconds. More than 0.28 seconds without ground contact triggers a stop on landing.

When the boundary disappears, Edge Lock brakes immediately and scans between the previous sample rows. It looks for the same cleared side for up to 1.15 seconds while moving. If it finds the edge, it waits a quarter second before boosting again. Otherwise it stops. At the end of a pass, turn around manually and engage Edge Lock again.

A severe drop, a lost boundary or a full hopper can trigger a stop. Resume manually after a stop. Edge Lock cannot steer around every crater or detect structures, rocks and other vehicles. It cannot guarantee against a jump or rollover. The feature issues driving inputs only.

The **Edge Lock** section of the profile's `config/local.moonsweepers.togglebroom.cfg` defaults to `FullSpeed = true`. The vehicle's own upgrades and game physics determine its top speed. To use a lower cruising speed, set `FullSpeed = false` and choose a `Speed` between 2 and 8 m/s.

Edge Lock reads the vehicle's cleaning width on each scan and steers toward fresh dust on either side. The default `Overlap = 0.08` keeps 8% of that width over the previous pass on straight ground. A 2 m brush targets 16 cm of overlap and 1.84 m of fresh dust. At speed, the controller allows up to 10 cm more overlap on bends to reduce gaps. Increase `Overlap` if you see missed strips. Restart after editing the file. Key changes in the menu work immediately.

## Build

Build the plugin with a .NET SDK and the .NET 6 targeting pack.

    dotnet build ToggleBroom.csproj -c Release

For a custom installation, add `-p:Bep="D:\Games\Moon Sweepers\BepInEx"`. Use your own generated interop files. The game, mod loader and other plugins are not bundled.

## Tests

Run both standalone test suites with a .NET 8 SDK. They use simulated inputs, terrain and vehicle physics. No game installation is required.

    dotnet run --project tests/EdgeChecks.csproj -c Release
    dotnet run --project tests/KeybindChecks/KeybindChecks.csproj -c Release
