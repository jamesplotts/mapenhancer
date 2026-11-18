# Map Enhancer 2.0.1 (local fix for Railroader 0.6.3)

Map Enhancer 2.0.0 for the 0.6 native mod loader (Nexus mod 1898), a port of Vanguard's
MIT-licensed Map Enhancer, decompiled from its DLL and patched to run on Railroader 0.6.3.
For personal use; see LICENSE (MIT, Michael Richer a.k.a. Vanguard).

0.6.3 broke it in two places, both private game internals that changed:

- `TrackObjectManager._descriptors` became a `TrackDescriptorSet`, whose switch list is the
  `Switches` property instead of the old `switches` field. Map Enhancer read it while the map
  loaded, and the resulting MissingFieldException stopped the game's own map-load handlers,
  so saves wouldn't load. Now reads `Switches`.
- `Window.InitialContentSize` is gone. The map resizer now uses the window's layout default
  size (`_layoutConfig.DefaultSize`), or its current size.

0.6.3 also builds switch descriptors for track in groups that aren't enabled yet (areas not
opened, like the Dillsboro quarry branch), which the map doesn't draw, so junction markers showed
up in empty ground. A switch now gets a marker only when at least three of its segments are in
enabled groups, and the markers are redrawn when a group is enabled or disabled.

Decompiling lost one `base.`: `MapResizer.Awake` must call `PanelResizer.Awake` (private in the
game), but came out as a bare `Awake()`, which recompiled into endless recursion and froze the
game when the map opened. Fixed to `base.Awake()`; the rebuilt IL's call and field targets were
checked against the original DLL's.

Build-only changes: `Texture2D.LoadImage` is called by reflection and the canvas culler's
frustum test is written out, because the game's Unity overloads of both take spans the .NET
Framework reference libraries can't resolve.

Build: `dotnet build src/MapEnhancer.csproj -c Release`, then copy
`src/bin/Release/net472/MapEnhancer.dll` over the one in `Mods/MapEnhancer/`.
