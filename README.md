# PK Custom Skin Loader 4.2

Custom skins for **Prehistoric Kingdom** — made in your favourite art program, edited live in game.
By MosheFarran (Moshepit).

## What it does
- **Custom skins for any species**: diffuse, pattern, normal, fur, infant textures, iridescence, nursery card and portrait.
- **In-game skin panel (F6)**: browse skins, change their settings with sliders, create new skins, switch them on/off.
- **Fur for everyone**: change fur length, give bald dinosaurs fuzz or a whole winter coat, or make fuzzy ones bald.
- **Coats that follow the weather**: thicker coats in cold habitats, in winter and on snowy maps, and a light winter fuzz on
  bald dinosaurs (hand-painted for several species).
- **Mating season colours**: males get a little brighter in the mating season.
- **Skin cards made for you**: skins without a card get a close-up from the nursery preview.
- **Individual animals**: give one animal its own coat — and its babies inherit a mix of both parents' looks.
- **Vanilla skins** can get fur, droop and shimmer tweaks too (only in your game; game files stay untouched).
- **Save-safe**: skins keep their slot forever, removed skins never break saves, and there's a safe uninstall option.
- Live reload (F5), automatic texture compression, works alongside Tyrant.
- **Works with other mods**: other mods can add their own sections to the F6 panel. For example, **Unclamped Skin Colors** 1.1+ (on Nexus Mods) adds live hue / saturation / value editing for any animal.

## Made with AI assistance
In the spirit of transparency: this mod was made with the help of AI. The earlier versions were built by MosheFarran
(Moshepit) together with Google's Gemini; version 4 was developed with Claude (by Anthropic). The AI wrote the code and
documentation and helped research how the game works. Moshepit came up with the features, guided the work, read and
checked the code along the way, and tested everything in game.

## Requirements
- Prehistoric Kingdom (tested on 1.17.123)
- **MelonLoader 0.7.x** installed in the game

## Install
Download the zip from the Releases page (or Nexus).
1. Copy the `Mods` folder from the zip into your game folder
   (`...\steamapps\common\Prehistoric Kingdom\`), so you get `Mods\PKCustomSkinLoader.dll`, `Mods\Skins\` and
   `Mods\WinterFuzz\`.
2. Start the game. The MelonLoader console shows `PK Custom Skin Loader 4.2.0` and `[Compat] All … hooks OK`.

### Updating from 4.0 / 4.1
Replace `Mods\PKCustomSkinLoader.dll` and add the `Mods\WinterFuzz` folder. Nothing else changes; your skins, numbers
and saves stay as they are.

### Updating from an older version (v3 / test builds)
- **Install v4 before you remove or rename any skins** — v4 takes over your existing skin numbers so saves keep working.
- Delete the old DLL (for example `Mods\PKSkinLoaderV1.02.dll`). If you forget, v4 switches the old copy off and
  tells you in the console which file to delete.
- Old flat-file skins (`Mods\Skins\Species_Name.png`) keep working.

## Keys
| Key | |
|---|---|
| **F6** | Skin panel |
| **F5** | Reload skins (after editing a PNG or skin.json) |
| F8 | Write a report of all species and skins (for skin makers) |
| F9 | Export vanilla textures as templates (for skin makers) |

Keys and options are in `UserData\MelonPreferences.cfg` under `[PKSkinLoader]` (they appear the first time you start the game with the mod).

## Weather coats and mating colours
- **Seasonal coat** (`ClimateCoats`, `ClimateCoatStrength`, `MapClimate`): the coat follows the habitat's plants, the
  map's own seasons, its climate and its average temperature for the time of year. The F6 panel's Coat line shows why an animal's coat is the way it is.
  Switch it off for one animal, one skin, or everywhere.
- **Winter fuzz** (`WinterFuzz`, `WinterFuzzLength`): bald species get a light fuzz in the cold. Paint your own map:
  F6 > a skin > Seasonal coat > export the winter fuzz map, paint it (white = fuzz, black = bare) and use it with
  "Use my fur map". Your maps go to `UserData\PKSkinLoader\WinterFuzz\` and win over the ones in `Mods\WinterFuzz\`.
- **Old age** (`OldAgeLook`, `OldAgeStrength`): old animals fade a little and their muzzles turn grey, in four steps.
- **Mating season colours** (`MatingDisplay`, `MatingDisplayStrength`, `MatingDisplayWho`, `MatingDisplayChannels`):
  only how animals look - nothing is saved.

## Making skins
See **SKIN-GUIDE.md**. The quickest way: press **F6**, open the **New skin** tab, pick a species and a vanilla skin to start from,
paint the diffuse it opens, press F5.
Try the examples: rename `Mods\Skins\_Example Pack` to `Example Pack`.

## Uninstalling (important!)
Saves remember skins by number. Without the mod, the game can't load an animal wearing a custom skin.
1. In `UserData\MelonPreferences.cfg` set `PrepareForUninstall = true`.
2. Load each save you want to keep, wait for the `[Uninstall]` message in the console, then **save**.
3. Let eggs hatch (or cancel them) and clear the nursery queue first — those aren't converted.
4. Quit and delete `Mods\PKCustomSkinLoader.dll`.

## After a game update
Check the `[Compat]` line in the console when the game starts. If a hook failed, that feature switches off and the rest
keeps working; a red line means save protection is reduced — don't overwrite important saves until the mod is updated.

## For developers: building from source
The mod is a MelonLoader mod (C#, .NET Framework 4.8 project, MelonLoader's net35 libraries).
1. Install Prehistoric Kingdom and MelonLoader 0.7.x, start the game once.
2. Open `PKSkinLoaderv1.02.slnx` in Visual Studio 2022.
3. If your game isn't in `D:\Steam Games\steamapps\common\Prehistoric Kingdom`, set `<GameDir>` at the top of
   `PKSkinLoaderV1.02/PKSkinLoaderV1.02.csproj` (or build with `/p:GameDir="C:\...\Prehistoric Kingdom"`).
   References point at the game's own DLLs; nothing from the game is in this repository.
4. Build. The DLL is `bin\<Configuration>\PKCustomSkinLoader.dll`; when the game folder exists it's also copied to
   its `Mods` folder automatically (close the game first).

### What the code does (where to look)
| File | |
|---|---|
| `SkinModBase.cs` | Entry point, settings, F5 reload, duplicate-install guard |
| `Safety.cs` | Applies every Harmony hook separately (game-update check), prepare-for-uninstall |
| `SkinSources.cs` | Reads `Mods/Skins` (folders, packs, skin.json, flat files) |
| `SkinRegistry.cs` | Permanent skin slot numbers (`skin-registry.json`) |
| `SkinInjector.cs` | Adds skins to the game's species data before saves load |
| `SkinApplier.cs` | Loads textures and applies them to animals (MaterialPropertyBlocks), fur, patterns |
| `Patches.cs` | Harmony hooks into the game |
| `NurseryUI.cs` | Nursery skin cards and preview |
| `SkinPanel*.cs` | The F6 panel, vanilla tweaks, individual animals and inheritance |
| `PanelApi.cs` | Lets other mods add sections to the F6 panel (see below) |
| `SkinDumper.cs` | F8 report and F9 template export |
| `AutoCards.cs` | Nursery cards made from the preview camera |
| `ClimateCoats.cs`, `ColdFuzz.cs` | Seasonal / climate coats; winter fuzz maps for bald species |
| `FurMaps.cs` | Fur map export / import |
| `MatingColours.cs` | Mating season colours |
| `Ageing.cs`, `AgeBake.cs` | Old age: faded coats and grey muzzles |
| `Bloodlines.cs` | Working together with Creative Bloodlines |

### Adding your own section to the F6 panel (for other mod makers)
`PKSkinLoader.PanelApi.AddAnimalSection(id, (builder, animal) => { ... })` adds a section to Animal mode for the selected
park animal; `AddSkinSection` adds one under a skin's settings. The `PanelBuilder` you get has `Section`, `Text`,
`Slider`, `Button`, `Buttons`, `Choice`, `Row` and `RowButton`, all in the panel's own style. Keep the skin loader an
optional dependency (`[assembly: MelonOptionalDependencies("PKCustomSkinLoader")]`) and only call the API from a method
that runs when it's installed. Unclamped Skin Colors is a working example.

The mod only reads and writes files inside the game folder (`Mods/Skins`, `UserData`) and the park's save folder
(`PKSkinLoader-animals.json`). It makes no network connections.

## Files the mod writes
- `UserData\PKSkinLoader\skin-registry.json` — skin numbers. **Don't delete it.**
- `UserData\PKSkinLoader\vanilla-tweaks.json` — your vanilla skin tweaks.
- `PKSkinLoader-animals.json` inside each save folder — individual animals' looks.
- `UserData\PKSkinLoader\WinterFuzz\` — winter fuzz maps you painted.
- `UserData\PKSkinLoader\Cache` and `Dump` — safe to delete.

Please don't redistribute the game's own textures (F9 templates are for painting over, not for sharing as-is).

## License
MIT - see LICENSE. Copyright (c) 2026 MosheFarran (Moshepit).
