# StageLighting
Valheim mod that adds configurable stage lights for atmospheric and architectural lighting.

Early development. Version 0.1.0 adds one fixed light, the Par Can: 1 Bronze and 2 Resin near a
workbench, under Lighting in the hammer menu. Everyone on a server needs the mod.
Requires [Jötunn](https://thunderstore.io/c/valheim/p/ValheimModding/Jotunn/).

## Building
Needs the .NET SDK (8 or later) and an installed copy of Valheim.

```
dotnet build src/StageLighting -c Release
```

If Valheim is not in the default folder set in `StageLighting.csproj`, set the `VALHEIM_MANAGED`
environment variable to its `valheim_Data/Managed` folder. No Unity editor is needed.

The model and icons come from `python3 tools/build_parcan.py` (needs `numpy` and `pillow`).
