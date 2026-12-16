# Headwater lakes and finger-like source tips (1.2.5)

Notes from the investigation of thin "finger" river ends at sources (Rivers 5.0.2, Watersheds 7.0.6) and the design of
headwater lakes with an optional second outlet.

## Diagnosis: why sources end in fingers

Read from the decompiled Rivers 5.0.2 and Watersheds 7.0.6 assemblies.

- **Rivers grows rivers upstream from the coast.** A `RiverNode` runs from `startPos` (downstream) to `endPos`
  (upstream); a source tip is a node with no children.
- **Sizes taper to 1 at the source.** `River.AssignRiverSizes` calls `AssignRiverSize(endNode, 1f)`: every source
  tip gets `endSize = 1`, and its start is at least `minSize` (14). The size is a radius (`RiverGenerator.SampleSelf`
  compares the distance to the line with it) and is interpolated by projection onto the node's straight chord.
- **Sinuous segments.** `RiverNode.BuildRiverSegments` splits a node into `segmentsInRiver` pieces whose inner points
  are offset sideways by up to `segmentOffset`. With 5 segments and offset 70, the last one or two pieces (2..7 blocks
  wide) zigzag off the chord, and the last piece ends in a round cap of radius about 1. That is the finger.
- **A lake only by chance.** `RiverRegion.GenerateZones` rolls `lakeChance` (0.1 in the test world's rivers.json) per
  source tip and calls `AddLake` on a hit. About 90 % of tips never get a lake and nothing fails: a lake was never
  intended there. River Features' `LakePostfix` only reshapes lakes Rivers made (and can drop one with no room:
  0 dropped in the test log).
- **Trimmed tips are blunt, not thin.** `HeadwaterMaxRise` trims steep tips after sizing; the new tip keeps its wide
  end size.
- **Watersheds adds no lakes at sources.** `RiversCompatibility` switches off Rivers' terrain generator and carves from
  Rivers' samples; it has no source lakes. Its streams drain into a Rivers river only where the channel is at least
  `MinRiverWidthForStreamDrain` (10) wide, so the thin tip also gets no feeding streams and looks cut off.

Evidence in the test world's log (server-main.log, 15.12.2026 11:14:05): 146 rivers, 295 trimmed tip nodes, 59 source
lakes (none removed).

To confirm in game after a restart (new regions only): `/rffind source-tip` (tips left without a lake),
`/rffind headwater` (headwater lakes), `/rffind dual` (lakes with a second outlet), and the shutdown log's
`1.2.5 headwater lakes` line.

## Design

- **Where:** `RiverHierarchySystem.SizesPostfix`, right after Rivers sized the river and River Features trimmed and
  marked its tips, before deltas, oxbows, traces and braids (so those keep clear of the lakes). In memory only;
  `rivers.json` is never written.
- **Lake:** built the way Rivers' own `AddLake` does (`RiversAdapter.AddSourceLake`), reshaped with `LakeShapes.Fit`
  along the tip's last carved piece (not the straight chord), sized 24..48. The tip keeps at least `minSize / 2` up to
  the lake and its end flag is cleared, so Rivers does not roll a second lake on it.
- **Site checks** (`HeadwaterLakes.CheckSite`, on the terrain estimate that also reads Watersheds' maps): known ground,
  not sea, rim not too high (`HeadwaterLakeMaxRise`), not too steep (`HeadwaterLakeMaxRimSlope`), and a closed rim
  (`HeadwaterLakeRimMargin` out of the shore stays above the water) so the lake does not leak into a lower valley.
- **Second outlet:** Rivers' network is a tree (each node has one parent), so a lake cannot feed two separate rivers.
  The second arm is an anabranch chain (`RiversAdapter.AddChain`, the same mechanism as braids) that leaves the lake on
  its other flank and rejoins the same river downstream. `HeadwaterLakes.PlanArm` offsets a smoothed copy of the river's
  own valley line sideways, so the arm follows the river's bends instead of cutting across them.
- **Guards** (each unit-tested in `HeadwaterLakeTests`): spread 30..90 degrees; full separation (both half-widths +
  `HeadwaterLakeArmGap`) from the first outlet over the first `HeadwaterLakeArmSeparation` blocks; clear of its own
  lake; no crossing of other rivers, tributaries or lakes (`RiverNet.CrossesOther`); low ground on land; ramps of at
  most 35 degrees, rejoin within 40 degrees, turns of at most 30 degrees; caps on length, points (160) and attempts (6).

## Known limits

- The terrain is an estimate (Rivers' and Watersheds' height maps), not the final surface.
- A second outlet always rejoins its own river; it never becomes a separate river.
- Very tight meanders leave no room for a second arm; it is then skipped (counted in the shutdown log).
- Existing chunks keep their rivers; seams can appear where old and new chunks meet.

## Open-sea protection (1.2.5)

Seen in testing at -4082, -283 (Watersheds on): a channel left a wide, lake-like pool and ran down to the open sea through
a coastal strip. The nearest River Features feature was the dual-outlet headwater lake at -4257, -368 (`/rffind dual`),
about 190 blocks away. In the first 1.2.5 test build a second outlet only checked its centre line against the shoreline, and could
rejoin a short coastal river anywhere up to 640 blocks below the lake, including at its mouth.

`CoastGuard` now protects every channel and lake River Features adds:

- **Inland features** (headwater lakes, second outlets, river braids, oxbows, traces): a band of half-width +
  `CoastClearance` (24) around the whole line must be land. A second outlet also rejoins the river above the point where
  the river's own band reaches the sea (`CoastGuard.RiverReachesSea`).
- **Delta arms**: they may reach the sea only at their end, at their own river's mouth. Refused when their band
  (half-width + `CoastClearance` / 2) touches the sea more than 4 x that radius before the centre line does (a coastal
  strip or peninsula), or when more than 2 x (half-width + `CoastClearance`) of clearly dry land (4+ blocks above the
  sea) lies between the river's coast point and the arm's mouth (another water body behind a promontory).
- **Delta braids**: their carved width stays on land.

The sea test is `RiverHierarchySystem.ShoreDepth` (ocean map blocks of submerged land less the estimated ground rise)
against `DeltaShoreDepth`. The ocean map is coarse (one cell covers many blocks), so very narrow inlets can be missed;
the clearance is the margin for that. Rivers' own rivers are not changed: a base Rivers river can still reach the sea
anywhere its network runs.
