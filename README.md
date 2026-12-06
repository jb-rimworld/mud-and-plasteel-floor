# Mud and Plasteel Floor

Source: https://github.com/jb-rimworld/mud-and-plasteel-floor (MIT, see `LICENSE`).

A small RimWorld mod with two floors (`juliusberger00.mudandplasteelfloor`).

- **Mud**: builds on any walkable terrain for 1 hay per cell. Hostile pawns cross it at 40 % speed by default; your own colonists are not slowed. The enemy speed is a slider (1 % to 500 %), and a toggle makes mud slow everyone.
- **Plasteel floor**: a calm stone tile in the vanilla stone colours with a thin plasteel inlay (since 1.2, 1.7 only) (10 stone blocks + 5 plasteel per cell, construction 6; no research needed by default since 1.3 on 1.7, the setting "Require research" brings Stonecutting back). 150 % movement speed, Cleanliness 1.2 and Beauty 5 by default, each with a slider. Counts as a fine floor for Royalty room requirements. One Architect button for all stone types.

Built and tested on RimWorld 1.7. The 1.6 build is the last 1.0 version (including its old textures), best effort and untested since.

Requires [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077). No other dependency.

## Layout

| Folder | What |
|---|---|
| `Common/` | defs, translations (English, German) and textures for 1.7 |
| `1.7/` | the 1.7 assembly; `1.7/Odyssey` holds the vacstone floor text |
| `1.6/` | frozen 1.6 state (`1.6/Root` + `1.6`), see `Source/Frozen16.sha256` |
| `Source/` | C# source |

## Build

```sh
export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet"
dotnet build -c Release Source/MudAndPlasteelFloor/MudAndPlasteelFloor.csproj
```

## Licence

MIT, see `LICENSE`.

<!-- github-only:start · shown on GitHub only; the release tools strip this block from the Workshop package -->
## Support

[![Like the mods? Feed the modder.](https://mods.jberger.de/kofi.png)](https://ko-fi.com/jbmods)

The mods are free and stay free. The tip jar is optional: [ko-fi.com/jbmods](https://ko-fi.com/jbmods). Missing a feature or a whole mod? [Commissions are open](https://ko-fi.com/jbmods/commissions), and whatever gets built is released for everyone.
<!-- github-only:end -->
