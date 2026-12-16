# River Features

A server-side add-on for the **Rivers** mod in Vintage Story. It reshapes Rivers' river networks before the terrain is
carved: longer rivers with a main stem and narrower tributaries, deltas at the coast (including braided deltas), braided
channels, rapids, oxbow lakes, headwater lakes (some with two outlets), varied source lakes, traces of old channels, dry
riverbeds and calm headwaters, all kept off the open sea. A small terrain pass adds swamps and gives delta banks, braid
bars and rapids their material and plants.

**Released: 1.2.5** (on ModDB; 1.2.0 before it). 1.2.5 has 425 unit tests and has been flown in test worlds, but it has
not been tried widely. Bug reports, screenshots with coordinates, and critique are welcome (see
[Feedback](#feedback)). What changed: [CHANGELOG.md](CHANGELOG.md).

| | |
|---|---|
| Game | Vintage Story **1.22.7** (built against 1.22.7's runtime, net10.0) |
| Requires | **Rivers 5.0.2** (mod id `rivers`) |
| Side | Server (clients only need it for the world-creation settings and their texts) |
| Mod id | `riverfeatures` |

## Install

1. Download the zip from [Releases](https://github.com/ChichBleD2/RiversFeature/releases) (or build it from `main`, see
   [Building and testing](#building-and-testing)) and put the zip itself (do not unpack it) into your `Mods` folder next to
   Rivers 5.0.2.
2. Create a **new world** (or travel to land that has not been generated yet). Nothing changes in existing chunks.
3. Optional: on the *Rivers & Lakes* tab of the world-creation screen, pick river length, deltas, oxbows, dry rivers,
   source lakes, lake shapes and swamps for that world.

Only one copy may be installed: do not keep an unpacked folder of the mod next to the zip.

## What it does

**River network** (Harmony patches on Rivers' own network generation; nothing is decompiled or copied from Rivers)
- **Longer rivers and a hierarchy:** the longest upstream path becomes the main stem; at forks the secondary branch gets
  a shorter budget and tributaries are narrower than the river they join. Tributaries that run right beside another
  channel are cut back.
- **River length** (default up to 10,000 blocks) is a *growth cap*, not a promised length. Terrain, coastlines, other
  rivers and Rivers' own spacing stop most rivers sooner; in test worlds the longest rivers reached about 10,000 to
  11,000 blocks even with a 15,000 or 20,000 cap. Rivers' spawn chance is never touched.
- **Deltas** on land at the real shoreline (`DeltaShoreDepth`): small, carving, shallow or braided, each with a size and
  a character (sandy, marshy, overgrown, dry, intermittent, rocky) leaned softly by the local climate. Arms split from an
  apex with their own mouths, are spaced apart and meander gently. They carve into the sea only up to `DeltaMaxSeaReach`,
  so there is no trench across the sea floor.
  - **Braided deltas** (1.1): 4 to 8 narrower arms of varying width, joined by diagonal cross-links, with sand and gravel
    bars between them. The apex sits further upstream (retried closer to the coast where the ground is too high), and
    the stem is not flooded past it.
  - **Keep-clear** (1.1): delta arms, their curves and cross-links keep land between themselves and other rivers and the
    river's own tributaries, so they never cut across another channel.
- **Braided channels** (1.1, `BraidsEnabled`, on by default): side channels split from main stems, tributaries and delta
  arms over low, flat ground, wander beside them in gentle curves and rejoin, with gravel and sand bars between.
  Since 1.2, neighbouring channels are joined by diagonal cross-links, and braid length and links are set in the config
  (`BraidMinLength`, `BraidLengthWidths`, `BraidLengthMultiplier`, `BraidLinkChance`, `BraidLinksPerPair`).
- **Rapids** (1.1, `RapidsEnabled`, on by default): shallow stony bands with cracked rock and boulders on steep-banked river
  stretches.
- **Oxbow lakes** beside river bends (some dry), on flat ground, clear of other rivers and of each other.
- **Traces of the past:** abandoned dry channels, backwaters and floodplain pockets.
- **Source lakes:** Rivers' lakes at river sources reshaped into oval, finger, winding, lobed or teardrop lakes, kept
  clear of other channels.
- **Headwater lakes** (1.2.5, `HeadwaterLakesEnabled`, on by default): about 30 % of river sources start in a lake (oval,
  finger, winding or lobed) instead of a thin, crooked finger, on low ground with a closed rim. Some (`HeadwaterLakeDualChance`,
  0.15) get a **second outlet** that leaves the lake on its other side, follows the valley and rejoins the same river
  160..640 blocks downstream, keeping clear of the first outlet, other rivers and lakes. Works with and without Watersheds.
- **Open-sea protection** (1.2.5, `CoastClearance`, 24 blocks): headwater lakes, second outlets, braids, oxbows and traces
  keep that much land from the open sea, and delta arms reach the sea only at their own river's mouth, so no channel cuts
  through a coastal strip or peninsula.
- **Dry rivers** (wadis), likelier where rainfall is low; **calm headwaters** whose flow speeds up downstream.
- **River character** (1.1, `RiverCharacterEnabled`, off by default): sandy, mixed and rocky reaches. Sand, gravel or
  cracked rock covers part of the bed in organic patches (1.2, `RiverCharacterBedCover`, default 0.2) and a strip of the
  banks; the rest keeps Rivers' own bed. `/rfprobe` shows what it did to each column and why. Alluvial fans (`FansEnabled`) are paused and off.

**Terrain pass**
- **Swamps** on low, flat, rainy ground: shallow water pockets, peat and marsh plants. Their outlines are noise-shaped
  (`SwampEdgeNoise`), so patches are lobed and their edges wander instead of forming circles or straight bands.
- **Delta banks:** bank material (sand, mud, gravel, rock) and plants matching each delta's character.
- **Braid bars and rapids** (1.1): gravel and sand bars between braided channels; cracked rock and boulders at rapids.
- **Structure check:** ruins, BetterRuins buildings and trader camps are not placed in water, half-submerged, or on
  islands and spits. A building on a river bank or shore is fine.


## Settings

Two JSON files in `ModConfig`, written on first start with every key:

- `riverfeatures-rivers.json`: the river network (lengths, deltas, oxbows, traces, dry rivers, spacing). Read at server
  start.
- `riverfeatures-lakes.json`: the terrain pass (swamps, structure margin, deferred plain lakes). `/riverfeatures reload`
  or `/riverfeatures set <key> <value>` applies changes live.

**`ModConfig/riverfeatures-settings.txt`** is rewritten at every server start and lists every key of both files with its
current value, default, range and meaning; that is the place to look before changing a number. Edit the JSON files,
not the sheet. A world-creation dropdown other than *Default* overrides its key for that world. Changes apply to newly
generated chunks only. The full reference is in [docs/CONFIG.md](docs/CONFIG.md).

**In game (optional):** with the Config lib mod installed, both files can be edited from its settings window in single
player (or as a LAN host). Every key of both files is on the page, with its range and meaning as a tooltip, including
the four delta type weights (small, shallow, carving, braided), the braid and rapid settings and (1.2.5) the headwater lake
and coast settings. Without Config lib
nothing changes. See [docs/CONFIG.md](docs/CONFIG.md#in-game-settings-configlib-optional).

River Features writes only its own files. It never writes another mod's config: Rivers' `rivers.json` stays as you left
it, and the two Rivers values it adjusts (`maxNodes` from River length, `lakeChance` from Source lakes) are changed in
memory only.

## Commands

All need the `controlserver` privilege.

| Command | What it does |
|---|---|
| `/rffind <kind>` | The nearest features placed this session: `delta` (or `delta-braided`, `delta-shallow`, `delta-marshy`, ...), `braid`, `rapids`, `oxbow`, `lake` (source lakes), `trace`, `dry-river`, `swamp`. Positions as absolute X,Z and as the map X,Z the HUD shows. |
| `/rffind river [min] [max]` | Rivers near you (within 24,000 blocks) by main-stem length: the longest, or the nearest in a range (`8000`, `5000 9000`, `8k`). `/rffind river all ...` searches the whole session. |
| `/rffind river area <min> [max]` / `width <min> [max]` / `largest` / `smallest` | **1.2.5.** Rivers by size: whole-river carved channel area in blocks² (main stem + tributaries, lakes not counted; `250k`, `1.5m`), widest channel in blocks, or the largest / smallest by area. Each line gives distance and direction to the nearest main-stem point. Add `all` for the whole session; `/rffind river help` lists the syntax. |
| `/rffind headwater` / `dual` / `source-tip` | **1.2.5.** Headwater lakes, those with a second outlet, and sources left as Rivers' plain tip. |
| `/rffind kinds` | What was logged this session, with counts. |
| `/riverfeatures show \| set \| reload` | Show or change `riverfeatures-lakes.json`. |
| `/rfprobe [radius]` | Read-only diagnostics of the ground and water around you, including what river character did to each column and why. |

The server log ends each session with summary lines (rivers, deltas by type and look, oxbows, traces, source-lake
shapes, trims, structure vetoes, Rivers regions built and any that failed). Since 1.1 it also counts braids and rapids,
and every river mouth by delta outcome (too narrow, missed roll, no arm fits, arm would cross a river, kept, ...), so a
low delta count can be traced to one check.

## Compatibility

- **Rivers 5.0.2** is required. If Rivers' internals do not match (another Rivers version), the river network part stays
  off with one log line and Rivers runs unchanged.
- **Rivers Extended** (checked against 0.1.0) works with River Features. Its estuaries shape each river's own mouth, so
  River Features leaves mouth depth alone there; River Features deltas stay on beside them (`DeltasWithRiversExtended`,
  default true).
  - Rivers Extended's estuary extension takes every unparented river node for a mouth, which would include River
    Features' oxbows, traces and delta channels. River Features patches that one method so it skips its own chains; the
    startup log says so, or warns if the method is not found in a different version.
  - If a Rivers region fails to build (its rivers would be missing), the error is logged once.
  - The shutdown log counts regions built, regions with no rivers, failed builds, and estuaries skipped on River
    Features' chains.
  - Note: Rivers Extended's *RainfallSpawn* multiplies the river spawn chance by a rainfall curve that is 0 below
    rainfall 0.2 (`riversextended.json`), so dry regions get no rivers by its own design.
- **Continental Worlds** works with it but is not needed; without it the game's own ocean map is used to find coasts.
- **Plains and Valleys** (1.0.13) is supported. It adds landforms by JSON patch, and River Features reads the game's
  landform list after patches, so its flatlands, wetlands, islands and mountains go through the same terrain checks as
  vanilla ones (deltas, oxbows, traces, headwater trims). Its coastal flatlands and wetlands sit within a few blocks of
  sea level, so deltas find room easily. Its stepped mountains trim more steep source tips. Its wetlands and marshes
  below sea level count as ocean for the swamp keep-out, so River Features' swamps do not pile onto its marshes. With
  its high landform weights, River Features' own five small landforms become rare, which is harmless. Its story-structure
  changes do not matter: structures are protected wherever they end up. If any landform mod ships a curve River Features
  cannot read, the server log names it once.
- **Watersheds** (7.0.6) works with River Features since 1.1.0. Watersheds replaces the game's map layers with its own and carves
  Rivers' network in its own terrain pass. River Features reads the landform, ocean and climate layers from Watersheds
  where the game's are unset, so its deltas and terrain checks work there; the startup log names where each layer came
  from. Watersheds' own streams and lakes are left as they are; River Features changes Rivers' rivers only.
- **Note:** Watersheds and Rivers Extended conflict with *each other*, so use only one of those two alongside River
  Features. River Features logs a warning if both are on.
- **Conquest Landform Overhaul (CLO)** works with it: its landforms go through the same terrain checks. With Config lib
  installed, Conquest's own lake settings in `landformoverhaul.yaml` are not applied (a Conquest/Config lib issue: setting
  names with spaces do not parse), so its built-in defaults are used. Details: [docs/CONQUEST_COMPAT.md](docs/CONQUEST_COMPAT.md).
- **Terra Pretty** works with it (tested in game), but not if used together with Watersheds (a limitation of Rivers
  itself, as described by the Rivers author).
- **Other terrain and worldgen mods:** River Features changes Rivers' river network, so in general it works with any
  terrain or worldgen mod that works with the base Rivers mod. Mods not named here have not been tested yet; reports are
  welcome.

## Known limitations

- River length is a cap; very long rivers are rare (see above).
- Lengths reported by `/rffind river` follow straight node lines, so rivers in the world are slightly longer.
- Oxbows and traces are checked against points of their own river rather than its full course: on crowded coasts they
  can come close to it. (Delta arms and braids are checked against other rivers since 1.1.)
- Under Watersheds, the terrain estimate follows the landform curves while Watersheds shapes its own heights, so terrain
  checks there are less exact; rapids assume Rivers' water at sea level.
- Features are recorded for `/rffind` only when Rivers builds a region in the current session; after a restart,
  explore or wait for chunks to load before searching.
- Plain lakes are deferred; there is no erosion.
- Tested on singleplayer test worlds only.

## Building and testing

Needs the .NET SDK (net10.0) and an installed Vintage Story 1.22.7 (the game folder provides the API DLLs).

```powershell
dotnet test tests\RiverFeatures.Tests -p:VINTAGE_STORY="<Vintage Story folder>"
.\tools\package.ps1 -Game "<Vintage Story folder>"
```

The game folder comes from `-p:VINTAGE_STORY`, else the `VINTAGE_STORY` environment variable, else
`%APPDATA%\Vintagestory` when the game is installed there.

The second command builds a Release DLL and writes `dist\riverfeatures_<version>.zip` (version from `modinfo.json`).
Rivers is not referenced at compile time: its internals are reached by reflection (`src/Rivers/RiversAdapter.cs`).
The tests that bind to Rivers' real DLL run only when the game has unpacked Rivers into its cache, and skip otherwise.

Layout: `src/Rivers/` is the river network part (namespace `RiverFeatures.Rivers`), `src/` the terrain pass,
`tests/` the unit tests, `assets/` the landform patch and world-creation texts.

## Feedback

Please [open an issue](https://github.com/ChichBleD2/RiversFeature/issues) with: what you saw, the block coordinates
(`/rffind` prints them), the world seed if you can share
it, your mod list, and whether the world was new. The `[RiverFeatures]` lines of `server-main.log` help a lot.

What changed in each release: [CHANGELOG.md](CHANGELOG.md). Background: [docs/HISTORY.md](docs/HISTORY.md) is the
development log (flight tests and fixes), and
[docs/RIVER_NETWORK_NOTES.md](docs/RIVER_NETWORK_NOTES.md) holds early research notes on how Rivers builds its networks.
