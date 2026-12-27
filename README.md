# Map Enhancer

**Download:** [railroadermods.com/mod/mapenhancer](https://railroadermods.com/mod/mapenhancer) (virus-scanned releases), or install and keep it updated with the [Switchyard mod manager](https://github.com/jamesplotts/switchyard).

Source: https://github.com/jamesplotts/mapenhancer
Download: https://github.com/jamesplotts/mapenhancer/releases

Vanguard's Map Enhancer for Railroader, kept working on Railroader 0.6.3. This is the MIT-licensed Map Enhancer (2.0.0, the port to the game's 0.6 mod loader), with fixes for the changes in 0.6.3. The mod is Vanguard's work; the 0.6.3 fixes are by jamesplotts.

It isn't Reaper8f's Map Enhancer 2.0.17, which is a separate branch under its own, closed licence. Nothing here comes from it.

## What it does

All of it is set in the mod's settings window, as in 2.0.0:

- A resizable map window, with wider zoom limits, right-click to jump the camera, and Ctrl+left-click to center the map on any point.
- Track colored by type (mainline, branch, industrial, passenger), with unavailable and unreachable track marked, and industry areas shaded.
- Junction markers on switches, turntable circles you can click to turn the turntable, and road crossing markers.
- The grade under the pointer, and an optional grade color overlay.
- Train details on hover: crew, cars and tons, fuel, cargo, destinations, and a tooltip for each car.
- Car flares, and optional modded spawn points.

## Changes

- **2.4.0**:
  - Ctrl+left-click anywhere on the map to center the map display on the clicked coordinate (clears follow target and zoom inertia; passes through normally when picking track waypoints). Can be toggled in settings (Ctrl+F8 -> "Ctrl+Left-Click Map to Center", on by default).
- **2.3.1**:
  - When Map Tabs is active on the map window, automatically shifts Map Enhancer's top overlays (grade tooltip, train tooltip, and top-right map settings panel) down below the tab strip so they don't overlap.
- **2.3.0**:
  - Right-click anywhere on the map to jump the camera to that point (loads terrain/track at the destination and keeps your first-person engineer in place if you were in a cab). Can be toggled in settings (Ctrl+F8 -> "Right-Click Map to Jump Camera", on by default).
- **2.2.0**:
  - Turntables show on the map again: a circle over each pit, as wide as the bridge, with the map's bridge track across it. They were looked for once at startup, before the game builds its turntables, so none were found; now they come from the track itself and are checked each time the map opens.
  - The bridge line turns on the map with the turntable, whether it's turned from the map or by its lever.
  - A plain click on a turntable's circle turns it to the next track clockwise. Alt+click goes the other way, Shift+click turns it 180°. (Ctrl+click was needed before, and a plain click did nothing.)
- **2.1.0** (for Railroader 0.6.3):
  - Saves load again. 0.6.3 changed how the game stores its switches (`TrackObjectManager._descriptors` became a `TrackDescriptorSet`), and the map-load error stopped the game's own map-load handlers, so saves wouldn't load. Map Enhancer reads the new `Switches` list.
  - The map window resizes again. 0.6.3 removed `Window.InitialContentSize`; the resizer uses the window's default layout size instead.
  - No junction markers in empty ground. 0.6.3 lists switches on track that hasn't been opened yet (like the Dillsboro quarry branch), which the map doesn't draw. A switch now gets a marker only when its track is open, and the markers update when an area opens.
  - New identifier `jamesplotts/map-enhancer`, so it's a separate pack from 2.0.0.
- **2.0.0:** the port of Vanguard's Map Enhancer to the 0.6 mod loader.

## Install

1. In Railroader, turn on **Preferences > Features > Experimental > Allow Unsafe DLL Mods**, then restart the game.
2. Remove any other Map Enhancer from `Documents\Railroader\Mods\` first. Only one can be enabled at a time.
3. Unzip `MapEnhancer_<version>.zip` into `Documents\Railroader\Mods\`. You should end up with `Mods\MapEnhancer\` holding `Info.json`, `MapEnhancer.dll`, `0Harmony.dll` and the images.
   - On Linux with Proton, that's the same folder inside the game's prefix: `steamapps/compatdata/1683150/pfx/drive_c/users/steamuser/Documents/Railroader/Mods/`.
4. On the main menu, open **Mods** and enable Map Enhancer.

Your settings carry over from 2.0.0: they're kept in `Documents\Railroader\ModSettings\map-enhancer.json`.

## Build

You need the .NET SDK (6 or later) and the game installed. The project compiles against the game's own DLLs, and none of them are committed.

```sh
cp Paths.user.example Paths.user   # then set GameDir (and ModsDir) for your machine
dotnet build src/MapEnhancer.csproj              # Debug: copies the mod to ModsDir/MapEnhancer
dotnet build src/MapEnhancer.csproj -c Release   # writes bin/MapEnhancer_<version>.zip
```

The game only loads a rebuilt DLL after a restart. The version number is set in `src/MapEnhancer.csproj`.

### About the source

Map Enhancer 2.0.0's source wasn't published with it, so this source was recovered by decompiling its DLL (the first commit, unchanged apart from the project file), then fixed. MIT allows that. Two things in it come from decompiling rather than design:

- `MapResizer.Awake` must call `base.Awake()`. The decompiler dropped the `base.`, which recompiled into endless recursion and froze the game when the map opened. After fixing it, the rebuilt DLL's call and field targets were checked against the original's.
- `Texture2D.LoadImage` is called by reflection, and the canvas culler's frustum test is written out by hand, because the game's Unity overloads of both take spans that the .NET Framework reference libraries can't resolve.

The game's private members are read through `BepInEx.AssemblyPublicizer`. Members starting with `_` aren't meant for mods and can change in any game update; when one does, the mod gets fixed then.

## License

MIT, copyright (c) 2023 Michael Richer a.k.a. Vanguard; see `LICENSE`. Harmony (`0Harmony.dll`, 2.3.6) is MIT-licensed, by Andreas Pardeike; see `THIRD-PARTY-NOTICES.txt`.
