# StageLighting
Valheim mod that adds configurable stage lights for atmospheric and architectural lighting.

Early development. There is one light so far, the Par Can: 1 Bronze and 2 Resin near a workbench,
under Lighting in the hammer menu.

To aim it, put the hammer away, look at the light and press Use. The view moves to the light, and a
red laser shows where it points. Hold Shift to snap to 0, 26, 45 and 90 degrees. Press Use or Escape
when done.
 Everyone on a server needs the mod.
Requires [Jötunn](https://thunderstore.io/c/valheim/p/ValheimModding/Jotunn/).

## Building
Needs the .NET SDK (8 or later) and an installed copy of Valheim.

```
dotnet build src/StageLighting -c Release
```

If Valheim is not in the default folder set in `StageLighting.csproj`, set the `VALHEIM_MANAGED`
environment variable to its `valheim_Data/Managed` folder. No Unity editor is needed.

The model and icons come from `python3 tools/build_parcan.py` (needs `numpy` and `pillow`).
