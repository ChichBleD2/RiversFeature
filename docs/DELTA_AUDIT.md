# Delta count audit and settings for longer rivers (1.1.0-dev.17)

## 1. Why fewer deltas show up in `/rffind`

Source: the `[RiverFeatures]` shutdown lines of the last six test sessions (`%APPDATA%\VintagestoryData\Logs`
and `Logs\Archive`), and the delta code (`RiverNet.CoastDelta`, the delta loop in `RiverHierarchySystem`).

| Session | Build | World | Rivers | Mouths at a coast | Deltas rolled | Deltas kept |
|---|---|---|---|---|---|---|
| 17:14 | dev.11 | another save, Watersheds on | 78 | 0 (no ocean map: 78) | 0 | 0 |
| 17:29 | dev.13 | dark kingdom lands | 82 | 68 | 27 | 20 |
| 17:50 | dev.14 | creepy village tales | 23 | 21 | 8 | 3 |
| 18:21 | dev.15 | chichbleds adventure tales | 12 | 10 | 6 | 4 |
| 18:57 | dev.16 | creepy village tales-2 | 7 | 7 | 5 | 2 |

Every session built exactly one Rivers region (32768 x 32768 blocks) and every one was a different save.

### Root causes, largest first

1. **Fewer rivers in the worlds tested, not a newer filter.** River mouths per session fell from 68 to 7 because each
   test used a different world. Rivers plants rivers only in coastal zones (`riverSpawnChance` per zone, read in
   Rivers' `GenerateZones`). A world with little coast in the explored region has few rivers, so it has few deltas.
   Kept deltas per mouth stayed between 14 and 40% in every build: 29%, 14%, 40% and 29%. Nothing in the data shows a
   per-build drop.
2. **The per-mouth roll.**
   - The chance is `DeltaChance` (0.35) x (0.5 + mouth width / Rivers' `maxSize`), so about 25 to 35% of mouths try a
     delta at all.
   - `DeltaMinRiverSize` (30) also removes every mouth narrower than 30. Rivers' `minSize` is 14 in your
     `rivers.json`, so many mouths never qualify.
3. **Rolled deltas whose arms all fail: 3 of 5 in dev.16, 2 of 6 in dev.15, 5 of 8 in dev.14.** A delta is kept only
   if at least one arm passes all three checks:
   - It reaches water within its run.
   - It keeps `DeltaArmGap` from the stem and the other arms.
   - Its banks stay within `DeltaMaxRise` (6) above the sea.
   In dev.16 both Braided rolls were lost: their apex sits 1.6 x further inland, where the ground is higher than 6
   blocks, so every arm failed `DeltaMaxRise`. **Fixed in dev.17:** a Braided delta whose arms all fail there is tried
   again at the usual apex distance. Its braided stretch still runs on up the stem.
4. **Watersheds breaks the terrain estimate.** With Watersheds on (17:14), River Features could not bind the landform
   map ("terrain estimate unavailable (GenMaps.landformsGen)") and found no ocean map. Every mouth was skipped, so
   there were 0 deltas. Keep Watersheds off with River Features.

Not causes:
- `FeatureLog` keeps up to 50000 entries per session, and every kept delta is logged once per region build.
- The region-edge check (64 blocks plus the bank reach) is small next to a 32768-block region.
- Feature-claim and keep-clear collisions run after deltas (oxbows, traces, braids and rapids keep clear of deltas,
  not the other way round).
- `DeltaShoreDepth` moved the coast about 32 blocks inland on average (dev.16 log) and never lost a mouth: "river
  mouths faded at the coast" equals the mouth count in every dev.15/16 session.

### Exact counts from now on

dev.17 adds one shutdown line, `1.1.0-dev.17 river mouths by delta outcome`. It gives, per mouth:

| Outcome | Meaning |
|---|---|
| TooNarrow | The mouth is below `DeltaMinRiverSize`. |
| Chance | The delta roll missed. |
| NoCoast | No shoreline within 2000 blocks of the mouth. |
| StemTooShort | The stem ends before the apex distance. |
| NoArmFits | Every arm failed. Per arm tried, the line also counts ArmNoSea, ArmCrowded, ArmTooHigh and ArmCrossesRiver. |
| BraidedRetry | A Braided delta was tried again at the usual apex distance. |
| Planned | At least one arm fits. |
| Outside | Too close to the Rivers region edge. |
| Kept | The delta was placed. |

The line also gives the number of mouths without an ocean map.

## 2. Test boost (applied to your `riverfeatures-rivers.json`)

Your previous file is saved next to it as `riverfeatures-rivers.json.before-braid-boost`. Copy it back to undo.

**Reverted (1.1.0-dev.21, 2026-12-09):** the boost is no longer active. `riverfeatures-rivers.json` was restored from
`.before-braid-boost` and holds the normal values in the "Was" column. The table is kept as a recipe for later tests.

| Key | Was | Test value | Effect |
|---|---|---|---|
| `DeltaChance` | 0.35 | 1.0 | Every qualifying mouth tries a delta. |
| `DeltaMinRiverSize` | 30 | 14 | Every Rivers mouth qualifies. |
| `DeltaSmallShare` / `DeltaShallowShare` / `DeltaCarvingShare` / `DeltaBraidedShare` | 0.334 / 0.333 / 0.333 / 0.333 | 0.05 / 0.05 / 0.1 / 1.0 | About 83% of deltas are Braided. |
| `BraidsEnabled` | true | true | |
| `BraidRiverChance` / `BraidDeltaChance` | 0.35 / 0.5 | 1.0 / 1.0 | Every stretch that fits gets a braid. |
| `BraidFlatSlope` / `BraidMaxRise` / `BraidMinRiverSize` | 0.03 / 6 / 10 | 0.05 / 10 / 8 | More ground and more rivers qualify. |
| `BraidSpacing` | 160 | 96 | Braids sit closer together. |

"Marshy" is a delta look (climate), not a delta type, so it has no share to lower. Make a new world, or explore far
from the old area, because only newly generated Rivers regions change. Then use `/rffind delta-braided` and
`/rffind braid`.

## 3. Settings for longer, larger rivers

### World creation (Vintage Story 1.22.7, codes read from VSSurvivalMod)

| Setting | Default | Recommended | Why |
|---|---|---|---|
| `landcover` | 0.975 (97.5%) | 0.85 to 0.9 | Rivers start only in coastal zones. 97.5% land leaves little coast, so most regions have few rivers. A little more ocean gives more river mouths and more deltas. Going much lower shrinks continents and shortens rivers. |
| `oceanscale` | 5 (500%) | 5 | Large ocean and land shapes, so continents stay big enough for long rivers. |
| `landformScale` | 1.0 | 1.4 to 1.6 | Bigger landforms mean longer, wider plains and valleys. Rivers run straighter, and the flat-ground checks for deltas, braids and oxbows pass more often. |
| `upheavelCommonness` | 0.3 | 0.1 to 0.2 | Fewer upheaval mountain belts: more flat, low ground near rivers. |
| `worldWidth` / `worldLength` | 1,024,000 | 1,024,000 (keep it at least 102,400) | One Rivers region is 32,768 blocks. Bigger worlds do not make rivers longer. |
| `globalPrecipitation` | 1 (Normal) | 1 to 1.5 | Only matters with Rivers Extended: its rainfall spawn gives no rivers below rainfall 0.2. It also leans delta looks. |
| River length (River Features' world option) | Default (file) | Default, or 10000 | Rivers top out around 10,000 to 11,000 blocks even at 15,000 or 20,000. |

### Rivers (`rivers.json`: River Features never writes it, so edit it yourself if you want these)

| Key | Yours | Suggestion | Why |
|---|---|---|---|
| `riverSpawnChance` | 0.2 | 0.25 to 0.3 | More rivers per coastal zone, so more mouths. Much higher crowds rivers (`riverPaddingBlocks` 128 apart) and shortens them. |
| `minSize` / `maxSize` | 14 / 50 | 14 / 50 | Already wide. Raising `minSize` above `DeltaMinRiverSize` makes every mouth qualify for a delta. |
| `maxValleyWidth` | 150 | 150 to 200 | Wider valleys give flat room for braids and oxbows. |
| `maxNodes`, `minLength`, `lengthVariation` | | leave | River Features sets `maxNodes` in memory from `MaxRiverLengthBlocks` / (`minLength` + `lengthVariation` / 2), so length follows `MaxRiverLengthBlocks`. |
| `zoneSize`, `zonesInRegion`, `RegionSize` | | leave | They change the region grid, which breaks existing worlds. |

### River Features (`riverfeatures-rivers.json`, after testing)

| Key | Default | Suggestion |
|---|---|---|
| `MaxRiverLengthBlocks` | 10000 | 10000 (more rarely helps) |
| `TributaryLengthShare` | 0.6 | 0.7 for longer side branches |
| `DeltaChance` / `DeltaMinRiverSize` | 0.35 / 30 | 0.5 / 20 for noticeably more deltas without every mouth getting one |
| `DeltaMaxRise` | 6 | 6 to 8. Higher allows deltas on higher coasts, but arms then cut deeper through banks. |
| Braids | as shipped | Keep the shipped values. The test boost is for finding them only. |

### Compatibility notes

- **Plains & Valleys 1.0.13** is a content patch with no config. It favours open plains and valleys, which suits long
  rivers and the flat checks. Use it on its own, not together with Conquest, since both reshape landforms.
- **Conquest Landform Overhaul 1.0.4:**
  - With Config lib installed, its YAML (`landformoverhaul.yaml`) never applies. Its setting names contain spaces,
    Config lib fails to parse them, and the whole landform patch is dropped, so worlds use Conquest's defaults.
  - Do not tune Conquest through the YAML until that is fixed upstream.
  - Its below-sea landforms (islands, cliffs) need no change on the River Features side.
- **Rivers Extended 0.1.0:**
  - Keep `DeltasWithRiversExtended` true.
  - Its `EstuaryExtension` owns the river's own mouth. River Features' deltas are separate chains, which its estuaries
    skip.
  - Its `RainfallSpawn` curve (multiplier 0 below rainfall 0.2) removes rivers in dry climates, so a drier world gives
    fewer rivers and deltas.
- **Watersheds 7.0.6:** keep it off with River Features. See root cause 4.
