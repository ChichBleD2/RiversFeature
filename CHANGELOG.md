# Changelog

## 1.3.0 (2026-12-16)

### Added

- **Headwater lakes** (`HeadwaterLakesEnabled`, on by default): about 30 % of river sources (`HeadwaterLakeChance`)
  start in a lake (oval, finger, winding or lobed, 24..48 blocks) instead of a thin, crooked finger. Built in memory
  before carving, only on low ground with a closed rim, clear of other channels and lakes. Works with and without
  Watersheds (the lakes are wide enough for Watersheds' streams to drain into them).
- **Second outlets** (`HeadwaterLakeDualChance`, 0.15): some headwater lakes get a second arm that leaves the lake on
  its other side, follows the valley and rejoins the same river 160..640 blocks downstream (Rivers' network is a tree,
  so the arm cannot become a separate river). It keeps a full gap from the first outlet over its first 120 blocks,
  crosses no river, tributary or lake, and has capped turns, ramps and rejoin angle.
- **Open-sea protection** (`CoastClearance`, 24 blocks): headwater lakes, second outlets, river braids, oxbows and
  traces keep this much land from the open sea, so none starts in the sea, runs into it or cuts through a coastal strip
  or peninsula. Delta arms reach the sea only at their own river's mouth, never along a narrow strip or behind a
  promontory. Inland rivers and lakes never count as sea.
- **River search by size:** `/rffind river area <min> [max]` (whole-river carved channel area in blocks², e.g. `250k`
  or `1.5m`), `/rffind river width <min> [max]` (widest channel in blocks), `/rffind river largest | smallest`, with
  `all` for the whole session and `/rffind river help`. Each line gives distance and direction to the nearest point of
  the main stem.
- `/rffind headwater`, `/rffind dual` and `/rffind source-tip` (sources left as Rivers' plain tip).
- Config keys `HeadwaterLakeChance`, `HeadwaterLakeMinSize`, `HeadwaterLakeMaxSize`, `HeadwaterLakeMaxRise`,
  `HeadwaterLakeMaxRimSlope`, `HeadwaterLakeRimMargin`, `HeadwaterLakesPerRiver`, `HeadwaterLakeDualChance`,
  `HeadwaterLakeArmMinSpread`, `HeadwaterLakeArmMaxSpread`, `HeadwaterLakeArmMinLength`, `HeadwaterLakeArmMaxLength`,
  `HeadwaterLakeArmSeparation`, `HeadwaterLakeArmGap` and `CoastClearance` (config version 16; existing files get them
  with their defaults), with Config lib tooltips.
- Shutdown log lines `1.3 headwater lakes` and `1.3 coast guard`, counting every attempt by outcome.

### Changed

- A source tip that gets a headwater lake keeps at least half of Rivers' `minSize` up to the lake instead of tapering
  to 1 block. Rivers' own `lakeChance` roll still applies to the other tips.

### Fixed

- Braid side channels, oxbows and traces could be carved right beside the sea (only their centre line was checked).

### Notes

- Why some sources end in thin fingers: Rivers narrows every source tip to a width of about 1 block and adds a lake only
  on its `lakeChance` roll; with sinuous Rivers settings that tip zigzags. Headwater lakes are the fix. See
  [docs/HEADWATER_LAKES.md](docs/HEADWATER_LAKES.md).
- New chunks only: existing chunks keep their rivers, so a seam can appear where old and new chunks meet.

### Development notes (1.3.0 was built as 1.3.0-dev.1 to 1.3.0-dev.3)

#### 1.3.0-dev.3 (2026-12-16)

##### Added

- `/rffind river area <min> [max]`: rivers whose whole carved channel area (main stem and every tributary, source lakes
  not counted) is in range, in blocks² (1 block = 1 m; numbers may end in k or m, e.g. 250k or 1.5m), nearest first.
- `/rffind river width <min> [max]`: rivers whose widest channel is in range, in blocks.
- `/rffind river largest` and `/rffind river smallest`: rivers by area. Every size query takes `all` (e.g.
  `/rffind river all largest`) to search the whole session instead of 24000 blocks around you.
- Each line gives the area (blocks² and km²), main-stem length, widest channel, tributaries, distance and compass
  direction to the nearest point of the main stem, that point and the mouth. `/rffind river help` lists the syntax.

#### 1.3.0-dev.2 (2026-12-15)

##### Added

- Open-sea protection, `CoastClearance` (default 24 blocks, config version 16): every lake and channel River Features
  adds (headwater lakes and their second outlets, river braids, oxbows, traces) keeps this much land between itself and
  the open sea, so none can start in the sea, run out into it or cut through a coastal strip or peninsula. The sea is
  the ocean map (Rivers', or the one Watersheds writes) less the estimated ground rise, so inland rivers, oxbows and
  headwater lakes never count as sea.
- Delta arms reach the sea only at their own river's mouth: an arm that runs beside open water before its mouth, or
  reaches the sea behind a promontory, is dropped (`ArmCoast` in the river mouth outcomes).
- Shutdown log line `1.3 coast guard` with every refused attempt by feature.

##### Fixed

- A headwater lake's second outlet could rejoin its river at the river's mouth and cut through the coast into the sea
  (seen at -4082, -283). It now rejoins above the point where the river comes within `CoastClearance` of the sea.
- Braid side channels, oxbows and traces could be carved right next to the sea; only their centre line was checked.

#### 1.3.0-dev.1 (2026-12-15)

##### Added

- Headwater lakes (`HeadwaterLakesEnabled`, default on): a lake on a river's source tip, built in memory before
  carving, so a river starts in a lake instead of a thin crooked finger. Varied shapes (oval, finger, winding, lobed),
  only on low ground with a closed rim (`HeadwaterLakeMaxRise`, `HeadwaterLakeMaxRimSlope`, `HeadwaterLakeRimMargin`),
  clear of other channels and lakes. Works with and without Watersheds (lakes are at least 24 wide, above Watersheds'
  10-block stream drain width, so its streams can drain into them).
- Optional second outlet (`HeadwaterLakeDualChance`, default 0.15): an arm that leaves the lake on its other flank,
  follows the river's valley and rejoins the same river 160..640 blocks downstream. Guards: spread 30..90 degrees,
  full separation from the first outlet over the first 120 blocks, no crossing of rivers, tributaries or lakes, low
  ground only, ramps of at most 35 degrees, a rejoin within 40 degrees of the river, at most 30 degrees per turn,
  160 points and 6 attempts per lake.
- Config keys `HeadwaterLakeChance`, `HeadwaterLakeMinSize`, `HeadwaterLakeMaxSize`, `HeadwaterLakeMaxRise`,
  `HeadwaterLakeMaxRimSlope`, `HeadwaterLakeRimMargin`, `HeadwaterLakesPerRiver`, `HeadwaterLakeDualChance`,
  `HeadwaterLakeArmMinSpread`, `HeadwaterLakeArmMaxSpread`, `HeadwaterLakeArmMinLength`, `HeadwaterLakeArmMaxLength`,
  `HeadwaterLakeArmSeparation`, `HeadwaterLakeArmGap` (config version 15), with ConfigLib tooltips in their own group.
- `/rffind headwater`, `/rffind dual` and `/rffind source-tip` (source tips left without a lake; `source-tip-trimmed`
  for tips cut back by `HeadwaterMaxRise`).
- Shutdown log line `1.3 headwater lakes` with every tip and second-outlet attempt counted by outcome.

##### Changed

- A source tip that gets a headwater lake keeps at least half of Rivers' `minSize` up to the lake instead of tapering
  to 1 block; Rivers' own `lakeChance` roll is skipped on that tip and still applies to the others.
- New chunks only: existing chunks keep their rivers, so a seam can appear where old and new chunks meet.

## 1.2.0 (2026-12-12)

### Added

- Braid length and link settings: `BraidMinLength`, `BraidLengthWidths`, `BraidLengthMultiplier` (braid length is a
  plain multiplier, no random stretch), `BraidLinkChance` and `BraidLinksPerPair`.
- Diagonal cross-links between neighbouring braid channels, and `DeltaLinksPerPair` for Braided deltas.
- `RiverCharacterBedCover` (default 0.2): the share of the river bed covered with sand, gravel or cracked rock, in
  organic patches; the rest keeps Rivers' own muddy gravel.
- `/rfprobe` shows what river character did to each column and why, and lists the structures within 12 blocks.
- `/rffind braids` and other plural or alternative spellings find braids, rapids and braided deltas.

### Changed

- Shorter braids by default, and looser braid defaults so braids are easier to find (`BraidRiverChance` 0.5,
  `BraidFlatSlope` 0.05, `BraidMaxRise` 8, `BraidSinuosity` 1.1, `BraidBeltRatio` 2.5, `BraidSpacing` 96).
- Braided delta arms are wider, so a big river no longer narrows into small arms at the delta.
- No cobblestone in generated terrain (a player-made block): rocky river beds and rapids use cracked rock.
- River character beds have noisy edges instead of straight lines along the river.
- The Rivers mismatch warning names the installed Rivers version and says swamps and the terrain pass keep working.

### Fixed

- Rectangular swamps on very flat ground: the one-block ground drop now follows the edge noise.
- River character left the bed of sea-level rivers (most rivers) unchanged.
- Square patches of untouched river bed around structures.

### Removed

- The unused `LagoonsEnabled` flag (dropped from existing config files on load).

### Development notes (1.2.0 was built as 1.1.0-dev.23 to 1.1.0-dev.35)

### Changed (1.1.0-dev.35)

- `RiverCharacterBedCover` defaults to 0.2 (was 0.45): sparser character patches on the river bed. Existing files keep
  their value.

### Changed (1.1.0-dev.34)

- River character beds are patchy again: sand, gravel or cracked rock covers about `RiverCharacterBedCover` (new key,
  default 0.2 since dev.35) of the bed in organic patches, and the rest keeps Rivers' own muddy gravel. Since dev.29 found the bed
  of sea-level rivers, the whole bed had been covered.

### Fixed (1.1.0-dev.34)

- Square patches of untouched bed remained around structures the game lists in the river (1416,-5235). The bed now
  ignores ordinary structures (only natural ground under water is swapped) and keeps clear of story structures only.
  The bank strip still keeps off every structure footprint plus 1..4 blocks.
- `/rfprobe` lists the structures within 12 blocks (code and footprint), so a keep-out can be traced to its structure.

### Added (1.1.0-dev.33)

- `/rfprobe` has a new last column, **river character**: for each probed column, what the river character pass did
  there this session (bed or bank changed, or why it was skipped: structure footprint, another feature, next to a lake,
  not natural ground, beyond the bed reach, outside the bank strip, and so on) and the reach's class (sandy, mixed or
  rocky). `-` means no note: the chunk was generated in an earlier session or version, or is not beside a character river.

### Fixed (1.1.0-dev.32)

- River character left square patches of untouched bed across rivers (-319,-447; -526,-1857). The pass skipped every
  column in a structure keep-out, the structure plus `RuinMargin` (12 blocks) on every side, and the game places many
  small structures near rivers. Since it only swaps the top block of natural ground, the bed now keeps clear of the
  structure's own footprint only, and the bank strip of the footprint plus a noisy 1..4 blocks.

### Changed (1.1.0-dev.31)

- River character beds no longer end in straight lines along the river. The bed material reached a fixed 4 blocks past
  the river's width, so its border with Rivers' own bed ran parallel to the centre line. World noise now moves that
  border between 2 and 10 blocks out, frayed by up to one block per column.

### Changed (1.1.0-dev.30)

- No more cobblestone in generated terrain: it is a player-made block in Vintage Story. Rocky river beds (river
  character) now get patches of cracked rock (`crackedrock-{rock}`) in the gravel, and rapids get cracked rock bars and
  boulders, all of the local rock.

### Fixed (1.1.0-dev.29)

- River character left the bed of most rivers unchanged. Rivers places river water at sea level, and the river-water
  scan leaves columns at or below sea level to the ocean rule, so the character pass never saw water over those beds
  (and their bank strip had no water to measure from). It now reads sea-level water itself, so sandy and rocky reaches
  get their sand or gravel bed and bank strip on sea-level rivers too.

### Removed (1.1.0-dev.28)

- An unused planned-feature flag that never had an effect. It is dropped from existing `riverfeatures-rivers.json` files
  on load, and no longer appears on the Config lib page or in the settings sheet.

### Fixed (1.1.0-dev.27)

- Swamps on very flat ground had rectangular outlines (5199,3573). There the swamp lowers the ground by one block, and
  only at full weight; full weight began exactly `FadeMargin` blocks from locked ground (structure keep-outs, river
  bands, the coast), so the drop ran as a straight wall parallel to those shapes. The edge noise (`SwampEdgeNoise`) now
  also moves where full weight starts (up to about half the fade distance in), so the drop line wanders. Hilly swamps
  hid this because the ground itself varies there.

### Changed (1.1.0-dev.26: Rivers updates)

- Audit: River Features never checks the Rivers version. `modinfo.json` lists `rivers` 5.0.2 and `game` 1.22.7 as
  minimum versions (the game's own rule), so a newer Rivers or game does not disable it. Only if a newer Rivers changes the
  members River Features uses does the river network part stay off; the log line now names the installed Rivers version
  and says that swamps and the rest of the terrain pass keep working.

### Changed (1.1.0-dev.25: braid defaults loosened)

- Braids at default settings were hard to find (in testing most river stretches failed the flat-room and bend checks).
  New defaults: `BraidRiverChance` 0.35 to 0.5, `BraidFlatSlope` 0.03 to 0.05, `BraidMaxRise` 6 to 8, `BraidSpacing` 160
  to 96, `BraidSinuosity` 1.15 to 1.1, `BraidBeltRatio` 3 to 2.5. Values already in a config file are kept.

### Changed (1.1.0-dev.24: braid cross-links, wider Braided delta arms)

- Braids get cross-links: diagonal channels across the bars between neighbouring channels of one braid (side channel to
  side channel, or side channel to the river), running with the flow. New settings `BraidLinkChance` (0.5) and
  `BraidLinksPerPair` (2); the shutdown log counts them.
- Braided deltas: cross-link tries per pair of arms are now a setting, `DeltaLinksPerPair` (2, was fixed).
- Braided delta arms (901,-5373: a wide river pinched into thin arms at the apex) are now as wide as an even share of
  the river's flow: 2 x `DeltaWidthShare` x river / sqrt(arms + 1), varying 0.75 to 1 x (was a quarter of the river,
  0.55 to 1 x). Together the arms are about as wide as the river that feeds them.

### Fixed (1.1.0-dev.23)

- `/rffind braids` (plural) found nothing, because braids are logged as `braid`. `braids`, `braided-channel(s)` and
  `braid-channel(s)` now find braids, `rapid` finds rapids, and `braided-delta(s)` finds Braided deltas.

### Changed (1.1.0-dev.23: shorter braids, length settings)

- Braid length is now configurable: max(`BraidMinLength`, `BraidLengthWidths` x the river width) x `BraidLengthMultiplier`.
  Defaults 64 blocks, 8 widths, multiplier 1. Before, it was fixed at max(120 blocks, 16 widths) with a random 1 to 1.6
  stretch; the random stretch is gone. Delta braids keep at most 80 blocks and 10 widths. A braid whose side channels
  cannot leave and rejoin at a low angle is still lengthened (up to twice, x1.8 each). Shorter braids fit more often.

## 1.1.0 (2026-12-09)

Released on ModDB. Braided channels and Braided deltas, rapids, river character (experimental), real shorelines for
deltas (`DeltaShoreDepth`, `DeltaMaxSeaReach`), delta keep-clear from other rivers, Watersheds support, the in-game
Config lib page, and many delta, braid and ConfigLib fixes. Built as 1.1.0-dev.1 to 1.1.0-dev.22; the notes below
list each development build.

Version 1.1.0-dev.22 turned braids and rapids on by default; 1.1.0-dev.21 consolidated all development lines; 1.1.0-dev.20
kept delta arms off other rivers; 1.1.0-dev.19 fixed the Watersheds map lookup; 1.1.0-dev.18 reworked the Braided delta
geometry; 1.1.0-dev.17 was a diagnostic build for the delta count. The file format version is 14. See
`docs/DELTA_AUDIT.md`.

### Changed (1.1.0-dev.22: braids and rapids on by default)

- `BraidsEnabled` and `RapidsEnabled` now default to `true`. New config files, and older files that do not have these
  keys yet, get braids, Braided deltas and rapids. A value already written in `riverfeatures-rivers.json` is kept.
- With braids on, the default delta type split is a quarter each for small, shallow, carving and braided.

### Changed (1.1.0-dev.21: consolidation)

- All development lines are consolidated on one branch, `integration/1.1-consolidated`, in the folder
  `RiversFeature`. The code is the same as 1.1.0-dev.20, plus `docs/CONQUEST_COMPAT.md` (the Conquest Landform
  Overhaul lake-setting audit). See `docs/CONSOLIDATION.md`.

### Fixed (1.1.0-dev.21: post-consolidation review)

- Braided deltas could plan only 3 arms in a low-branching climate. They now always plan 4 to 8, as 1.1.0-dev.18
  describes. Arms that do not fit are still dropped.
- `dotnet build` and `dotnet test` fall back to `%APPDATA%\Vintagestory` when `VINTAGE_STORY` is not set.

### Fixed (1.1.0-dev.20: delta arms crossing other rivers)

- A delta arm could cut straight across another river or one of the same river's tributaries in an X (-4399, 30793).
  Delta arms were checked only against their own stem and each other. Now every arm, its curved course and every
  Braided cross-link keeps land (at least half of `DeltaArmGap`, at least 4 blocks) between itself and every other
  river in the Rivers region and every tributary and lake of its own river (`RiverNet.DeltaObstacles`,
  `RiverNet.CrossesOther`). An arm that would cross is dropped; a curved course that would cross falls back to the
  straight one, which was checked. Only a tributary meeting the stem right at the apex is exempt there.
- Braid side channels in a delta also keep clear of its Braided cross-links. Braids already kept clear of other rivers
  and of their own river's other channels.

### Added (1.1.0-dev.20)

- Delta outcome `ArmCrossesRiver` in the shutdown log.


### Fixed (1.1.0-dev.19: Watersheds)

- With Watersheds, River Features bound no terrain estimate and so made no deltas. Watersheds skips the game's map setup
  (`GenMaps.StartServerSide`) and keeps the landform, ocean and climate layers in its own `WatershedsGenMaps`, which
  River Features did not read. Each layer is now taken from the game's `GenMaps` when it is set there, otherwise from
  Watersheds' maps (`WorldMaps`). Watersheds builds them with the game's own builders, so their values mean the same.
  The ocean layer Watersheds copies into the game's maps for Rivers is preferred, so deltas use the same coast as Rivers.
- A map layer that is missing when River Features first looks (for example Watersheds sharing its ocean layer late) is
  tried again on the next Rivers regions, up to 8 times, instead of switching the terrain checks and deltas off for the
  whole session.

### Added (1.1.0-dev.19)

- A startup log line when Watersheds is enabled, and a `world maps` line naming where each layer came from. It is a
  warning when Watersheds and Rivers Extended are enabled together, because they do not work together.

### Changed (1.1.0-dev.18: Braided delta geometry)

- Braided deltas plan 4 to 8 arms instead of 2 to 6, at about half the earlier width, with a 35% wider spread. Each arm
  gets its own width (0.55 to 1 times the arm size), so flow is uneven across the delta.
- Braided deltas get cross-links (`DeltaLinks`). These are narrower channels that leave one arm and run diagonally
  downstream into the neighbouring arm, up to 2 per pair, alternating direction. They are never more than 55 degrees off
  the sea direction, keep `DeltaArmGap` of land from every other channel and stay under `DeltaMaxRise`. Together they
  make an anastomosing net with bars between the channels instead of one big island.
- The stem of a Braided delta is shallow only up to the apex. The shallow stretch past the apex, which was one wide flood
  in dev.16 and dev.17, is now braided by side channels.
- Braided deltas always look sandy or rocky. Mud banks become sand and plant density is capped at 0.45, so they no longer
  read as a reedy marsh.
- Braid side channels fit on delta arms and on rivers:
  - Shorter split ramps: `ReachMin` 160 to 120, `ReachWidths` 24 to 16.
  - Smaller bends: lateral reach 0.35 to 0.8 widths.
  - `SplitDegrees` 22 to 30.
  - Delta arms use tighter settings: 35 degrees, 0.6 times the belt, at most 2 side channels, 0.75 times `DeltaArmGap`.
  - The slope check uses the mean slope along the channel instead of the single steepest step. Braided delta arms skip
    the slope check, because `DeltaMaxRise` already checks their ground.
  - In dev.17 no braid was placed at all: every slot failed with Short, Slope or Room.
- The shutdown log counts cross-links next to the Braided delta count.


### Added
- A shutdown log line, "river mouths by delta outcome", says what became of every river mouth: TooNarrow, Chance,
  NoCoast, StemTooShort, NoArmFits (with ArmNoSea, ArmCrowded and ArmTooHigh per arm tried), BraidedRetry, Planned,
  Outside or Kept. It also counts mouths without an ocean map.

### Fixed
- Braided deltas were often lost. Their apex sits 1.6 x further inland, where the ground is usually above
  `DeltaMaxRise`, so every arm failed. A Braided delta whose arms all fail is now tried again at the usual apex
  distance. Its braided stretch still runs on up the stem.

Version 1.1.0-dev.16 replaces braided channels with a new, dedicated planner and adds the Braided delta type. The file
format version is now 14.

### Added
- Braided channels are a new module (`BraidNet`, Layer A) instead of the old main-stem and delta planners. A braid
  can split off any wet channel line: a river's main stem, a large tributary, a delta's stem or any delta arm. It is
  not limited to extensions at the ends of delta arms. Each braid has 1..3 side channels.
  - Each side channel takes a share of the parent's flow, and its width follows that share (width ~ sqrt(flow)), so
    side channels have different widths. They narrow toward their split and join points and vary along their length.
  - Paths follow a sine-generated meander, after the braided-stream curves of the Watersheds mod: the bend angle
    comes from the sinuosity and the wavelength from a belt-to-width ratio. The meander fades out at both ends and is
    smoothed between passes.
  - A side channel leaves and rejoins its parent at a low angle and never turns sharply. No piece heads more than 50
    degrees off its parent's direction.
- The Braided delta type, next to small, shallow and carving (`DeltaBraidedShare`, only with `BraidsEnabled`).
  - Carving deltas cut deep, incised arms.
  - Braided deltas have wider, slower, shallow arms: the shallow plain without the incised groove of shallow deltas.
    Their stem and every wet arm are braided, with bars between the channels.
  - Their apex sits 1.6 x as far up from the coast, and the braided, shallow stretch runs on up the river past it
    (`BraidedApexReach`).
- Config keys, all on the Config lib page:
  - `BraidOnRivers`, `BraidRiverChance`, `BraidFlatSlope` and `BraidMinRiverSize`.
  - `BraidMaxRise`, `BraidSideFlowShare`, `BraidSinuosity` and `BraidBeltRatio`.
  - `BraidSpacing`, `BraidedApexReach` and `DeltaBraidedShare`.
- One shutdown log line counts braids on rivers and in deltas, and gives the outcome of every stretch tried.

### Changed
- Removed the caps that cut braids short: the 200-block keep-clear search, the shortest-reach limit, at most 2 braids
  per delta, one braid per river and the 12-candidate limit. A long flat reach now gets as many braids as fit,
  `BraidSpacing` apart.
- Removed config keys (dropped from old files on load): `BraidKeepClear`, `BraidMinWidthShare`, `BraidMaxSlope`,
  `BraidValleyFlatWidth`, `BraidMinReach`, `BraidMaxPerDelta`, `BraidMainStem` and `BraidDeltaMaxSlope`.

### Fixed
- Delta braids use the same safeguards as the 1.1.0-dev.12 to dev.15 delta fixes:
  - They stay on land by the shoreline test.
  - Their pieces join the delta's depth clamp and bank zone, so they cannot dig pits inside the delta.
  - The heading check keeps them from cutting across the delta.


Version 1.1.0-dev.15 fixes the root cause of deltas reaching out to sea. The file format version stays 13.

### Fixed
- Deltas, river-mouth fades and delta braids took Rivers' `oceanThreshold` (30 blocks of submerged land, the edge of
  Rivers' ocean zones) for the coast. That edge lies far out past the real shoreline, so a delta's "coast", its apex
  distance, its arms (which ran on until they met that edge) and the mouth fade were all measured from deep water, and
  the arms cut across the whole shallow shelf. The 1.1 arm rework (long, wide-angled arms) and 1.1.0-dev.12 (small and
  shallow deltas kept again) made it show; `DeltaMaxSeaReach` in 1.1.0-dev.14 was measured from the same wrong coast,
  so it could not fix it. They now find the shoreline: the ocean map's blocks of submerged land (Rivers' own measure)
  less the ground's rise above the sea from the terrain estimate, compared with `DeltaShoreDepth` (2 blocks of water).
  Arms end just past the shore, the apex sits inland of it, and the sea reach counts from it.
- The river-mouth fade now covers every stem node from the mouth up to the one holding the shoreline (it covered the
  first 3 only, which no longer reach the shore on long shelves).

### Added
- Config key `DeltaShoreDepth` (2, 0..30 blocks), also on the Config lib page. The shutdown log says how far inland of
  the old ocean-zone edge the delta coasts were found, on average.
Version 1.1.0-dev.14 stops deltas from reaching far out into the sea. The file format version stays 13.

### Fixed
- Deltas could carve far out into open water. Rivers starts a river out at sea (up to 2000 blocks past the coast), and
  shallow deltas held that whole offshore stretch to their shallow cap with a groove, cutting a long channel across the
  shelf; the delta's bank zone and depth clamp also ran all the way out. A delta now reaches at most `DeltaMaxSeaReach`
  blocks (default 48) past the coast: past it every channel near the delta is held to a cut that ends at sea level,
  tapering in over the last 32 blocks, and arm ends stop within it (24 blocks past the first sea sample, less for a
  shorter reach). With Rivers Extended this applies to River Features' own channels only, since its estuary owns the
  river's mouth.

### Added
- Config key `DeltaMaxSeaReach` (48, 8..400 blocks), also on the Config lib page. The shutdown log counts the deltas
  whose stem ran on past it.
Version 1.1.0-dev.13 is a test build that combines the 1.1.0-dev.12 delta terrain fixes and the 1.1.0-dev.12 ConfigLib
fixes (built on separate branches). The file format version is now 13.

### Fixed
- Deep pits inside deltas. Rivers carves a column as deep as the deepest node over it, so a tributary, a trace pocket or
  the full-width stem crossing a shallow delta dug a pit into the plain. Every node near a delta now gets a depth clamp:
  inside the delta's footprint (its arms and the stem from the apex to the mouth, plus 8 blocks) no node carves deeper
  than the delta's own deepest channel (shallow deltas: the plain plus the deepest groove; other deltas: the river's own
  full depth at the mouth). The clamp eases off over 48 blocks outside and never deepens anything.
- Delta arms cutting across the delta. A meandering arm is now kept only if every piece heads within 40 degrees of the
  arm's own course and within 70 degrees of the way to the sea; otherwise the gentler curve or the straight arm is used.
- Small and shallow deltas were almost never kept on wide river mouths (in testing every kept delta was a carving one,
  0/49/0). When no arm fits at the rolled width, the arms are tried again at 0.75, 0.55 and 0.4 of it (never below
  `TributaryMinSize`), which needs smaller angles; the delta is only dropped when none fits.
- ConfigLib page: hovering a setting with a long description (for example `MaxRiverLengthBlocks`) could send a fullscreen
  game to the tray. The single-line tooltip ran past the game window, so ImGui opened it as a separate window. Tooltips
  now wrap and stay inside the game window, and page messages are shown as plain text.

### Changed
- The shutdown log now always has a delta braid line. With `BraidsEnabled` false (the default) it says that braids are
  off and how to turn them on. This is why no braid was found: none is made or logged while braids are off.
- `/rffind braid` with no hits says whether braids are off or on, and what to check.
- New shutdown log line: deltas by type rolled and kept (small, carving, shallow), deltas kept only with narrower arms,
  nodes given a delta depth clamp, and arm meanders straightened because they headed across the delta.

### Added
- `DeltaCarvingShare` (0.333): the delta type split is now three weights, small / shallow / carving (0.334 / 0.333 /
  0.333), normalised so they need not add up to 1. Older files get carving = 1 - small - shallow, so their split stays
  the same. The ConfigLib page shows the resulting split in percent.
- Rapids tuning keys (defaults are the former built-in values): `RapidChance` (0.35), `RapidMinSlope` (0.08),
  `RapidMaxSlope` (1), `RapidMinRiverSize` (6), `RapidMaxPerRiver` (3), `RapidKeepClear` (150).

Version 1.1.0-dev.11 un-pauses braids and moves them into deltas. Version 1.1.0-dev.10 was a test build that combined the
delta arms rework and the sandy and rocky river character (both first built as 1.1.0-dev.9 on separate branches). The file
format version stays 12.

### Changed
- Braids now form on delta reaches (`BraidsEnabled`, still off by default). On each wet delta arm and on the main stem
  between the coast and the apex, 1 or 2 shallow side channels split off and rejoin the reach, with sand and gravel bars
  between them. Only flat deltas get them: the ground along the reach, and out to the far edge of the side channels on
  each side that gets one, must be gentle (`BraidDeltaMaxSlope`, 0.04 blocks per block); a steep side gets no side
  channel. They follow the centre line Rivers carves for the reach, keep land from their reach, from each other,
  from the other arms and from other rivers and lakes, and stay on low land. Outer arms put their side channels on the
  side away from their neighbours. Version 1.1.0-dev.11.
- Braid bars are laid before the delta bank character, so bars inside a delta keep their sand and gravel look. Gravel bar
  tops above the water get sparse very short or short grass.
- The old main-stem braids (wide rivers in long, flat valleys) almost never fit and are now behind `BraidMainStem`
  (default `false`).
- Delta braid side channels use the corrected bed cap: their bed sits 1 block under the water on shallow deltas and
  1 or 2 blocks elsewhere, never at the water level, so they hold water and stay connected to their reach.

### Added
- Config keys `BraidDeltaChance` (0.5), `BraidMaxPerDelta` (2), `BraidDeltaMaxSlope` (0.04) and `BraidMainStem` (false). The shutdown log's
  `delta braids` line counts every delta reach by outcome.
- Sandy and rocky river character (off by default: `RiverCharacterEnabled`). Experimental: each river reach is
  sandy, rocky or mixed, from its bank slope, valley relief, width and distance from the sources, leaned by the local
  rock (soft sedimentary rock sandier, hard crystalline rock stonier). Sand, or gravel with cobblestone and bare-rock
  patches, replaces the top block of the river bed and of a bank strip beside the water, so it stays exposed instead of
  sitting under soil or grass. The strip follows the channel Rivers carves, varies in width along the river and has a
  ragged outer edge; the character changes smoothly between reaches. Tuning keys `RiverCharacterBankWidth` (3) and
  `RiverCharacterRockyBias` (0). `/rffind river-sandy`, `river-mixed` and `river-rocky` find reaches. Version 1.1.0-dev.9.
- Optional in-game settings page for the Config lib mod: every key of `riverfeatures-rivers.json` and
  `riverfeatures-lakes.json` with its range, default and meaning. Save writes the files through the mod's own code (same
  clamping, unknown keys and `ConfigVersion` kept, no YAML file). Lakes-file changes apply to new chunks at once, and
  rivers-file changes when the world is loaded again. Works in single player and for a LAN host. Without Config lib
  nothing changes. Version 1.1.0-dev.8.
- Braided channels on wide, flat valleys (off by default: `BraidsEnabled`). Experimental: on a wide main stem crossing
  a long, flat valley floor, one to three shallow side channels split off and rejoin the river, with gravel and sand
  bars between them. At most one braid per river; `/rffind braid` finds them.
- Rapids on rivers cutting through steep ground (off by default: `RapidsEnabled`). Experimental: a short band where
  the bed rises to one block under the water, over gentle ramps, with scattered rocks in the water and loose boulders
  on the banks. The water surface stays at sea level (Rivers places all river water there). `/rffind rapids` finds them.
- Config flags `BraidsEnabled`, `RapidsEnabled` and `FansEnabled` in `riverfeatures-rivers.json`
  (default `false`). The file format version is now 11.
- Alluvial fans where dry rivers and small tributary tips leave steep ground (off by default: `FansEnabled`).
  Experimental: at the slope break (measured on the landform away from Rivers' flattened valley), 2..4 short dry
  distributaries spread from the apex and a cone of gravel, then sand, with sparse loose rocks near the apex, covers the
  dry land below it. Tuning keys `FanChance` (0.5), `FanMinUpSlope` (0.06), `FanMaxDownSlope` (0.025), `FanKeepClear`
  (150) and `FanMaxStreamSize` (14); the shutdown log counts why nodes got no fan. `/rffind fan` finds them.
  **Paused:** fans looked unnatural in testing and stay off; see Changed.
- `TerrainRules.SlopeAlong`: estimates the ground slope along a channel from the terrain estimate (used by braids and
  rapids).
- `docs/CASCADES.md`: design note for waterfalls (not implemented).
- Braid diagnostics in the shutdown log (`BraidsEnabled` only): per river, the furthest check a candidate reach passed;
  per candidate reach, the rule that rejected it; the longest stem, widest reach and least slopes seen; braids planned
  outside the region margin; and bar columns left alone because the ground is above or below the water band.
- Braid tuning keys in `riverfeatures-rivers.json` (experimental, defaults unchanged): `BraidKeepClear` (200),
  `BraidMinWidthShare` (0.6), `BraidMaxSlope` (0.02), `BraidValleyFlatWidth` (2) and `BraidMinReach` (300).

### Changed
- Deltas split into arms. The river no longer runs on at full width through its delta with thin channels hugging it: at
  the apex it divides into arms that leave to the left and right at clear angles (at least 20 degrees from the main
  stem, at most 58 from the sea direction), each with its own mouth. The main stem past the apex narrows to about one
  arm's width (mouth width / sqrt(channels), 1.15..2 x an arm), so the arms are balanced. Arms keep at least
  `DeltaArmGap` (new key, default 16) blocks of land from each other and from the stem's real course, only move
  apart toward the sea, and their meanders are checked against each other and the stem, so no two arms run side by side
  or merge again. An arm that cannot keep the gap is left out. With Rivers Extended installed the stem keeps its
  width (its estuary owns the river mouth). New chunks only. Version 1.1.0-dev.9.
- Alluvial fans are paused: `FansEnabled` stays off by default (no upgrade turns it on) and with it off no fan code runs
  in world generation. Dry rivers are no longer fan sources unless the new key `FanFromDryRivers` (default `false`) is
  on. The file format version is now 12.
- Rapids: the band no longer gets a cobblestone and gravel bed across its whole width. About a third of it (25..45%)
  gets scattered rocks instead: small cobblestone and gravel bars on the bed and boulders of 1..3 blocks, apart from each
  other, up to the water surface (one block may stick out). A lane at least 5 blocks wide along the middle is always open
  water, and a groove 2 blocks deeper runs along the channel centre.
- Rapids lean to one bank: on channels wide enough, the open lane and the deeper groove shift toward the left or right
  bank (chosen per rapid, 25..55% of the half-width), easing in and out at the band's ends with a gentle sway. Their
  outer edge keeps at least max(3 blocks, 15% of the channel width) from the bank, and more rocks gather on the opposite
  side. The narrowest channels (half-width under 7) keep a centred lane.
- `modinfo.json`: game dependency is now `1.22.7` (was `1.22.0`) and the author is `ChichBleD2`.

### Fixed
- Rapids dammed the river: the band's bed ended at the water surface block (sea level - 1), so the river was split into
  separate pools by a dry bar of gravel and stone. The bed now stays at least one block under the water (top block at
  sea level - 2 or lower) across the band and its ramps.
- Rapids could lose or block their flow channel. Rivers carves each node along three jittered segments (up to 40
  blocks sideways, `segmentsInRiver` / `segmentOffset`), but rapids laid their open lane, groove and rocks out across
  the node's straight axis, so on a bending river the lane could sit on the bank while rocks filled the real channel.
  Rapids now follow the carved centre line, the same for the bed and the rocks, and the channel comes first: a lane of
  max(5 blocks, 30% of the channel width) plus one column each side is never given rocks, rocks fill at most 60% of the
  rest (the excess is skipped), and rivers too narrow for lane and rocks get no rocks. Rocks fade in from none at both
  ends of the band; the ramps rise at most half a block per block and the rapid keeps 40 blocks from its node's ends,
  so the bed meets the river upstream and downstream without a step.
- Braided side channels had the same off-by-one bed cap: 1-deep side channels had no water and 2-deep ones only one
  block. They now use the rapids bed cap, so they hold 1 or 2 blocks of water as planned.
- The 1.0.1 version bump had also relabelled 1.0.0 history. The 1.0.0 changelog heading is restored, and messages and
  notes say again that erosion was removed and plain lakes deferred in 1.0.0.

## 1.0.1 (2026-12-06)

### Changed
- Mod icon (`modicon.png`) added and packed into the mod zip.
- `modinfo.json` now lists the author and the website (GitHub repository).
- README and docs link to the renamed repository (ChichBleD2/RiversFeature).

## 1.0.0 (2026-12-05): first public release

First public release of River Features, an add-on for **Rivers 5.0.2** on Vintage Story **1.22.7**. Earlier development
builds (two separate prototypes, then a merged build numbered 2.0.0 internally) were never published; their log is in
[docs/HISTORY.md](docs/HISTORY.md).

### River network
- **Hierarchy and length:** the longest upstream path becomes the main stem. Secondary branches at forks get a shorter
  budget, and tributaries are narrower than the river they join. *River length* (default 10,000 blocks) sets a growth
  cap through Rivers' `maxNodes`, in memory only. Most rivers end sooner; in test worlds the longest reached about
  10,000 to 11,000 blocks even with higher caps. The cap never drops below Rivers' `minNodes`, so a short setting cannot
  remove every river.
- **Tributary spacing:** tributaries that run right beside another channel, including one leaving a fork almost
  parallel to the main stem, are cut back.
- **Deltas** on land at the real coast: small, carving or shallow, each with a size and a character (sandy, marshy,
  overgrown, dry, intermittent, rocky) leaned softly by the local climate.
  - Channels keep at least 12 degrees apart, meander gently as one linked chain (so Rivers rounds the bends), and stay
    within 65 degrees of the sea direction.
  - Shallow deltas have 1 to 3 blocks of water and a deeper groove per channel, and deepen gradually 160 to 320 blocks
    up the river.
  - River mouths stop carving at sea level.
- **Oxbow lakes** beside bends, some dry, on flat ground, clear of other rivers and of each other. Each tries up to five
  placements before it is left out.
- **Traces of the past:** abandoned dry channels, backwaters and floodplain pockets.
- **Source lakes:** Rivers' lakes at river sources reshaped into oval, finger, winding, lobed or teardrop lakes, kept
  32 blocks of land clear of other channels.
- **Dry rivers** (wadis) where rainfall is low, and **calm headwaters** whose flow speeds up downstream.
- **Climate:** read from the game's climate map, or from a climate source another mod registers
  (`ClimateSources.Register`). `ClimateInfluence` sets how strongly it leans delta looks and trace kinds.

### Terrain pass
- **Swamps** on low, flat, rainy ground, with water pockets, peat and marsh plants. Their outlines are noise-shaped
  (`SwampEdgeNoise`, default 0.6): the swamp noise is warped and the edges wander, so large swamps show no round blobs
  or straight bands along rivers, coasts and slopes. This only ever shrinks a swamp.
- **Delta banks:** bank material (sand, mud, gravel, rock) and plants matching each delta's character.
- **Structure check:** ruins, BetterRuins buildings and trader camps are not placed in water, half-submerged, or on
  islands and spits. A shore on one or two sides is fine, and lava does not count as water.

### Commands, settings and logs
- `/rffind <kind>` finds the nearest deltas (by shape or look), oxbows, source lakes, traces, dry rivers and swamps.
- `/rffind river [all] [min] [max]` lists rivers near you by main-stem length, with a count / min / avg / max summary.
  Distances are from you, and after a far teleport it says when nothing has been generated near you yet.
- `ModConfig/riverfeatures-settings.txt` is rewritten at every start: every key of both config files with its current
  value, default, range and meaning.
- Two config files: `riverfeatures-rivers.json` (river network) and `riverfeatures-lakes.json` (terrain pass). Unknown
  keys are kept, unreadable numbers fall back to the real defaults, and keys of removed features are dropped.
- World-creation settings on the *Rivers & Lakes* tab: Swamps, Source lakes, Lake shapes, River length, River deltas,
  Oxbow lakes, Dry rivers.
- Shutdown summary lines in the server log. Each Rivers region is counted once even when Rivers rebuilds it.
- If a Rivers region fails to build (its rivers would be missing), the error is logged once. The shutdown log counts
  regions built, regions with no rivers and failed builds.

### Compatibility
- **Plains and Valleys** (1.0.13) is supported. Its landforms are read from the game's landform list like vanilla ones,
  so the terrain checks for deltas, oxbows, traces and headwaters see its flatlands, wetlands and mountains as they
  are. All 39 of its landform curves were checked and are readable.
- **Any landform mod:** landforms whose terrain curve cannot be read are named once in the log, instead of silently
  blocking features where they dominate. The startup line reports how many landforms were read.
- **Rivers Extended** (checked against 0.1.0):
  - Its estuaries shape each river's own mouth, so River Features' mouth fade stays off there.
  - River Features' deltas stay on beside them (`DeltasWithRiversExtended`, default true).
  - Its estuary extension takes every unparented river node for a river mouth, which would include River Features'
    oxbows, traces and delta channels. River Features patches that one method (`TryExtendMouth`) so it skips River
    Features' own chains; if the method is missing in another version, the log warns and names the setting to change.
  - River Features' per-region state survives a region being built inside another region's build, which Rivers
    Extended's cross-region sampling can cause.
  - Rivers Extended's own RainfallSpawn sets the river spawn chance to 0 below rainfall 0.2, so dry regions get no
    rivers by its design.
- **Continental Worlds** works with it but is not required.
- The structure water check is attached per world, so it also works in a second world of the same game session.

### Removed or deferred
- **Erosion** (gullies, rounded ledges) is removed. Its four keys are dropped from an existing config with one log line.
- **No writes to other mods' configs:** River Features never writes Rivers' `rivers.json` (the old `RiverSpawnChance`
  mirror is gone) and never reads or changes Rivers' `riverSpawnChance`.
- **Plain standalone lakes** are deferred: switched off by `PlainLakes: false`, with the code and keys kept.
- **Flow-through lakes** (linking rivers into nearby lakes) were tried during development and dropped, because lakes
  can only be estimated when Rivers plans its rivers. Their keys (`FlowThroughLakes`, `LakeLink*`) are removed from a
  development config at the next start. Flow-through *river* lakes, an older idea, were removed earlier; their key is
  ignored.
- Old config files of the prototypes are no longer migrated.
