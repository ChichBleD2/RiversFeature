# River Features 1.0.0: deltas, oxbows, source lakes and more for Rivers

**River Features** is a server-side add-on for the **Rivers** mod (5.0.2) on Vintage Story **1.22.7**. It reshapes
Rivers' river networks before the terrain is carved, and adds a few water features that fit them. This is the first
public release: it has been flown in test worlds and has 194 unit tests, but it has not been tried widely. Bug reports
and critique are very welcome.

## What it adds

**Rivers**
- **Longer rivers with a hierarchy:** one main stem, with tributaries that are narrower than the river they join.
  Tributaries that hug another channel are cut back.
- **River length** (default up to 10,000 blocks) is a growth cap, not a promise. Terrain, coasts and other rivers stop
  most rivers sooner, and in tests the longest reached about 10,000 to 11,000 blocks.
- **Deltas** on land at the coast: small, carving or shallow, with a character leaned by the local climate (sandy,
  marshy, overgrown, dry, intermittent, rocky). Channels are spaced apart and meander with rounded bends. Shallow deltas
  deepen gradually up the river, and mouths don't trench the sea floor.
- **Oxbow lakes** beside river bends, some of them dry.
- **Traces of the past:** abandoned dry channels, backwaters and floodplain pockets.
- **Source lakes:** Rivers' lakes at river sources reshaped into oval, finger, winding, lobed or teardrop lakes.
- **Dry riverbeds** (wadis) where rainfall is low, and **calm headwaters**.

**Terrain**
- **Swamps** on low, flat, rainy ground, with water pockets, peat and marsh plants. Their outlines are noise-shaped, so
  you get lobes and wandering edges rather than circles or straight bands.
- **Delta banks** with sand, mud, gravel or rock and matching plants.
- **Structures** (ruins, BetterRuins, trader camps) are not placed in water, half-submerged, or on islands and spits.

## Settings
- Two config files in `ModConfig`: `riverfeatures-rivers.json` (rivers) and `riverfeatures-lakes.json` (swamps and
  structure margin).
- `ModConfig/riverfeatures-settings.txt` is written at every start and lists every key with its current value,
  default, range and meaning.
- World-creation tab *Rivers & Lakes*: Swamps, Source lakes, Lake shapes, River length, River deltas, Oxbow lakes, Dry
  rivers.
- River Features never writes another mod's config, including Rivers' `rivers.json`.

## Commands (controlserver)
- `/rffind delta` (or `oxbow`, `lake`, `trace`, `dry-river`, `swamp`, `delta-marshy`, ...): the nearest features, with
  coordinates.
- `/rffind river [min] [max]`: rivers near you by main-stem length, for example `/rffind river 8000`.
- `/riverfeatures show | set | reload`: view or change the terrain settings live.

## Compatibility
- **Required:** Rivers 5.0.2.
- **Plains and Valleys:** supported. Its landforms feed River Features' terrain checks like vanilla ones.
- **Rivers Extended:** supported (checked against 0.1.0). Its estuaries shape the river mouths, River Features' deltas
  stay on beside them, and Rivers Extended no longer treats River Features' oxbows and traces as river mouths. Note
  that Rivers Extended's own rainfall rule gives dry regions no rivers.
- **Continental Worlds:** works, not required.
- **Not supported:** terrain replacers such as TerraPrety. Other river mods (for example Watersheds) are untested.

## Install
1. Install **Rivers 5.0.2**.
2. Download `riverfeatures_1.0.0.zip` and put the zip (do not unpack it) into your `Mods` folder.
3. Start a **new world**, or explore land that hasn't been generated yet. Existing chunks are not changed.

## Known limitations
- Very long rivers are rare: River length is only a cap.
- Delta channels are not checked against other rivers, so on crowded coasts features can come close.
- `/rffind` only knows features from regions built in the current session.
- Plain standalone lakes are switched off in 1.0.0, and there is no erosion.
- Tested on singleplayer worlds only.

## Feedback
Source, changelog and issues: https://github.com/ChichBleD2/RiversFeature. When reporting, please include the block
coordinates (`/rffind` prints them), your mod list, the world seed if you can share it, and the `[RiverFeatures]` lines
from `server-main.log`.
