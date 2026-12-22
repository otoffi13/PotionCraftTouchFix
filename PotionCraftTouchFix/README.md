# Potion Craft Touch Fix 1.0.0

A BepInEx 5 plugin that fixes touchscreen input in Potion Craft: touching the screen moves the cursor, but the game never registers a click.


## Requirements
- .NET SDK 6 or newer (https://dotnet.microsoft.com/download), with the `dotnet` command available in PATH
- BepInEx 5 (64-bit, Mono) installed in the game folder (`BepInEx\core\BepInEx.dll` must exist)
- Internet access for the first build (downloads the .NET Framework reference assemblies package)

## Building
1. Extract or clone the project.
2. Run `build.bat` (default Steam path) or `build.bat "D:\Games\Potion Craft"`.
   Manually: `dotnet build -c Release -p:GameDir="PATH\TO\Potion Craft"`
3. Output: `bin\PotionCraftTouchFix.dll`. If the `BepInEx\plugins` folder exists,
   the file is copied there automatically.

The project references libraries from the game folder (`Potion Craft_Data\Managed` and `BepInEx\core`), which is why the game and BepInEx must be installed to build it. Game files are not included in this repository.

## Installation
- Remove any older version of the plugin from `BepInEx\plugins` so that two copies are not loaded at once.
- Start the game and check the log. You should see `Potion Craft Touch Fix 1.0.0 starting`
  and a line listing `Mouse.current` and `Touchscreen.current`.

## Configuration
After the first launch, `BepInEx\config\pl.potioncraft.touchfix.cfg` is created:
- `Enabled` - turns the fix on/off
- `VerboseLogging` - logs every touch and the reason it was released (set to `true` for diagnostics)
- `BlockSystemMouseWhileTouching` - drops emulated system mouse events that would release a held item while the finger is moving
- `DisableWindowsPressAndHold` - disables the Windows "press and hold = right click" gesture, which can interrupt dragging

## How it works
The game has only the new Input System enabled, so `UnityEngine.Input` throws an exception
and touches are not converted into clicks. The plugin reads `Touchscreen.current.primaryTouch`
and injects the left button state and position into `Mouse.current`.

## Troubleshooting
- No `Touchscreen.current` in the log: the system is not reporting a touchscreen to Unity.
- Two clicks per touch: the game partly handles touch by itself; set `Enabled=false`
  and send the log.
- Build error about a missing type: add a reference in the `.csproj` to the missing
  library from `Potion Craft_Data\Managed` (e.g. `Unity.Collections.dll`).

## Release package (Nexus Mods)
Run `make_release.bat`. It builds the mod and creates `release\PotionCraftTouchFix-1.0.0.zip`
(structure `BepInEx\plugins\PotionCraftTouchFix.dll` + `README.txt`).

## AI disclosure
The source code of this plugin was written with the help of Claude (Anthropic's AI assistant). The author directed the work, tested every build on a real touchscreen and supplied logs that guided each fix.
