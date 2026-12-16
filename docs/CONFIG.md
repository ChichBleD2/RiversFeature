# River Features 1.2.5: configuration reference

Every key of both config files, with defaults and ranges, plus the `/riverfeatures` commands. The game also writes
`ModConfig/riverfeatures-settings.txt` at every server start: the same keys with their current values.

## `riverfeatures-rivers.json` (river network)

Written on first start with every value (config version 9); out-of-range values are clamped, a value that is not a number
falls back to its default, and unknown keys are kept in the file. Read at server start only. `Enabled: false` turns the
river network part off. World-creation settings (`rh*` in worldconfig) override some keys per world.

| Key | Default | Range | Meaning |
|---|---|---|---|
| `Enabled` | true | | Master switch for the river network part. |
| `ConfigVersion` | 16 | do not edit | File format version; the mod adds new keys on upgrade. |
| `MaxRiverLengthBlocks` | 10000 | 0..30000 | Growth cap for the main stem (sets Rivers' maxNodes in memory), not a target: rivers usually top out around 10000 to 11000 even at higher values. 0 = Rivers' own length (about 5000). |
| `MaxNodesPerRiver` | 900 | 50..5000 | Safety cap on nodes per river. |
| `CoastClearance` | 24 | 0..200 | **1.2.5.** Open-sea protection: least land between the open sea and every lake or channel River Features adds (headwater lakes and their second outlets, river braids, oxbows, traces), so none starts in the sea, runs out into it or cuts through a coastal strip or peninsula. A second outlet also rejoins its river above the point where the river comes this close to the sea. Delta arms reach the sea only at their own river's mouth: they keep half of this (plus their half-width) off the sea until their last stretch, and may not reach it behind a promontory. Delta braids keep their carved width on land. The sea is the ocean map less the estimated ground rise (`DeltaShoreDepth`), so inland rivers and lakes never count; without an ocean map there is no sea test. 0 = only the channel itself stays on land. The shutdown log's `1.2.5 coast guard` line counts what it turned away. |
| `SourceLakeChance` | -1 | -1 or 0..1 | Chance of a lake at a river's source. -1 = Rivers' `lakeChance`. |
| `VariedSourceLakes` | true | | Oval, finger, winding and lobed source lakes instead of Rivers' teardrop. |
| `LakeRiverClearance` | 32 | 0..96 | Least land between a source lake and any other channel or lake. |
| `TributaryLengthShare` | 0.6 | 0.1..1 | Node budget of the secondary branch at a fork (1 = Rivers' symmetric forks). |
| `TributaryWidthShare` | 0.6 | 0.1..1 | A tributary is at most this share of the river it joins. |
| `TributaryMaxSize` / `TributaryMinSize` | 28 / 8 | 2..200 / 1..max | Absolute width cap and floor for tributaries. |
| `BranchMinSpacing` | 32 | 0..200 | Least land between a tributary and other channels; a crowded tributary is cut back. 0 = off. |
| `DeltaChance` | 0.35 | 0..1 | Delta chance per mouth (x 0.5 + mouth size / Rivers' maxSize). |
| `DeltaMinRiverSize` | 30 | 1..200 | No delta on narrower mouths. |
| `DeltaMinBranches` / `DeltaMaxBranches` | 2 / 4 | 2..8 | Distributaries rolled for carving deltas. |
| `DeltaSpreadDegrees` | 45 | 5..80 | Fan spread (channels are capped at 65 degrees from the sea direction). |
| `DeltaMinLength` / `DeltaMaxLength` | 120 / 260 | 20..1000 / ..2000 | Apex distance up the river from the coast (x scale). |
| `DeltaWidthShare` | 0.5 | 0.1..1 | Distributary width as a share of the mouth. |
| `DeltaMaxRise` | 6 | 0..200 | A channel whose banks stand higher above the sea is bent less, then dropped. |
| `DeltaMaxSeaReach` | 48 | 8..400 | **1.1.0-dev.14.** How far (blocks) a delta may carve past the coast, measured from where the main stem and each arm reach the sea. Arm ends stop within it, and every delta channel (and, without Rivers Extended, the river's own offshore mouth) tapers over the last 32 blocks to a cut ending at sea level, so no channel runs on into open water. With Rivers Extended its estuary extension still shapes the river's own mouth. |
| `DeltaShoreDepth` | 2 | 0..30 | **1.1.0-dev.15.** Estimated water depth (blocks) where deltas, river-mouth fades and delta braids take the water for the sea, i.e. the shoreline: the ocean map's blocks of submerged land (Rivers' own measure) less the ground's rise above the sea from the terrain estimate. Before 1.1.0-dev.15 they used Rivers' `oceanThreshold` (30 blocks of submerged land, the edge of Rivers' ocean zones), far past the shore. |
| `DeltaArmGap` | 16 | 0..64 | **1.1.** Least land between neighbouring delta arms and between an arm and the main stem. Arms leave the apex at angles wide enough to keep it (at least 20 degrees from the stem, at most 58 from the sea direction) and only move apart toward the sea; an arm that cannot keep it is left out. |
| `DeltaSmallShare` / `DeltaShallowShare` / `DeltaCarvingShare` | 0.334 / 0.333 / 0.333 | 0..1 each | Delta type split: weights of small (a simple mouth with a small delta), shallow (a slow, shallow, flat delta) and carving deltas, normalised so they need not add up to 1. A file older than version 13 gets carving = 1 - small - shallow, so its split stays the same. The climate looks (sandy, marshy, overgrown, ...) are picked separately for every type. |
| `DeltaBraidedShare` | 0.333 | 0..1 | **1.1.0-dev.16, only with `BraidsEnabled`.** Weight of BRAIDED deltas next to the three above (normalised together; with the defaults about a quarter of deltas). Carving deltas cut deep, incised arms; Braided deltas have 2..6 wider (x1.2), slower arms that stay shallow (the shallow plain without the incised groove of shallow deltas), braid every wet arm and the stem, and start further up the river: the apex sits 1.6 x as far from the coast and the braided, shallow stretch runs on past it by `BraidedApexReach`. Logged as `delta-braided-<look>`. |
| `ShallowDeltaDepth` | 2 | 1..6 | Depth of the shallow delta plain (the plain varies 1..3 blocks of water). |
| `ShallowDeltaGrooveDepth` | 3 | 0..6 | Extra depth of each shallow channel's centre groove (plus 1..5 per delta). |
| `MouthShallowRange` | 60 | 0..255 | On/off switch for the river-mouth fade (above 0 = on). |
| `MouthFadeBlocks` | 40 | 8..200 | Length of the mouth fade past the coast. |
| `DeltaScaleMin` / `DeltaScaleMax` | 0.6 / 1.6 | 0.3..2.5 | Delta size range. |
| `DeltaSurface` | true | | Delta bank material and plants in the chunk pass. |
| `DeltasWithRiversExtended` | true | | With Rivers Extended installed: still make River Features deltas beside its estuaries. River Features' mouth fade (`MouthShallowRange`) stays off then, because Rivers Extended's estuary shapes the river's own mouth. |
| `ClimateInfluence` | 0.7 | 0..1 | How strongly climate leans delta looks and trace kinds (not dry rivers). |
| `OxbowChance` | 0.65 | 0..1 | Oxbow chance per eligible bend. |
| `OxbowMinBendDegrees` | 12 | 1..170 | Least turn at a bend. |
| `OxbowMinRiverSize` | 10 | 1..200 | No oxbows on narrower rivers. |
| `OxbowMaxLevel` | 2 | 0..20 | Deepest branch level that gets oxbows. |
| `OxbowMinRadius` / `OxbowMaxRadius` | 30 / 60 | 8..300 / ..400 | Oxbow radius range. |
| `OxbowWidthShare` | 0.5 | 0.1..1 | Oxbow width as a share of the river. |
| `OxbowMaxRelief` / `OxbowBankMargin` | 7 / 12 | 0..200 / 0..64 | Oxbows and traces only on ground this flat (sampled this far out). |
| `OxbowRiverClearance` | 20 | 0..96 | Least land between an oxbow and other rivers, this river's deltas, traces and other oxbows. |
| `DryOxbowShare` | 0.3 | 0..1 | Share of oxbows that are dry. |
| `TraceChance` / `TraceClearance` | 0.25 / 24 | 0..1 / 0..96 | Traces of the past per eligible node, and their clearance. |
| `DryRiverChance` / `DryRainLimit` | 0.6 / 0.4 | 0..1 | Dry branch chance, scaled by how far rainfall is below the limit. |
| `DryRiverMaxSize` / `DryFloorAboveSea` | 12 / 3 | 2..50 / 1..7 | Widest dry channel; its floor stays this far above the sea. |
| `HeadwaterMaxRise` / `HeadwaterMaxTrimNodes` / `HeadwaterBankMargin` | 8 / 3 / 10 | 0..200 / 0..10 / 0..64 | Source tips on ground this high above the water are trimmed (at most this many nodes). |
| `HeadwaterCalmBlocks` / `HeadwaterMinSpeed` | 800 / 0.25 | 0..5000 / 0.05..1 | Flow speed ramps up from the sources over this distance. |
| `HeadwaterLakesEnabled` | true | true/false | **1.2.5.** Headwater lakes: a lake on the source tip of a river (in memory, before carving), so the river starts in a lake instead of a thin crooked finger. The tip keeps at least half of Rivers' `minSize` up to the lake. Rivers' own `lakeChance` roll is skipped on tips that got a headwater lake and still applies to the others. Logged as `lake-headwater-<shape>` (and `source-tip` for tips left without a lake) for `/rffind`. New chunks only. |
| `HeadwaterLakeChance` | 0.3 | 0..1 | Chance per source tip (wet tips only, at most `HeadwaterLakesPerRiver` per river). |
| `HeadwaterLakeMinSize` / `HeadwaterLakeMaxSize` | 24 / 48 | 8..75 | Lake size (as Rivers' lake size; at least Watersheds' 10-block stream drain width, so streams can drain into the lake). |
| `HeadwaterLakeMaxRise` / `HeadwaterLakeMaxRimSlope` / `HeadwaterLakeRimMargin` | 12 / 0.35 / 12 | 0..200 / 0.01..4 / 2..64 | Site checks: no lake on ground this far above the water, on a rim steeper than this (blocks per block), or where the rim this far out of the shore dips to the water (an open rim would leak into a lower valley). |
| `HeadwaterLakesPerRiver` | 6 | 0..32 | Cap of headwater lakes per river. |
| `HeadwaterLakeDualChance` | 0.15 | 0..1 | Chance that a headwater lake gets a second outlet arm. Rivers' network is a tree, so the arm cannot become a separate river: it is an anabranch that leaves the lake flank and rejoins the same river downstream. |
| `HeadwaterLakeArmMinSpread` / `HeadwaterLakeArmMaxSpread` | 30 / 90 | 15..150 | Angle between the second arm and the first outlet where they leave the lake. |
| `HeadwaterLakeArmMinLength` / `HeadwaterLakeArmMaxLength` | 160 / 640 | 64..2000 | Where along the river (blocks below the lake) the second arm rejoins it. |
| `HeadwaterLakeArmSeparation` / `HeadwaterLakeArmGap` | 120 / 16 | 0..1000 / 4..96 | Over its first `Separation` blocks the arm keeps both half-widths + `Gap` of land from the first outlet (no re-merge right after the lake); it also keeps `Gap` from its own lake and from every other channel and lake, never crosses one, and stays on land below `HeadwaterLakeMaxRise`. The shutdown log's `1.2.5 headwater lakes` line counts every tip and arm attempt by outcome. |
| `TerrainNoiseShare` | 1 | 0..1 | How much landform noise the terrain estimate includes. |
| `BraidsEnabled` | true | true/false | **Experimental (1.1; redesigned in 1.1.0-dev.16).** Braided channels (`BraidNet`): where a channel crosses low, flat ground, 1..3 side channels split off it, wander beside it and rejoin it, with sand and gravel bars between them (gravel tops above the water get sparse very short or short grass). The parent can be a river's main stem, a large tributary (`BraidOnRivers`), a delta's stem or any wet delta arm, always along the centre line Rivers carves for it; it is never moved or resized. Each side channel takes a share of the parent's flow (together about `BraidSideFlowShare`, unequal per channel) and its width follows hydraulic geometry (width ~ sqrt(flow)), so side channels have different widths, narrow toward their split and join and vary about 12% along their length. Their path is a sine-generated meander (bend angle = omega x sin(2 pi s / lambda), omega from `BraidSinuosity`, lambda from `BraidBeltRatio`), faded out at both ends and smoothed between passes, so a side channel leaves and rejoins its parent at no more than about 22 degrees, never turns sharper than 24 degrees between pieces and never heads more than 50 degrees off its parent's direction (no cuts across a valley or delta). A side channel keeps its half-width + 4 blocks of land from its parent and the other side channels, `DeltaArmGap` (at least 8) from other delta arms inside deltas and 16 blocks from every other channel and lake elsewhere, and stays on land (the shoreline test of `DeltaShoreDepth`). Its bed sits 1 block under the water on shallow and Braided deltas and 1..2 blocks elsewhere (the water is always at sea level - 1 in Rivers). Also allows the Braided delta type (`DeltaBraidedShare`). Without a terrain estimate no braids are made. Logged as `braid` for `/rffind`. New chunks only. |
| `BraidOnRivers` | true | true/false | **1.1.0-dev.16.** Braids also on main stems and on tributary lines at least `BraidMinRiverSize` wide (outside deltas), over flat ground (`BraidFlatSlope`) with banks at most `BraidMaxRise` above the sea. Past a delta they start above its braided stretch. |
| `BraidRiverChance` / `BraidDeltaChance` | 0.5 / 0.5 | 0..1 | Chance per stretch (one braid plus `BraidSpacing`) of a braid on a river line, and on a delta arm or delta stem. A Braided delta always tries. There is no cap on the count: a long flat reach gets as many braids as fit. The shutdown log's `braided channels` line counts every stretch by outcome (Chance, Dry, Short, Narrow, Slope, Room, Bend, Heading, OwnGap, ChannelGap, OtherGap, Ground, Clearance, Outside, Placed). |
| `BraidFlatSlope` | 0.05 | 0.001..0.5 | Steepest estimated ground (blocks per block) along the reach and across the room its side channels need on each side. |
| `BraidMinRiverSize` / `BraidMaxRise` | 10 / 8 | 3..64 / 0..100 | Narrowest river half-width that braids on its own line, and the highest bank above the sea beside a river braid (0 = no limit). Delta braids use `DeltaMaxRise`. |
| `BraidSideFlowShare` | 0.45 | 0.1..0.8 | Share of the parent's flow the side channels of one braid take together (rolled +-0.15 per braid). |
| `BraidSinuosity` / `BraidBeltRatio` | 1.1 / 2.5 | 1..2 / 0..10 | Meander of a side channel: sinuosity (path length over straight length; 1 = straight) and meander belt width over channel width (sets the wavelength). After the braided-stream curves of the Watersheds mod. |
| `BraidSpacing` | 96 | 0..2000 | Blocks of parent channel kept free between two braids on one line. |
| `BraidMinLength` / `BraidLengthWidths` / `BraidLengthMultiplier` | 64 / 8 / 1 | 32..1000 / 2..40 / 0.25..3 | **1.1.0-dev.23.** Braid length: max(`BraidMinLength`, `BraidLengthWidths` x the river width) blocks, times `BraidLengthMultiplier` (no random stretch). Side channels must leave and rejoin at a low angle, so a braid too short for that is lengthened (up to twice, x1.8 each). Before dev.23 this was fixed at max(120, 16 x width) x 1..1.6. Delta braids use at most 80 blocks and 10 widths. Shorter braids pass the flat-ground and clearance checks more often. |
| `BraidLinkChance` / `BraidLinksPerPair` | 0.5 / 2 | 0..1 / 0..6 | **1.1.0-dev.24.** Cross-links inside a braid: every pair of neighbouring channels (side channel and side channel, or side channel and the river) gets up to `BraidLinksPerPair` tries, each kept with `BraidLinkChance`. A link leaves one channel in its middle stretch and runs diagonally downstream across the bar into the other, with land kept to every other channel. |
| `DeltaLinksPerPair` | 2 | 0..6 | **1.1.0-dev.24.** Braided deltas: cross-link tries per pair of neighbouring arms (was 2, fixed). |
| `BraidedApexReach` | 0.6 | 0..2 | Braided deltas: their braided, shallow stretch runs on up the stem past the apex by this share of the coast-to-apex length. |
| `RapidsEnabled` | true | true/false | **Experimental (1.1).** Rapids: on river nodes (half-width 6+) whose banks are steep (ground slope 0.08..1 blocks per block), up to 3 per river, a 24..64-block band where the bed rises to 1 block under the water over 8..16-block ramps (the water stays at sea level, as always in Rivers), with a 2-block-deeper groove along the main flow. On wider channels the main flow leans toward one bank (per rapid, 25..55% of the half-width, keeping at least max(3 blocks, 15% of the width) from the bank). About a third of the band gets scattered rocks, more of them on the side away from the main flow: cracked rock and gravel bars on the bed and small boulders (1..3 blocks, apart from each other) up to the water surface; a lane of max(5 blocks, 30% of the channel width) along the main flow, following the channel Rivers actually carves, always stays open water (rocks fill at most 60% of the rest and fade in from none at both ends of the band). Loose boulders and stones on the banks. 150 blocks clear of mouths, confluences, lakes, deltas, oxbows, traces and braids. Logged as `rapids` for `/rffind`. New chunks only. |
| `RapidChance` / `RapidMaxPerRiver` | 0.35 / 3 | 0..1 / 0..20 | Rapids tuning: chance per eligible node, most rapids per river. |
| `RapidMinSlope` / `RapidMaxSlope` | 0.08 / 1 | 0..2 / RapidMinSlope..4 | Rapids tuning: bank ground slope range (blocks per block). |
| `RapidMinRiverSize` / `RapidKeepClear` | 6 / 150 | 1..50 / 0..2000 blocks | Rapids tuning: least channel half-width; least distance from mouths, confluences, lakes, features and other rapids. |
| `FansEnabled` | false | true/false | **Paused, experimental (1.1), off: keep it `false`.** Fans looked unnatural in testing (blocky gravel and sand patches, often on dry rivers); the code stays in place for later work. Alluvial fans: where a small tributary tip (half-width up to `FanMaxStreamSize`; dry rivers only with `FanFromDryRivers`) leaves steep ground for flat ground, 2..4 dry distributaries (60..200 blocks, 20..50 degrees either side of the flow) spread from the apex, and a cone of gravel near the apex, then sand, out to a noisy rim, with sparse loose boulders and stones in its upper third, on dry land only (heights unchanged; water columns, lakes and structures left alone). The slope break is measured on the landform away from Rivers' flattened valley. Logged as `fan` for `/rffind`. New chunks only. |
| `FanChance` / `FanMinUpSlope` / `FanMaxDownSlope` / `FanKeepClear` / `FanMaxStreamSize` | 0.5 / 0.06 / 0.025 / 150 / 14 | 0..1 / 0..2 / 0..1 / 0..2000 / 1..50 | **Experimental (1.1), for testing fans.** Chance per candidate with a slope break, least ground slope 80 blocks upstream of the apex and steepest 80 blocks downstream (blocks per block), how far the apex keeps from mouths, confluences, lakes and features already placed (blocks), and the widest stream that gets a fan. The shutdown log's `alluvial fans` line counts every reason a node did not get one. |
| `FanFromDryRivers` | false | true/false | **Paused, experimental (1.1).** Whether dry rivers can be fan apex sources; off = only small tributary tips that carry water. |
| `RiverCharacterEnabled` | false | true/false | **Experimental (1.1).** Sandy and rocky river character: every wet river node gets a rockiness from its bank slope and valley relief (terrain estimate along the channel Rivers actually carves), its width (small streams stonier), its distance from the sources and a per-node roll; it is averaged with the neighbouring nodes so it never jumps at a node join. Per column it is leaned by the local rock (sandstone, claystone, shale, chalk, limestone, conglomerate sandier; granite, basalt, andesite, peridotite, kimberlite, slate, phyllite stonier) and broad noise, so the sandy/stony border wanders. Sandy reaches get a sand bed and sand banks, rocky ones a gravel bed with cracked rock patches and gravel banks with patches of bare rock and sparse loose stones and boulders, mixed ones both. The material replaces the ground's top block (two deep over soil, plants cleared), so it shows on the surface instead of soil or grass; heights never change. Bank columns rise at most 2 (sandy) or 3 (rocky) blocks above the water. Columns already given a look by lakes, deltas, braids, rapids or fans, and structures (the bed keeps off the footprint, the bank strip 1..4 blocks more), are left alone. Logged as `river-sandy`, `river-mixed` and `river-rocky` for `/rffind` (once per 512 blocks). New chunks only. |
| `RiverCharacterBankWidth` / `RiverCharacterRockyBias` | 3 / 0 | 0..6 / -1..1 | **Experimental (1.1).** Bank strip width in blocks from the water (varies 0.6..1.4 x along the river and is wider on sandy reaches, with a ragged outer block; 0 = bed only), and a bias added to every reach's rockiness (positive = stonier, negative = sandier). |
| `RiverCharacterBedCover` | 0.2 | 0..1 | **Experimental (1.1).** Share of the river bed covered with sand, gravel or cracked rock, in noisy patches a few to a dozen blocks across; the rest keeps Rivers' own muddy gravel. 1 = the whole bed. The bed keeps clear of story structures only (other structures do not stop it: only natural ground under water is swapped). |
## `riverfeatures-lakes.json` (terrain pass)

`ModConfig/riverfeatures-lakes.json`. Values outside their range are clamped (or replaced by the default if not a number) with a log line.
Keys are **case-sensitive**. An unknown or wrongly cased key (`lakeChance`) is ignored, named in one log line (with the right spelling when only
the case differs), and **kept in the file as you wrote it** whenever the mod rewrites the file. A file that is not a JSON object (invalid
JSON, empty, `[1]`, `"x"`, `null`) is copied to `riverfeatures-lakes.json.bak` and replaced by defaults; if the copy fails the file is left alone
and the defaults are used for that session. A config problem never stops the server: the worst case is the defaults plus one log line.
Block distances and heights are for a 256-high world; at startup they are scaled by `worldHeight / 256`
(**height** column below), and horizontal distances are additionally multiplied by the world's `landformScale` (**horizontal**; clamped 0.25 to 4).
`MaxRiseAboveSea` is also capped so sea level + rise stays 2 below the world top.

| Key | Default | Range | Meaning | Scaling |
|---|---|---|---|---|
| `Enabled` | true | true/false | Master switch for swamps, plain lakes and delta banks. | none |
| `PlainLakes` | false | true/false | **Deferred in 1.0.0.** Plain lakes (every `Lake*` key below) are planned only when true. Source lakes (`riverfeatures-rivers.json`) and swamps do not depend on it. | none |
| `RiverSpawnChance` | -1 | ignored | **No longer used** (pre-release step 2): River Features never writes another mod's config. Set `riverSpawnChance` in Rivers' own `rivers.json`. `set` refuses it. | none |
| `LakeChance` | 0.12 | 0..1 | Share of the **map** inside active lake outlines. The ceiling (every feature active) is measured at startup from the lake shapes, about 0.07 to 0.12 depending on the seed, and printed in the `worldgen ready` line; above it nothing changes and the log says so. Water covers less than the outlines. | none |
| `RiverLakeChance` | 0 | ignored | Removed (flow-through lakes, flight test 11). Read from old files and ignored; `set` refuses it. | none |
| `SwampChance` | 0.15 | 0..1 | Share of the map the swamp noise mask covers (calibrated by sampling at startup). Protection rules and the rainfall test remove columns, so visible swamp is less. | none |
| `LakeMaxRadius` | 48 | 8..200 | Largest lake disc radius (the shaped outline lies inside it). Minimum radius = max(8, this/3); feature cell = 3 x this. | horizontal |
| `LakeMinDepth` | 3 | 1..20 | Minimum water depth; shallower columns stay dry. | height |
| `LakeMinArea` | 80 | 0..900 | Smallest lake in water columns; smaller ones stay dry (flight test 9: mini-lakes). 0 keeps all. | horizontal squared |
| `LakeRiverGap` | 24 | 0..128 | Least land (blocks) between a lake and any Rivers channel, delta channel, oxbow, trace or source lake. A lake that would come closer shrinks, or is dropped below its minimum radius; decided once per lake per session. 0 = off. | none |
| `OceanBuffer` | 10 | 0..100 | Lakes and swamps keep this far from ocean (any column at or below sea level). **Effectively capped at 32** after scaling (the height data reaches one chunk out). Above 10 it also shrinks the largest floodable basin: span = min(22, 32 - buffer), e.g. 21 at 11, 12 at 20, 2 at 30, 1 from 31. | horizontal |
| `RuinMargin` | 12 | 0..100 | Margin left untouched around every worldgen structure (ruins etc.); one block more on the +X/+Z sides (the structure box's max is exclusive). | height |
| `SwampWaterCoverage` | 0.35 | 0.05..0.9 | Share of swamp ground that gets water pockets. | none |
| `SwampMinRain` | 0.45 | 0..1 | Minimum climate rainfall for a swamp (ramps in over 0.05). | none |
| `SwampEdgeNoise` | 0.6 | 0..1 | How irregular swamp outlines are: warps the swamp noise (no round blobs) and makes edges wander along rivers, coast and slopes (no straight bands). Only shrinks swamps, never adds ground. 0 = the old shapes. | none |
| `MaxRiseAboveSea` | 12 | 0..64 | Lakes and swamps act only up to this many blocks above sea level. | height |
| `MaxSlope` | 1.0 | 0.1..4 | Steepest ground (blocks of height per block) lakes and swamps will touch. | none |
| `MaxCut` | 5 | 0..32 | Deepest lake carve **below the water level** (a bank column up to `MaxCut` - `LakeMinDepth` above the water loses that much more); shore easing and bed smoothing never cut more than this from a column's own surface. Swamps use ceil(this / 2). | height |
| `MaxFill` | 2 | 0..32 | Most ground a swamp column may gain (lakes never fill). **Currently has no effect:** swamps fill only ground below sea level + 1, and every column at or below sea level is ocean-excluded. | height |
| `MaxRimVariation` | 6 | 0..32 | Lake or swamp column rejected if the 5x5 heights around it vary by more than this. | height |
| `FadeMargin` | 8 | 0..64 | Cuts fade to zero over this distance from the feature edge. Swamps use max(this, 3 x swamp cut), capped at 16. | horizontal |
| `SwampPlantCodes` | `tallplant-coopersreed-land-normal-free`, `tallplant-tule-land-normal-free`, `tallgrass-tall-free` | list | Block codes placed on swamp land. Unknown codes are skipped with one log line each. | none |
| `SeedOffset` | 0 | any whole number | Added to the world seed for this mod's noise and grid. | none |

## In-game settings (ConfigLib, optional)

With the [Config lib](https://mods.vintagestory.at/configlib) mod installed (it needs VSImGui), River Features adds a
page to Config lib's settings window. Without Config lib nothing changes: the JSON files and `/riverfeatures` work as
described above.

- The page lists every key of both files, in sections, with its range, default and meaning when you hover it. Keys that
  do nothing (`RiverSpawnChance`, `RiverLakeChance`) and `ConfigVersion` are not shown.
- **Save** writes the files through the mod's own code, with the same clamping as loading them. The reply names every
  value that was clamped. Unknown keys and `ConfigVersion` are kept, and no Config lib YAML file is created. **Restore**
  reads both files again, and **Defaults** sets every key to its default (nothing is written until Save).
- `riverfeatures-lakes.json` changes apply to newly generated chunks right after Save, like `/riverfeatures set`.
- `riverfeatures-rivers.json` changes are read when the world loads, so leave and re-enter the world to use them.
- A world-creation setting other than 'Default' still overrides its key in that world.
- **Where it works:** in single player, and for the host of a game opened to LAN, where the server runs inside the
  game. On a client of a dedicated server the page only shows a note: change the settings on the server, with
  `/riverfeatures` or the files.
- Braids (`BraidsEnabled`) and rapids (`RapidsEnabled`) are on by default since 1.1.0-dev.22; a value already in your file is kept. The paused toggles (`FansEnabled`, `RiverCharacterEnabled`) stay off unless you turn them on.

## Commands

`/riverfeatures show | set <key> <value> | reload` (privilege `controlserver`), for `riverfeatures-lakes.json`. The river network file (`riverfeatures-rivers.json`) is edited by hand (or on the optional ConfigLib page) and read at server start.

- `show` lists every key with its value and type (ranges are in the table above, not printed).
- `set <key> <value>` takes a key (case-insensitive) and a value of the right type (whole number, number with a dot, true/false, comma-separated list). It goes through the same
  parsing and clamping as the file and the reply names the value actually stored. A bad value is rejected and nothing changes.
  **`set` rewrites `riverfeatures-lakes.json` from the loaded settings**, so hand edits made since the last start or reload are overwritten: run `reload` first if you edited the file.
- `reload` re-reads the file. A missing, empty, malformed or non-object file is **not applied**: the old settings and the file stay as they were, and the reply says why.
- **When changes apply:** to **newly generated chunks only**. Existing chunks are never changed. Both `set` and `reload` rebuild the worldgen state live (including `Enabled` and
  the lake and swamp chances).
- **Seam warnings:** changing **any** worldgen setting mid-world (`LakeChance`, `SwampChance`, `FadeMargin`, `MaxCut`, `OceanBuffer`, ... not only
  `SeedOffset` and `LakeMaxRadius`) makes chunks generated afterwards disagree with older ones at their shared border: expect cut-off lakes and swamps,
  steps or strips there. The reply names the worst cases (`SeedOffset`, `LakeMaxRadius` and the feature grid it drives) explicitly; the others are silent.
- If `LakeChance` is above the achievable ceiling (about 0.095), the startup log and the `set`/`reload` reply state the ceiling and the effective share.

## Rivers chance

Rivers' own file is `ModConfig/rivers.json`; set its `riverSpawnChance` there yourself. River Features never writes that file
(the old `RiverSpawnChance` mirror was removed in pre-release step 2). Values River Features changes in Rivers' config
(`maxNodes` from River length, `lakeChance` from Source lakes) are changed in memory only, never saved.


