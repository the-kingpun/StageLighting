# StageLighting
Stage lights for atmospheric and architectural lighting in Valheim: wash a wall with color, pick out
a statue, or send beams through the mist. Every light can be aimed and has its own settings, which
are saved with the world.

## Installing
Use a mod manager, or put `StageLighting.dll` in `BepInEx/plugins`. Needs
[BepInExPack Valheim](https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/) and
[Jötunn](https://thunderstore.io/c/valheim/p/ValheimModding/Jotunn/).

In multiplayer, the server and every player need the mod.

## Placing a light
The Par Can Light is in the hammer menu under Lighting. It costs 1 Bronze and 2 Resin and needs a
workbench nearby.

It mounts by its back: to the side of a piece, standing on top or hanging underneath, whichever
surface you place it on. The game's snap keys (Q and E by default) choose the mount by hand.

## Aiming
Put the hammer away, look at the light and press Use (E). The view moves to the light, and a red
laser shows where it points. Hold Shift to snap to 0, 26, 45 and 90 degrees. Press Use or Escape
when done.

## Settings
Look at the light and press Shift+Use. Changes show right away.

| Setting | What it does |
| --- | --- |
| Color mode | Mix red, green, blue, white and amber, or enter a hex value |
| Master dimmer | Overall brightness |
| Strobe type, Speed | Strobe, Pulse Down or Pulse Up, in beats per minute. Lights with the same speed stay in step |
| Beam distance, Cone angle | How far and how wide the light reaches |
| Light beam feathering | 0 for a sharp edge, 100 for a diffuse one |
| Beam visibility | How strongly the beam shows in the air. 0 lights surfaces only |
| React to fog | Stronger beams in thick weather, fainter ones in clear air |
| Link group | Lights with the same number share all settings except position and aim |
| Copy, Paste | Copies the settings to another light. With Include position, its aim too |

### Link groups
Enter a number from 1 to 9999. Changing one light then changes every light in the group, wherever it
is in the world. A light that joins a group takes over the group's settings. Enter 0 to unlink it; it
keeps its settings. The number of lights in the group, including this one, shows next to the field. Everyone on a server shares the same group numbers.

## Source and bug reports
[github.com/the-kingpun/StageLighting](https://github.com/the-kingpun/StageLighting), under GPL-3.0.

## Building
Needs the .NET SDK (8 or later) and an installed copy of Valheim.

```
dotnet build src/StageLighting -c Release
```

If Valheim is not in the default folder set in `StageLighting.csproj`, set the `VALHEIM_MANAGED`
environment variable to its `valheim_Data/Managed` folder. No Unity editor is needed.

The model and icons come from `python3 tools/build_parcan.py` (needs `numpy` and `pillow`).
