# Consolidation (1.1.0-dev.21, 2026-12-09)

## Source of truth

- Folder: `P:\Mod i created for vintage story\RiversFeature`
- Branch: `integration/1.1-consolidated` (local only, not pushed)
- Base: `test/delta-audit` at 1.1.0-dev.20 (`765659b`), plus the Conquest audit document (`docs/CONQUEST_COMPAT.md`).

## Backup

`P:\Mod i created for vintage story\backups\consolidation_20261209-211605\`

| Item | Contents |
|---|---|
| `folders\RiversFeature_*` | Full copies of all ten working folders, including `.git` and `dist` builds. File counts match the originals. |
| `riverfeatures-all-branches.bundle` | `git bundle --all` of the repository (every branch and tag); `git bundle verify` reports it okay. |
| `nobraids-uncommitted.patch`, `nobraids-uncommitted-status.txt` | The uncommitted work in `RiversFeature_nobraids`, as a patch and file list. |
| `installed\` | The River Features zip installed in the game's Mods folder. |
| `config\` | `riverfeatures-*.json`, `riverfeatures-settings.txt` and `riverfeatures-rivers.json.before-braid-boost`. |

To restore a branch from the bundle: `git clone riverfeatures-all-branches.bundle restored` or
`git fetch <bundle> <branch>:<branch>`.

## Branches

Every local branch is contained in `integration/1.1-consolidated`, except these two:

| Branch | Why it is not merged |
|---|---|
| `audit/conquest` (`3a32839`) | Merged by cherry-pick (it is a documentation-only commit). |
| `feature/braids` (`c05a832`) | Superseded. It adds rejection diagnostics to the old `Braids.cs`, which 1.1.0-dev.16 replaced with `BraidNet`; `BraidNet` has its own outcome statistics in the shutdown log. |

The uncommitted removal of braids in `RiversFeature_nobraids` is not merged. That direction was dropped when braids were
reworked as `BraidNet`. It is kept in the backup.

## Features in the consolidated code

| Feature | Where |
|---|---|
| Real shoreline (`DeltaShoreDepth`) and `DeltaMaxSeaReach`, Rivers Extended estuaries respected (`DeltasWithRiversExtended`) | `RiverNet.FindCoast`, `RiverHierarchySystem`; tests `DeltaShoreTests`, `DeltaSeaReachTests` |
| Braided deltas: 4 to 8 narrower arms of varying width, diagonal cross-links, sand and gravel bars, upstream apex with retry, no flooded stem | `RiverNet.CoastDelta`, `DeltaLinks`, `DeltaTraitRules.ForBraided`; tests `BraidedDeltaTests`, `DeltaOutcomeTests` |
| Braids module (main stems, tributaries and delta arms, Watersheds-style curves) | `BraidNet`, `RiverHierarchySystem.Braids`; tests `BraidNetTests`, `BraidConfigTests` |
| X-crossing guards for delta arms, curves and cross-links; braids keep clear of other rivers, own channels and cross-links | `RiverNet.DeltaObstacles`, `RiverNet.CrossesOther`; tests `DeltaCrossingTests` |
| ConfigLib page (tooltip/minimize fix, every key of both files, delta shares) | `src/ConfigUi`, `SettingsSheet`; tests `ConfigUiTests`, `Step2Tests` |
| Watersheds map layers, bind retry, Watersheds + Rivers Extended warning | `WorldMaps`, `GameTerrain`; tests `WorldMapsTests` |
| Plains and Valleys landforms, Conquest notes | `GameTerrain` (all loaded landforms), `docs/CONQUEST_COMPAT.md` |
| River character, delta terrain fixes (pits, transverse arms), delta arms, integration fixes | All earlier branches, contained in this one |
| Delta outcome shutdown log | `DeltaOutcome`, `RiverHierarchySystem` |

## Config

The code defaults are the normal values (`DeltaChance` 0.35, `DeltaMinRiverSize` 30, a third each for the delta types plus
`DeltaBraidedShare` 0.333, `BraidRiverChance` 0.35, `BraidDeltaChance` 0.5). The game's `riverfeatures-rivers.json` holds
the same normal values (restored from `.before-braid-boost`, which is kept). `rivers.json` was never changed.
