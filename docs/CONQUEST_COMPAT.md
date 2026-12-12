# Conquest Landform Overhaul 1.0.4: lake settings and River Features

Audit date: 2026-12-08. Checked against River Features 1.1.0-dev.7 (`feature/fans` @ e6a13cf), Rivers 5.0.2, Config lib 1.13.2,
Conquest Landform Overhaul 1.0.4 (`landformoverhaul`), and the server logs of the 2026-12-08 test sessions (world height 320, sea level 138).

## 1. The lake weights in `landformoverhaul.yaml` were never applied

Every test session that had Config lib installed logged this warning:

```
[Config lib] Exception on creating patch to asset 'landformoverhaul:patches/landforms.json'.
SimpleExpressionEngine.SyntaxException: Unexpected characters at end of expression
   at ConfigLib.NumberPatch..ctor(...) Config\Patch.cs:line 437
```

The cause is in Conquest's `assets/landformoverhaul/config/configlib-patches.json`. Each patch value is the name of a
setting, such as `"5/value/weight": "cr lake"`. Config lib 1.13.2 parses that value as a math expression, and a name with a
space cannot be parsed. Tested against the installed `configlib.dll`: `MathParser.Parse("cr lake")` throws the same
`SyntaxException`, while `"cr_lake"` parses.

Config lib builds all of an asset's patches in one constructor, so one bad name drops the whole asset. None of the
values in `ModConfig/landformoverhaul.yaml` reach the game: not `Large Lake Weight: 0`, not `Small Lake Weight: 0`, and not
any other weight. Every world generated so far used Conquest's built-in defaults (large lake 1.5, small lake 0.5, island 5,
and so on).

| Session (archive folder)      | Conquest | Config lib | Patch error | Effective lake weights |
|-------------------------------|----------|------------|-------------|------------------------|
| 2026-12-08 22:09              | yes      | yes        | yes         | defaults (1.5 / 0.5)   |
| 2026-12-08 22:17              | yes      | no         | n/a         | defaults (1.5 / 0.5)   |
| 2026-12-08 22:28 (latest log) | yes      | yes        | yes         | defaults (1.5 / 0.5)   |

So the drop in giant lakes that was seen with the weights at 0 did not come from that setting. It came from seed or
location variance, from a different world, or from something else.

Ways to really change Conquest's weights. Each one needs the user's decision, and River Features changes none of them:

1. **Report it upstream (recommended).** Conquest should rename its setting codes without spaces (for example `cr_lake`), in
   both the `patches` and `settings` sections of its `configlib-patches.json`. After that the YAML works as intended.
2. **Make a local copy of Conquest with the codes renamed.** Use it only on this PC and never redistribute it.
3. **Write a small local content mod** that patches `game:worldgen/landforms.json` after Conquest
   (`"op": "replace", "path": "/variants/5/weight", "value": 0`, and the same for the other indices). This is fragile,
   because the path is a list index. It only holds while Conquest's variant order (lake = 5, small lake = 6, island = 7,
   cliffs (4)/(5) = 12/13, rough cliffs (4)/(5) = 18/19) and the load order stay as they are now.

## 2. Which Conquest landforms make large still-water bodies

The game fills all open space below sea level with water. In a Conquest world, any landform whose ground sits below sea
level becomes standing water at sea level. Rivers keeps river water at sea level too (Rivers' `NewGenTerra` fills carved
air below `seaLevel` only). The two water surfaces therefore always match where a river meets one of these basins:
there is no vertical step at the junction.

The table below is River Features' own estimate (`TerrainModel`), built from each landform's `terrainYKey` curve. Column
"solid at sea" is the solid share at sea level, and "ground" is the 0.5 crossing. Heights are on a 256-high world with
sea level 110; for this 320-high world, multiply by 1.25 (sea level 138).

| Landform (Conquest setting)                  | Default weight | Solid at sea | Ground | Effect                                   |
|----------------------------------------------|---------------:|-------------:|-------:|------------------------------------------|
| `cr lake` (Large Lake Weight)                | 1.5            | 0.28         | 106    | shallow lake basin, 3-4 blocks deep       |
| `cr lake1` (Small Lake Weight)               | 0.5            | 0.49         | 110    | marsh-like, about at sea level            |
| `cr island` (Island Weight) + mutations      | 5              | 0.28-0.38    | 97-101 | deep basin (10+ blocks) with islands      |
| `cr cliffs4` (Cliff (4) Weight)              | 4              | 0.30         | 97     | deep basin under three-step cliffs        |
| `cr cliffs5` (Cliff (5) Weight)              | 4              | 0.09         | none*  | "from deep sea level": mostly deep water  |
| `cr roughcliffs4` (Rough Cliff (4) Weight)   | 2.5            | 0.30         | 97     | as cliffs (4)                             |
| `cr roughcliffs5` (Rough Cliff (5) Weight)   | 2.5            | 0.09         | none*  | as cliffs (5)                             |
| `cr mountains` mutations 3-6 (chances)       | of 5           | 0.00-0.76    | 0-160  | mutations 5/6 start "from deep sea level" |

\* The curve never reaches 0.5. The terrain comes from octave noise alone, so the estimate reads it as deep water.

Climate-limited landforms (dunes, pillars, crevasses) are left out of the table. Without them, the landforms that sit
mainly below sea level make up roughly a fifth of Conquest's default weight: lakes 2, island 5, cliffs (4)/(5) 8, rough
cliffs (4)/(5) 5, out of about 113. **The two lake weights are the smallest part of that.** Island and the "(4)"/"(5)"
cliff variants are larger sources of big inland water.

## 3. What River Features assumes, and what Conquest changes there

| Area                                   | Assumption in the code                                                                                       | With Conquest (any weights)                                                                                                                       |
|----------------------------------------|--------------------------------------------------------------------------------------------------------------|---------------------------------------------------------------------------------------------------------------------------------------------------|
| Terrain estimate (`GameTerrain`, `TerrainEstimate.cs`) | Reads **every loaded landform** from `NoiseLandforms.landforms` after all JSON patches; no landform codes are hard-coded. | Works. The log shows "terrain estimate bound (… 51 landforms)" with no unreadable curves. A weight of 0 only means the landform is never picked. |
| Sea level / world height (`WorldScale`, `TerraGenConfig.seaLevel`) | Sea level comes from the game, and distances scale with world height.                                     | Conquest changes neither. Basins fill to the same sea level as Rivers' water.                                                                      |
| Layer A keep-clear (braids, rapids, fans, deltas, oxbows) | Keeps clear of Rivers' **lake nodes** (`IsLake`). Landform basins are not nodes.                         | Landform basins are screened by the terrain estimate instead. An oxbow in a basin fails the relief check (sea level against a low floor). Rapids need a bank slope of 0.08 or more. Braids need flat banks. Deltas need the ocean map, which Conquest does not change. |
| Layer B carve (rapid bed cap, dry channels, delta depth) | Caps Rivers' bank factor, so it can only **remove** carving and never adds ground.                       | In a basin with no ground up to sea level the cap does nothing, so there are no dams or steps in open water.                                        |
| Layer C surfaces (lakes, swamps)        | Columns at or below sea level count as **Ocean**, with an `OceanBuffer` (10) keep-out (`ColumnExclusions.ComputeNearOcean`). | Conquest basins count as ocean, so River Features' own lakes and swamps stay 10 blocks or more away from them. The log's "ocean 420490" skips include them. |
| Layer C surfaces (braid bars, fans)     | Skip any column that holds water (`WaterTopAt >= 0`) and columns near River Features lakes.                  | Basin water is skipped.                                                                                                                            |
| Layer C surfaces (rapids)               | Puts gravel or cracked rock on the bed under water. Boulders only where the water is at most `RapidRocks.MaxBoulder` deep. | If a rapid band reaches a basin edge, it can only re-texture the submerged floor there. That is cosmetic, and nothing is raised in deep water.      |

**Conclusion: no code guard is needed for correctness.** Zero, low or default Conquest lake weights cannot cause steps at
river-lake junctions, cut-off water, or dams. Lowering the lake, island or cliff (4)/(5) weights only means fewer basins.
River Features then has more land that passes its checks, so it may place slightly more oxbows, swamps and rapids.

### Coverage note (not a regression)

For landforms whose curve never reaches 0.5 (cliffs (5), rough cliffs (5), mountain mutations 5 and 6), the terrain
estimate reads "deep water" even where the noise builds land. The effect is conservative for oxbows and deltas
(rejected), braids (rejected) and rapids (none placed). The one non-conservative effect is on headwater trimming: it
reads no rise there, so a headwater on such noise-built high ground is not trimmed (slowing is by distance and is
unaffected). That matches plain Rivers behaviour there. A possible later improvement is to treat such curves as "unknown terrain" in
`GameTerrain.Bind`. That needs an in-game check first, so it is not part of this audit.

## 4. Recommended settings

These only take effect once Conquest's ConfigLib patch works again (section 1). Weights are Conquest's.

| Goal                         | Setting                                   | Recommended         | Why                                                                     |
|------------------------------|-------------------------------------------|---------------------|-------------------------------------------------------------------------|
| Fewer giant lakes            | Large Lake Weight                         | 0 – 0.5             | Shallow basins. Safe at 0.                                               |
|                              | Small Lake Weight                         | 0.25 – 0.5 (keep)   | Sits at sea level: small marshy water, a good look next to rivers.       |
| Fewer big inland water areas | Island Weight                             | 1 – 2 (from 5)      | Largest below-sea source: deep basins with islands.                      |
|                              | Cliff (4) / Cliff (5) Weight              | 1 – 2 each (from 4) | Basins under cliffs, the second largest source.                          |
|                              | Rough Cliff (4) / Rough Cliff (5) Weight  | 1 each (from 2.5)   | Same, rough variant.                                                     |
|                              | Mountain Mutation Chance (5) / (6)        | lower if needed     | "From deep sea level" mountains: lakes between peaks.                    |
| Keep everything else          | Mountain/Foothill/Hill/Plain weights       | defaults            | No River Features dependency.                                            |

Do not set every below-sea landform to 0 at once. Rivers starts rivers at the **ocean map** (`oceanThreshold`), not at
landform basins, so the number of rivers does not depend on these weights. The lakes do give the landscape most of its
low wetland ground, though, and the swamps of River Features need flat land at about sea level (`MaxRiseAboveSea`).

Other lake and basin settings worth knowing (none of them should need changing for Conquest):

- `rivers.json` `lakeChance` (0.1, Rivers' own source lakes) and `riverfeatures-rivers.json` `SourceLakeChance` (-1 =
  Rivers' value), `LakeRiverClearance` (32): these are the river-network lakes, separate from Conquest's basins.
- `riverfeatures-lakes.json` `OceanBuffer` (10): the keep-out between River Features' lakes and swamps and any water at or
  below sea level, Conquest basins included. Raise it to 14-16 if swamps hug Conquest lakes too closely.
- `riverfeatures-lakes.json` `PlainLakes` (false): River Features' own plain lakes stay off. If Conquest lakes are
  reduced and more still water is wanted, these are the controlled alternative (`LakeChance`, `LakeMaxRadius` 48).
- World settings `landformScale` and `upheavalRate` (world creation) also change how large and how frequent below-sea
  areas are.

## 5. Settings changed mid-game

Conquest weights and River Features' Rivers-side settings only affect terrain generated afterwards. Rivers plans its
network per region, so new rivers next to old ones can meet at seams. Test on a new world.
