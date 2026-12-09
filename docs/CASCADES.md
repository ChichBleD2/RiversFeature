# Cascades: design note (1.1, not implemented)

Status: design only. No cascade code exists yet.

## What Rivers allows

These findings come from reading Rivers 5.0.2's IL (the installed `rivers_5.0.2.zip`, method `NewGenTerra` column
carving). They match the Rivers source on GitHub for 5.0.2.

- **The water surface is fixed.** Water is placed only where `posY < TerraGenConfig.seaLevel`. The top water block is
  always at `seaLevel - 1`, in every river column and every segment. No per-river, per-node or per-segment water height
  exists.
- **The bed comes from the bank factor.** A river column (`RiverSample.riverDistance <= 0`) is carved to air between
  `baseline - bankFactorBlocks` and `baseline + bankFactorBlocks * topFactor`, where:
  - `baseline = seaLevel + RiverConfig.heightBoost`;
  - `bankFactorBlocks = (int)(RiverSample.bankFactor * (mapSizeY - seaLevel))`.

  So a lower bank factor gives a shallower bed without moving the water. `DryChannels` already relies on this for dry
  rivers, shallow deltas, braids and rapids.
- **Node speed only affects flow.** `RiverNode.speed` only scales `RiverSample.flowVectorX/Z`, which end up in the
  chunk's flow vectors (`ModDataCache.GetFlowVectors`, used by `TesselateFlow`). It is the water's flow, not its height.

**Consequence:** a real step in the river's water level needs a replacement for Rivers' carver. That is out of scope, and
it would break the rule of building on top of Rivers.

## Options

### 1. Real water-level steps (rejected)
This would need a water height per segment in `RiverSample` and a patched `NewGenTerra` column loop. Neither exists, so
it means replacing Rivers' terrain generation. Not feasible as a layer.

### 2. Waterfall down an existing cliff (recommended)
A terrain-pass feature, built the same way as `BraidSurface` / `RapidSurface`:

- **Where:** a river node (planned in `SizesPostfix`, like rapids) whose bank, within a few blocks of the channel edge,
  is a cliff. The cliff is found with `TerrainRules.SlopeAlong` or `HeadwaterRise` on the bank line, or with the chunk's
  own `Heights.Raw` in the pass: a height jump of 6 or more blocks within 3 blocks horizontally. Seen from the river,
  the cliff top must be the higher side.
- **What:** on the cliff top, a short notch of 1 to 3 columns, cut 1 block deep, holding a still or flowing water
  source. Flowing water (`water-flowing-*` / `water-still-*` codes, to be checked in the assets the way rapids codes
  were) runs down the cliff face to a plunge pool: a small hollow 2 to 3 blocks deep at the cliff foot, joined to the
  river channel. The river water itself stays at sea level; the waterfall is extra water above it.
- **Registry:** `CascadeZones` (world coordinates), registered from `SizesPostfix` like `RapidZones`, and cleared at
  world start.
- **Pieces it would use, all already in this repo:**
  - `ChunkCtx.Set` and `ChunkCtx.ClearPlantAt`;
  - `ChunkCtx.Heights.Raw`, `ChunkCtx.Excl.WaterTopAt` and `Excl.NearStructure`;
  - `LakePass.RockBelow` and `BlockCodes.IdOf`;
  - `WaterSeal.Apply` (already run after the pass, seals blocks beside placed water);
  - `TerrainWatersSystem.StillFlow`.

#### Risks
- **Leaks:** flowing water placed at worldgen spreads when the chunk ticks. The notch and the pool must be sealed, and
  `WaterSeal` covers only part of that. Test for water running over the land.
- **Chunk borders:** a cliff that crosses a chunk border must be judged the same way on both sides. Use world-position
  hashes and the original heights (`HeightGrid` already gives original heights for chunks this mod changed).
- **Rarity:** Rivers' valley carving flattens the ground near channels (`riverlandform`), so real cliffs right beside
  a river may be rare. Expect few cascades. The likely spots are headwaters in mountains and tributaries entering a
  deep valley.
- **Performance:** cliff detection per column is cheap. Flowing-water updates after generation are the cost to watch.

**Recommendation:** option 2, behind its own flag, after rapids have been tested in game.
