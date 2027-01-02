# Changelog

## 4.2.0
**Coats that follow the weather**
- **Seasonal and climate coats**: furry and fuzzy animals grow a thicker coat in cold habitats and in winter, and a thinner
  one in warm ones. It follows the habitat's plants (boreal, temperate, desert...), the map's own seasons (southern maps have
  winter in the middle of the year, some maps only have wet and dry seasons), the map's climate (snowy maps are colder) and
  its average temperature for the time of year. Switch it off per animal, per skin, or everywhere (`ClimateCoats`).
- **Winter fuzz on bald species**: in the cold, normally bald dinosaurs get a light fuzz too - not on the head, eyes, claws,
  horns, spikes or plates. Hand-painted maps for Ankylosaurus, Muttaburrasaurus, Ouranosaurus, Protoceratops,
  Psittacosaurus, Scelidosaurus and Stegosaurus come with the mod (`Mods\WinterFuzz`); the rest get an automatic map.
  Settings: `WinterFuzz`, `WinterFuzzLength`.
- **Paint your own fur maps**: buttons on skin pages export a skin's fur map (or a species' winter fuzz map) as a black-and-white
  picture with a guide, and "Use my fur map" puts your painted version in place.
- "Whole body" fur coverage uses the same careful map (no fur on eyes, horns or toes).
- **More natural automatic coats**: "Whole body" is one even, soft coat that gets shorter bit by bit towards the feet and face.
  Species with a baby fuzz map that covers the body use that map for it, at the same length as "Baby fuzz". Shells and armour
  (Peltephilus, Deinosuchus and others), plates, sails and spines stay bare, the fur lies closer to the body, and its length
  fits the animal's size. Hand-painted maps don't change.

**Mating season colours**
- During the mating season, grown-up males' colours get a little brighter and more saturated, and fade back afterwards
  (also with "Breed now"). Settings: `MatingDisplay`, `MatingDisplayStrength`, `MatingDisplayWho` (`Males` / `Both`),
  `MatingDisplayChannels`; per skin `"matingDisplay"` in skin.json. Nothing is saved: it's only how the animal looks.

**Old age**
- Old animals fade a little and get grey muzzles, chins and eye rims, in four steps from the second half of their grown-up
  life (when the game calls them seniors). Works on vanilla and custom skins. Settings: `OldAgeLook`, `OldAgeStrength`; per
  skin `"oldAge"` in skin.json, and per animal in F6 > Animal > Seasons, with buttons to give one animal a step
  whatever its age (kept with the park).
  Nothing is saved into the animal: it's only how it looks.

**Skin cards**
- Skins without a `thumbnail.png` get a close-up of the skin on the animal's side as their nursery card - like the game's
  own cards - taken the first time you look at the skin in the nursery, and again after you change its textures or
  settings. Cached in `UserData\PKSkinLoader\Cache\AutoCards`. Settings: `AutoSkinCards`, `AutoCardStyle`
  (`Closeup` or `Portrait`).

**Panel (F6)**
- **New look**, like the game's own panels: icon tabs (Skins, Animal, New skin, Problems), cards, switches, and a skin's settings
  split into small tabs (Skin, Fur, Seasons). Explanations show when you rest the mouse on something, marked with a "?" on cards.
  Names that are too long show in full the same way.
- The Animal view has tabs: Look, Seasons, plus one per mod that adds a section (Name, Breeding, Colour...). Smoother scrolling.
- Works with **Creative Bloodlines**: F6 steps aside while its Appearance Genetics or Family Tree window is open, and there
  are buttons for them in F6 > Animal.
- For mod makers: PanelApi version 4 (text fields, tabs).

**Fixes**
- Works with Update 18 (game 1.18).
- Tarbosaurus baby fuzz, Pachycephalosaurus fur, the name box in the panel.

Your skins, slot numbers and saves work exactly as before. Replace the DLL and add the `Mods\WinterFuzz` folder.

## 4.1.1
- **Fixed with Tyrant**: when Tyrant has skins installed, the nursery skin cards showed up empty. Both mods were making
  the skin row scrollable at the same time; now Tyrant's scrolling is left alone when it's active.
- The settings (including `PrepareForUninstall`) are now written to `UserData\MelonPreferences.cfg` the first time the
  game starts, instead of only after quitting once.
- Nothing else changed. Just replace the DLL.

## 4.1.0
- **Works with other mods**: other mods can now add their own sections to the skin panel (F6), in the panel's own style.
  First one: **Unclamped Skin Colors 1.1** adds a Colour section to Animal mode - change any animal's hue, saturation
  and value live, with per-skin limits.
- For mod makers: `PKSkinLoader.PanelApi` (animal and skin sections, sliders with custom labels, small row buttons,
  redraw, toasts, refreshing an animal). See README.
- Nothing else changed: skins, slot numbers and saves work exactly as in 4.0. Just replace the DLL.

## 4.0.0
A full rewrite of the skin loader, made with the help of AI (Claude by Anthropic; earlier versions with Gemini) - see README.

**Skins**
- Every texture slot: diffuse, normal, extra, pattern, fur, all infant versions, iridescence mask and gradient,
  male/female versions, nursery card (`thumbnail.png`) and info-panel portrait (`portrait.png`).
- Skin folders (`Mods\Skins\<Species>\<Skin>\`) with an optional `skin.json`; old flat files still work.
- Packs with author credit in the nursery; skins with the same name from different packs can both be installed.
- Choose the vanilla skin your skin builds on (crests, spikes, feathers, fur come from it).
- Patterns are made from your diffuse automatically, so colour sliders, random colours and mutations follow your
  markings (mouth, claws and eyes stay untinted). Generated patterns are saved for touching up.
- Iridescence on/off and strength, fur droop, fur length, fur coverage (baby fuzz, whole body, bald).
- Black-and-white fur maps; fur on normally bald and armoured species (experimental).

**In game**
- Skin panel (F6): browse, edit settings live, switch skins on/off, create new skins (optionally from your own
  diffuse), problems list, compact mode, resizable, follows the nursery.
- Vanilla skin tweaks (fur, droop, shimmer) without touching game files.
- Individual animals: their own coat, droop and shimmer, saved with the park; babies inherit a mix of their parents' looks.
- Live reload (F5) updates every animal; F8 report and F9 template export for skin makers.

**Safety**
- Skins keep a permanent slot number; removed skins leave a hidden placeholder so saves never break
  (fixes the old "corrupted animal" bug where skins were added after a save had already started loading).
- Prepare-for-uninstall option, game-update check on start, duplicate-install protection.
- Textures are scaled to `MaxTextureSize` (default 2048) and GPU-compressed; video memory use is shown in the console.
- Nursery skin cards are cached for fast start-up.
- Works alongside Tyrant (new skins are numbered from 40).
