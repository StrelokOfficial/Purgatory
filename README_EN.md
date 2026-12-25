# Purgatory — “CHISTILISHCHE”

[Русский](README_RUS.md) | **English**

> **Auto-updates:** this mod can update itself through the [STRELOKmodsAutoUpdater](https://github.com/StrelokOfficial/STRELOKmodsAutoUpdater) plugin. Install the plugin once into the `Plugins` folder (not `Mods`); on every game launch it checks fresh GitHub releases of STRELOK mods and replaces the installed dll with the new one, keeping the old version as a backup. See the plugin README for installation and details.

Hardcore mod for **The Long Dark** (MelonLoader, IL2CPP). Author: STRELOK.

The mod adds a new difficulty level to the game — «ЧИСТИЛИЩЕ» (PURGATORY).

## Features

### The «ЧИСТИЛИЩЕ» difficulty

**Base settings**

1. **Starting spawn** — the starting region can be chosen on the ЧИСТИЛИЩЕ difficulty. Vitamin deficiency, the cougar and the trader cannot be disabled.
2. **Death is permanent.**
3. **No ruined houses.**
4. **Matches in the world** — none.
5. **Start** — always clear weather and always from 8:00 to 16:00.
6. **Starting kit** — a magnifying glass is added.
7. **Starting clothes** — completely ruined.
8. **Clothing spawns in the world** — it spawns, but all of it is ruined.
9. **Hides, guts, dry birch and maple saplings, arrowheads and arrow shafts** — do not spawn either.
10. **Prepared food and cooking ingredients in the world** — do not spawn at all.
11. **Medicines** — do not spawn at all.
12. **Sleeping bags do not spawn in the world** (a vanilla sleeping bag can be bought from the trader).
13. **Frozen human corpses do not spawn feathers around themselves.**
14. **There are no spawned animal carcasses in the world.** They are not washed onto the ice either (nor are food, medicine and matches).
15. **Loot is shuffled:**
    - key loot lying on the ground is shuffled among itself and with clothing and footwear — with everything that is not food, stones, sticks or fuel;
    - key loot in containers is shuffled among itself and with clothing and footwear, and all of it is distributed across all available containers.
16. **The mod has its own column in the survival statistics.**

### Crafting

New recipes are added to the game (available on all difficulties):

- handmade foot wraps, insulated liners, ordinary long underwear, quilted down trousers, a shirt made from rags, a quilted down jacket, a quilted down balaclava, quilted down mittens, a handmade sleeping bag.
- These items can be added to your inventory via the [DebugPanels](https://github.com/StrelokOfficial/DebugPanels) mod: F5 → `add` (pick an item from the list) or in the F1 console with the `add` command and the item's name — case does not matter, the `gear_` prefix is optional (the full name works too, e.g. `add gear_improvisedfootwraps`):
    - `add improvisedfootwraps` — foot wraps
    - `add improvisedinsulatedbootliners` — insulated liners
    - `add improvisedunderwear` — long underwear
    - `add improvisedinsulatedunderwear` — quilted down trousers
    - `add improvisedshirt` — shirt
    - `add improvisedinsulatedjacket` — down jacket
    - `add improvisedinsulatedhat` — down balaclava
    - `add improvisedinsulatedmittens` — down mittens
    - `add improvisedbedroll` — sleeping bag

### Trader

- On Pilgrim, Voyageur and Stalker the trader is unchanged.
- On ЧИСТИЛИЩЕ the trader arrives no earlier than day 100. But the trader's assortment is expanded to the Stalker level.
- You can buy the blueprint for the secret carved figurine from the trader (on the ЧИСТИЛИЩЕ difficulty only) and a sleeping bag (a vanilla sleeping bag can be bought from the trader for the handmade one, 50%+, and drops with a 10% chance already at the start).

## Installation

1. Requires [MelonLoader](https://melonwiki.xyz/) **0.7.5** (IL2CPP) installed for The Long Dark.
2. Download the ready-made `Purgatory.dll` from the [Releases](https://github.com/StrelokOfficial/Purgatory/releases) section — the file is attached to release `v0.1.2` (under “Assets”).
3. Put the file into the `Mods` folder inside the game folder (the game must be closed).
4. Launch the game. `MelonLoader/Latest.log` should contain the line `ЧИСТИЛИЩЕ загружено` (the log message is in Russian). The mod unpacks its own assets into `Mods\Purgatory` by itself.

## Building from source (for developers)

This section is only needed if you modify the code yourself. To play, just download the ready-made `Purgatory.dll` from the [Releases](https://github.com/StrelokOfficial/Purgatory/releases) section.

You will need the .NET 6 SDK and The Long Dark installed with MelonLoader 0.7.5. In the project folder, run in PowerShell:

```powershell
dotnet build src/Purgatory -c Release -p:TLDDir="C:\path\to\TheLongDark\"
```

Set `TLDDir` to your game folder; the trailing backslash is required. The built `Purgatory.dll` will appear in `src/Purgatory/bin/Release/net6.0/` — copy it to the game's `Mods` folder, the same as the ready-made one.

The build also embeds the mod's assets into the dll: a Unity bundle of the items and three `Resources\*.bin` files (sleeve, mitten and shirt-sleeve data). They are not included in this repository, so the mod cannot be built from these sources alone — `dotnet build` will not find the bundle files. The ready-made `Purgatory.dll` from the release already contains the assets.

## Repository contents

- `src/Purgatory` — mod source code: 48 `.cs` files and `Purgatory.csproj`.
- `README_RUS.md` — this description in Russian.
- `README_EN.md` — this description in English.
- `Directory.Build.props` — shared build settings: default game path, `net6.0`.
- `.gitignore` — what git does not put into the repository: build folders `bin/`, `obj/`, Visual Studio settings `.vs/` and `*.user`.

The ready-made `Purgatory.dll` is not stored in the repository; download it from [Releases](https://github.com/StrelokOfficial/Purgatory/releases) — the file is attached to release `v0.1.2`. The public repository contains only source code and READMEs: no DLL, no game assemblies, no game assets, no logs, no development notes.
