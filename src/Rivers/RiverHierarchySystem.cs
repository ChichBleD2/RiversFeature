using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using HarmonyLib;
using OpenTK.Mathematics;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace RiverFeatures.Rivers
{
    /// <summary>
    /// River hierarchy for the Rivers mod (5.0.2): longer main stems, main/secondary branches at forks, tributary width caps,
    /// deltas and oxbow lakes. Harmony patches on Rivers' network generation (all applied by reflection, nothing referenced at
    /// compile time):
    ///  - RiverRegion.GenerateZones prefix: sets maxNodes (river length) on the region's config.
    ///  - RiverRegion.GenerateRiver prefix/postfix: a fork enqueues two equal requests; the postfix makes one of them the
    ///    secondary branch by advancing its stage (less node budget). Prefix also stops a river at MaxNodesPerRiver.
    ///  - River.AssignRiverSizes postfix (called once per river, before Rivers adds source lakes and indexes segments):
    ///    hierarchy (longest upstream path = main stem), tributary width caps, then delta and oxbow nodes appended to the river.
    /// Any failure disables the mod for the session with one log line; Rivers then runs unchanged.
    /// </summary>
    public class RiverHierarchySystem : ModSystem
    {
        internal const string ConfigFile = "riverfeatures-rivers.json";
        const string HarmonyId = "riverfeatures";

        static ICoreServerAPI sapi;
        /// <summary>The server API of the running world (null before the first server start); used by the in-game settings page (ConfigUiHost).</summary>
        internal static ICoreServerAPI ServerApi => sapi;
        static HierarchyConfig cfg;
        static RiversAdapter rv;
        static volatile bool disabled;
        static long seed;
        static int errorLogged;
        static long statForks, statCapped, statDeltas, statDeltaChannels, statOxbows, statRivers, statStopped;
        static long statTrimmed, statSlowed, statDeltaNoOcean, statMouthColumns, statDryNodes, statDryOxbows, statDeltaSmall, statDeltaShallow, statDeltaCarving;
        static double oceanThreshold = 90; // ocean-map units (Rivers' 30 blocks), set at world start
        static int worldMapSizeY = 256;   // for the ocean map's blocks of submerged land (ShoreDepth)

        /// <summary>
        /// 1.1.0-dev.15: estimated water depth (blocks) at a Rivers-local point, for finding the SHORELINE: the ocean map's
        /// blocks of submerged land (Rivers' own measure) less the ground's rise above the sea there (terrain estimate; 0
        /// without one). Deltas, river-mouth fades and delta braids compare it with DeltaShoreDepth. Before, they used
        /// Rivers' oceanThreshold (30 blocks of submerged land, the edge of Rivers' ocean zones), far out past the shore.
        /// </summary>
        static System.Func<P2, double> ShoreDepth(GameTerrain gt, TerrainModel model, P2 origin)
        {
            var o0 = origin;
            return q =>
            {
                double sub = RiverNet.SubmergedBlocks(gt.OceanAt(o0.X + q.X, o0.Z + q.Z), worldMapSizeY);
                double rise = 0;
                if (model != null && model.At(o0.X + q.X, o0.Z + q.Z, 0, out _, out double hi)) rise = hi - model.SeaLevel;
                return RiverNet.ShoreWater(sub, rise);
            };
        }
        static GameTerrain terrain;
        static int terrainLogged;
        /// <summary>The RiverRegion whose GenerateZones is running on this thread (AssignRiverSizes is called inside it).</summary>
        [ThreadStatic] static object currentRegion;
        /// <summary>True while GenerateZones rebuilds a region already built this world (ZonesPrefix): nothing is counted or logged again.</summary>
        [ThreadStatic] static bool repeatBuild;
        static readonly System.Collections.Concurrent.ConcurrentDictionary<(long, long), byte> regionsBuilt = new System.Collections.Concurrent.ConcurrentDictionary<(long, long), byte>();
        static readonly ConditionalWeakTable<object, object> configsDone = new ConditionalWeakTable<object, object>();

        /// <summary>Adds to a session counter, except during a repeat build of a region (ZonesPrefix).</summary>
        static void CountOnce(ref long counter, long n = 1) { if (!repeatBuild && n != 0) Interlocked.Add(ref counter, n); }

        /// <summary>A /rffind entry, except during a repeat build of a region.</summary>
        static void LogOnce(double x, double z, string kind) { if (!repeatBuild) FeatureLog.Add(x, z, kind); }

        /// <summary>A river-index segment, except during a repeat build of a region (the first build added it).</summary>
        static void IndexOnce(double x1, double z1, double x2, double z2, double size) { if (!repeatBuild) RiverIndex.Add(x1, z1, x2, z2, size); }

        /// <summary>Per-world reset of every session counter and once-flag (a second world in the same game session starts clean).</summary>
        static void ResetWorld()
        {
            statForks = statCapped = statDeltas = statDeltaChannels = statOxbows = statRivers = statStopped = 0;
            statTrimmed = statSlowed = statDeltaNoOcean = statMouthColumns = statDryNodes = statDryOxbows = statDeltaSmall = statDeltaShallow = statDeltaCarving = 0;
            statLakeFits = statLakeVaried = statLakeShrunk = statLakePond = statLakeDropped = 0;
            statLakes = statLakeMissed = statLakeShapes0 = statLakeShapes1 = statLakeShapes2 = statLakeShapes3 = statLakeShapes4 = 0;
            statDeltaRolledSmall = statDeltaRolledCarving = statDeltaRolledShallow = statDeltaNarrowArms = statDeltaClamped = statDeltaSeaCapped = statCoastShiftSum = statCoastShiftN = 0; RiverNet.NarrowArmDeltas = RiverNet.TransverseRejected = 0;
            statDeltaRolled = statDeltaPlaced = statBranchTrimmed = statOxbowsMoved = statOxbowsNoSpot = statDeltaDryChannels = statDeltaStemNarrowed = 0;
            statTraceChannel = statTraceBackwater = statTracePocket = 0;
            statRapids = 0; rapidsOff = false;
            statCharSandy = statCharMixed = statCharRocky = statCharNoTerrain = 0; characterOff = false;
            statFans = statFanChannels = statFanOutside = statFanNoTerrain = 0; fansOff = false; fanStats.Reset();
            statBraids = statBraidChannels = statBraidNoTerrain = statBraidOutside = 0; braidsOff = false;
            statDeltaBraids = statDeltaBraidChannels = 0; deltaBraidsOff = false; deltaBraidStats.Clear();
            lock (braidStatsLock) braidStats = new BraidStats();
            statRegions = statEmptyRegions = statRegionErrors = statRextSkipped = 0; zonesErrorLogged = 0;
            Array.Clear(statDeltaLooks, 0, statDeltaLooks.Length);
            errorLogged = 0; lakeShapesOff = false;
            regionsBuilt.Clear();
        }

        Harmony harmony;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Server;

        // After Rivers (RiversMod 5, RiversApi 0) so its config is loaded before the first region is generated.
        public override double ExecuteOrder() => 6;

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            try { cfg = api.LoadModConfig<HierarchyConfig>(ConfigFile); } catch (Exception e) { api.Logger.Warning("[RiverFeatures] {0}", "config unreadable (" + e.Message + "); using defaults"); cfg = null; }
            cfg ??= new HierarchyConfig();
            if (cfg.Migrate()) api.Logger.Notification("[RiverFeatures] {0}", "config upgraded to version " + HierarchyConfig.CurrentVersion + " (new keys added with their defaults; see the README key table).");
            cfg.Sanitize();
            // Rivers Extended (if installed) reshapes river mouths itself (EstuaryExtension) and smooths shores and valley falloff;
            // its zone, sampling and carving patches work alongside this mod, but two systems shaping the same mouth would fight.
            try
            {
                if (api.ModLoader.IsModEnabled("riversextended"))
                {
                    rextActive = true;
                    api.Logger.Notification("[RiverFeatures] {0}", "Rivers Extended is installed: its estuaries shape the river mouths, so River Features leaves mouth depth alone; "
                        + (cfg.DeltasWithRiversExtended ? "River Features deltas stay on beside its estuaries (DeltasWithRiversExtended)" : "River Features makes no deltas (DeltasWithRiversExtended false)")
                        + ". Hierarchy, length, oxbows, traces, dry rivers, headwaters and source lakes stay on.");
                }
            }
            catch (Exception) { }
            try { api.StoreModConfig(cfg, ConfigFile); } catch (Exception) { }
            // Reference sheet of both config files (current value, default, range, meaning): the mod's own file only.
            try
            {
                var lakes = TerrainWatersSystem.Store?.Current ?? new ConfigStore(api).Peek();
                string err = SettingsSheet.Write(api.GetOrCreateDataPath("ModConfig"), lakes, cfg);
                if (err != null) api.Logger.Warning("[RiverFeatures] {0}", "could not write " + SettingsSheet.FileName + " (" + err + ").");
            }
            catch (Exception) { }
            if (!cfg.Enabled) { api.Logger.Notification("[RiverFeatures] disabled in {0}.", ConfigFile); return; }

            var riversAsm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "Rivers");
            if (riversAsm == null) { api.Logger.Warning("[RiverFeatures] Rivers assembly not found; nothing changed."); return; }
            rv = RiversAdapter.TryBind(riversAsm);
            if (!rv.Ok)
            {
                api.Logger.Warning("[RiverFeatures] {0}", "this Rivers version does not match (missing " + rv.Missing + "); the mod stays off and Rivers runs unchanged.");
                return;
            }
            try
            {
                harmony = new Harmony(HarmonyId);
                harmony.Patch(rv.GenerateZones, prefix: new HarmonyMethod(typeof(RiverHierarchySystem), nameof(ZonesPrefix)),
                    finalizer: new HarmonyMethod(typeof(RiverHierarchySystem), nameof(ZonesFinalizer)));
                harmony.Patch(rv.GenerateRiver, prefix: new HarmonyMethod(typeof(RiverHierarchySystem), nameof(RiverPrefix)),
                    postfix: new HarmonyMethod(typeof(RiverHierarchySystem), nameof(RiverPostfix)));
                harmony.Patch(rv.AssignRiverSizes, postfix: new HarmonyMethod(typeof(RiverHierarchySystem), nameof(SizesPostfix)));
                if (rv.AddLake != null && rv.AddLake.GetParameters().Length == 5)
                    harmony.Patch(rv.AddLake, postfix: new HarmonyMethod(typeof(RiverHierarchySystem), nameof(LakePostfix)));
                else api.Logger.Warning("[RiverFeatures] {0}", "RiverRegion.AddLake not found; source lakes keep Rivers' own teardrop shape.");
                // Dry channels (dry rivers, dry oxbows): optional; without them none are made.
                try
                {
                    if (rv.BindDry(riversAsm))
                    {
                        DryChannels.Bind(rv.SegNode);
                        typeof(DryChannels.Acc<>).MakeGenericType(rv.TSample).GetMethod("Init").Invoke(null, new object[] { rv.SampleBank });
                        harmony.Patch(rv.SampleSelf, postfix: new HarmonyMethod(typeof(DryChannels).GetMethod(nameof(DryChannels.SelfPostfix)).MakeGenericMethod(rv.TSample)));
                        harmony.Patch(rv.SampleConnector, postfix: new HarmonyMethod(typeof(DryChannels).GetMethod(nameof(DryChannels.ConnectorPostfix)).MakeGenericMethod(rv.TSample)));
                        dryOn = true;
                    }
                    else api.Logger.Warning("[RiverFeatures] {0}", "Rivers' sampling members not found; no dry rivers or dry oxbows.");
                }
                catch (Exception e) { api.Logger.Warning("[RiverFeatures] {0}", "dry-channel patch failed (" + e.Message + "); no dry rivers or dry oxbows."); }
            }
            catch (Exception e)
            {
                api.Logger.Error("[RiverFeatures] {0}", "patching Rivers failed (" + e.Message + "); the mod stays off.");
                try { harmony?.UnpatchAll(HarmonyId); } catch (Exception) { }
                return;
            }
            if (rextActive) PatchRiversExtended(api);
            api.Event.InitWorldGenerator(() =>
            {
                seed = api.WorldManager.Seed;
                foreach (var line in cfg.ApplyWorldSettings(k => api.World.Config?.GetString(k, null)))
                    api.Logger.Notification("[RiverFeatures] {0}", "world setting " + line + " (overrides the mod config for this world).");
                // GenMaps, landforms and Rivers' valley noise are set up in InitWorldGen; bind on first use (BindTerrain).
                terrain = null; terrainLogged = 0; mouthBankMax = double.NaN; DryChannels.Cap = double.NaN; FeatureLog.Clear(); RiverLog.Clear(); DeltaZones.Clear(); BraidZones.Clear(); RapidZones.Clear(); FanZones.Clear(); CharacterZones.Clear(); RiverIndex.Clear(); ResetWorld();
                // Rivers' oceanThreshold is in BLOCKS of submerged land (RiverConfig.cs comment), compared in SetZoneOceanicity
                // against oceanMapValue x (MapSizeY / 256, integer division) x 0.33333 (read from IL). Convert it to ocean-map units
                // (0..255), which OceanAt returns: 30 blocks = map value 90 on a 256- or 320-high world.
                try
                {
                    var lc = rv.CfgLoaded.GetValue(null); var ot = lc?.GetType().GetField("oceanThreshold")?.GetValue(lc);
                    double blocks = ot != null ? Convert.ToDouble(ot) : 30;
                    oceanThreshold = RiverNet.OceanMapThreshold(blocks, api.WorldManager.MapSizeY);
                    worldMapSizeY = api.WorldManager.MapSizeY;
                }
                catch (Exception) { oceanThreshold = RiverNet.OceanMapThreshold(30, 256); }
            }, "standard");
            api.Event.ServerRunPhase(EnumServerRunPhase.Shutdown, () => api.Logger.Notification("[RiverFeatures] {0}", "Rivers regions this session: built " + statRegions
                + ", with no rivers " + statEmptyRegions + " (inland or no coast, or no spawn roll hit), failed to build " + statRegionErrors
                + (rextActive ? "; Rivers Extended estuaries skipped on River Features' own chains " + statRextSkipped : "") + "."));
            api.Event.ServerRunPhase(EnumServerRunPhase.Shutdown, () =>
                api.Logger.Notification("[RiverFeatures] stage 2 this session: deltas by look sandy/marshy/overgrown/dry/intermittent/rocky {0}, dry delta channels {1}, deltas with bank character {2}; traces of the past dry channel/backwater/pocket {3}/{4}/{5}; climate from {6} (influence {7}); tributary nodes cut back where they crowded another channel {8}; delta channels placed {9} of {10} rolled; main-stem nodes narrowed to a delta arm {11}.",
                    string.Join("/", statDeltaLooks), statDeltaDryChannels, DeltaZones.Count, statTraceChannel, statTraceBackwater, statTracePocket,
                    ClimateSources.Registered?.Name ?? "the game climate map", cfg.ClimateInfluence, statBranchTrimmed, statDeltaPlaced, statDeltaRolled, statDeltaStemNarrowed));
            api.Event.ServerRunPhase(EnumServerRunPhase.Shutdown, () =>
                api.Logger.Notification("[RiverFeatures] this session: rivers {0}, forks made secondary {1}, tributary nodes narrowed {2}, deltas {3} ({4} channels), oxbow lakes {5} (placed at another spot {6}, no spot on flat ground clear of other rivers and lakes {21}), headwater nodes trimmed on steep ground {7}, headwater nodes slowed {8}, rivers stopped at the node cap {9}, river mouths without an ocean map (no delta possible) {10}, river mouths faded at the coast {11}, dry river nodes {12}, dry oxbows {13}, deltas by type small/carving/shallow {14}/{15}/{16}, source lakes {17} (teardrop/oval/finger/winding/lobed {18}; not found to reshape {19}; clear of rivers as planned/other variant/shrunk/small pond/removed {20}).",
                    statRivers, statForks, statCapped, statDeltas, statDeltaChannels, statOxbows, statOxbowsMoved, statTrimmed, statSlowed, statStopped, statDeltaNoOcean, statMouthColumns, statDryNodes, statDryOxbows, statDeltaSmall, statDeltaCarving, statDeltaShallow, statLakes, statLakeShapes0 + "/" + statLakeShapes1 + "/" + statLakeShapes2 + "/" + statLakeShapes3 + "/" + statLakeShapes4, statLakeMissed, statLakeFits + "/" + statLakeVaried + "/" + statLakeShrunk + "/" + statLakePond + "/" + statLakeDropped, statOxbowsNoSpot));
            // 1.1.0-dev.12: the delta braid line is always written, also when braids are off (BraidsEnabled false is the default,
            // which is why no delta braid was found or logged for /rffind), so the log says why there are none.
            api.Event.ServerRunPhase(EnumServerRunPhase.Shutdown, () => api.Logger.Notification("[RiverFeatures] {0}", !cfg.BraidsEnabled
                ? "1.1 delta braids (experimental) this session: none, BraidsEnabled is false in riverfeatures-rivers.json (set it to true to place braids in deltas and on main stems)."
                : "1.1 delta braids (experimental) this session: " + statDeltaBraids + " braids, " + statDeltaBraidChannels + " side channels" + (deltaBraidsOff ? "; switched off after an error (see above)" : "")
                    + "; delta reaches by outcome: " + deltaBraidStats + "."));
            api.Event.ServerRunPhase(EnumServerRunPhase.Shutdown, () => api.Logger.Notification("[RiverFeatures] {0}", "1.1.0-dev.15 deltas by type rolled -> kept small "
                + statDeltaRolledSmall + " -> " + statDeltaSmall + ", carving " + statDeltaRolledCarving + " -> " + statDeltaCarving + ", shallow " + statDeltaRolledShallow + " -> " + statDeltaShallow
                + "; with narrower arms (before the region check) " + RiverNet.NarrowArmDeltas + "; depth-clamped nodes inside delta footprints " + statDeltaClamped + "; deltas whose stem runs on past the sea reach (" + cfg.DeltaMaxSeaReach + " blocks, capped there) " + statDeltaSeaCapped
                + "; arm meanders straightened for heading across the delta " + RiverNet.TransverseRejected
                + "; delta coasts at the shoreline (DeltaShoreDepth " + cfg.DeltaShoreDepth + " blocks of water), on average "
                + (statCoastShiftN > 0 ? (statCoastShiftSum / statCoastShiftN).ToString() : "-") + " blocks inland of Rivers' ocean-zone edge used before 1.1.0-dev.15."));
            if (cfg.BraidsEnabled && cfg.BraidMainStem)
                api.Event.ServerRunPhase(EnumServerRunPhase.Shutdown, () => api.Logger.Notification("[RiverFeatures] {0}", "1.1 braided reaches (experimental) this session: "
                    + statBraids + " braids, " + statBraidChannels + " side channels" + (braidsOff ? "; switched off after an error (see above)" : "")
                    + "; planned but outside the region margin " + statBraidOutside + ", rivers without a terrain estimate " + statBraidNoTerrain
                    + "; why not: " + BraidReport() + "."));
            if (cfg.FansEnabled)
                api.Event.ServerRunPhase(EnumServerRunPhase.Shutdown, () => api.Logger.Notification("[RiverFeatures] {0}", "1.1 alluvial fans (experimental) this session: "
                    + statFans + " fans, " + statFanChannels + " dry distributaries" + (!dryOn ? " (none possible: Rivers' sampling hook unavailable, distributaries could not be kept dry)" : "") + (fansOff ? "; switched off after an error (see above)" : "")
                    + "; planned but outside the region margin " + statFanOutside + ", rivers without a terrain estimate " + statFanNoTerrain
                    + "; why not: " + fanStats.Report() + "."));
            if (cfg.RapidsEnabled)
                api.Event.ServerRunPhase(EnumServerRunPhase.Shutdown, () => api.Logger.Notification("[RiverFeatures] {0}", "1.1 rapids (experimental) this session: "
                    + statRapids + " rapids" + (!dryOn ? " (look only: Rivers' sampling hook unavailable, beds not raised)" : "") + (rapidsOff ? "; switched off after an error (see above)" : "") + "."));
            if (cfg.RiverCharacterEnabled)
                api.Event.ServerRunPhase(EnumServerRunPhase.Shutdown, () => api.Logger.Notification("[RiverFeatures] {0}", "1.1 river character (experimental) this session: river nodes sandy/mixed/rocky "
                    + statCharSandy + "/" + statCharMixed + "/" + statCharRocky + ", rivers without a terrain estimate " + statCharNoTerrain
                    + (characterOff ? "; switched off after an error (see above)" : "") + "."));
            api.Logger.Notification("[RiverFeatures] active: max river length {0} blocks, tributary length share {1}, width share {2} (cap {3}), delta chance {4}, oxbow chance {5}, source lake chance {6}.",
                cfg.MaxRiverLengthBlocks, cfg.TributaryLengthShare, cfg.TributaryWidthShare, cfg.TributaryMaxSize, cfg.DeltaChance, cfg.OxbowChance,
                cfg.SourceLakeChance < 0 ? "Rivers' own (lakeChance in rivers.json)" : cfg.SourceLakeChance.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        public override void Dispose()
        {
            try { harmony?.UnpatchAll(HarmonyId); } catch (Exception) { }
            sapi = null; rv = null; disabled = false;
        }

        static void Fail(Exception e)
        {
            disabled = true;
            if (Interlocked.Exchange(ref errorLogged, 1) == 0)
                sapi?.Logger.Error("[RiverFeatures] {0}", "error while adjusting Rivers' network; the mod is off for the rest of the session: " + e);
        }

        // ---------------------------------------------------------------- patches

        /// <summary>Sets maxNodes from MaxRiverLengthBlocks on the region's config (and Rivers' loaded config), once per config object.</summary>
        /// <summary>Per-thread region state saved by ZonesPrefix and restored by ZonesFinalizer (a region built inside another's build).</summary>
        public sealed class ZoneState { public object Region; public bool Repeat; }

        public static void ZonesPrefix(object __instance, out ZoneState __state)
        {
            // Saved so a region built while another is being built on this thread (Rivers Extended's cross-region sampling can
            // ask for a neighbour region) does not leave the outer build without its region when the inner one finishes.
            __state = new ZoneState { Region = currentRegion, Repeat = repeatBuild };
            currentRegion = __instance;
            repeatBuild = false;
            if (disabled) return;
            // Rivers rebuilds a region's whole network every time it loads the region. The rebuild must be reshaped exactly as
            // the first time (same nodes, same dry channels), but its counters, /rffind entries and river-index segments are
            // already recorded: only the first build of a region this world records them (CountOnce, LogOnce).
            try
            {
                var o = rv.RegionOrigin(__instance);
                if (!double.IsNaN(o.X)) repeatBuild = !regionsBuilt.TryAdd(((long)o.X, (long)o.Z), 0);
            }
            catch (Exception) { repeatBuild = false; }
            try
            {
                foreach (var c in new[] { rv.RegionConfig.GetValue(__instance), rv.CfgLoaded.GetValue(null) })
                {
                    if (c == null || configsDone.TryGetValue(c, out _)) continue;
                    if (cfg.MaxRiverLengthBlocks > 0)
                    {
                        // River length only sets Rivers' maxNodes (how far GenerateRiver lets a river grow, in memory; rivers.json
                        // is never written). riverSpawnChance is not touched: Rivers rolls it per coastal zone before any river
                        // grows, so where rivers start does not depend on their length. Floor at Rivers' minNodes (see MaxNodesFor).
                        int minNodes = 1;
                        try { if (rv.CfgMinNodes != null) minNodes = Convert.ToInt32(rv.CfgMinNodes.GetValue(c)); } catch (Exception) { }
                        int nodes = RiverNet.MaxNodesFor(cfg.MaxRiverLengthBlocks, (int)rv.CfgMinLength.GetValue(c), (int)rv.CfgLengthVariation.GetValue(c), minNodes);
                        rv.CfgMaxNodes.SetValue(c, nodes);
                    }
                    // Source lakes (flight test 11): Rivers rolls lakeChance once per river end node and adds a lake there
                    // (RiverRegion, after the river is built). Dry river tips have no end flag, so they never get one.
                    if (cfg.SourceLakeChance >= 0 && rv.CfgLakeChance != null)
                        rv.CfgLakeChance.SetValue(c, Convert.ChangeType(cfg.SourceLakeChance, rv.CfgLakeChance.FieldType));
                    configsDone.Add(c, new object());
                }
            }
            catch (Exception e) { Fail(e); }
        }

        static long statLakeFits, statLakeVaried, statLakeShrunk, statLakePond, statLakeDropped;
        static long statLakes, statLakeMissed, statLakeShapes0, statLakeShapes1, statLakeShapes2, statLakeShapes3, statLakeShapes4;

        /// <summary>
        /// Flight test 12: Rivers' source lake (AddLake) is always one widening node, a teardrop. Reshape it into a shape picked
        /// from a hash of its position (LakeShapes), and log it for /rffind. Args: minSize, maxSize, river, parent, angle.
        /// </summary>
        public static void LakePostfix(object __instance, object[] __args)
        {
            // Isolated from the rest of the mod: a failure here only stops lake reshaping (Rivers' own teardrop lakes stay),
            // it never switches the river network patches off. ReshapeLake is all-or-nothing, so a failed lake is untouched.
            if (disabled || lakeShapesOff) return;
            try
            {
                var river = __args[2]; var parent = __args[3];
                var lake = river == null ? null : rv.NewLakeNode(river, parent);
                if (lake == null) { CountOnce(ref statLakeMissed); return; }
                var a = rv.StartOf(lake); var b = rv.EndOf(lake);
                var dir = (b - a).Normalized();
                float s0 = (float)rv.NodeStartSize.GetValue(lake), e = (float)rv.NodeEndSize.GetValue(lake);
                double Rnd(int salt) => RiverNet.Hash01(seed, (long)a.X, (long)a.Z, 500 + salt);
                List<LakeShapes.Piece> pieces;
                LakeShape shape;
                if (cfg.VariedSourceLakes)
                {
                    // Flight tests 13/14: procedural shape, kept LakeRiverClearance blocks of land away from every channel and
                    // lake of the region (Rivers has generated all of the region's rivers before it adds any lake). Only the
                    // lake's own river is exempt, and only at the join near the start.
                    double join = s0 + 24;
                    float unsized = 50f;
                    try { var lc = rv.CfgLoaded.GetValue(null); if (lc != null) unsized = (float)rv.CfgMaxSize.GetValue(lc); } catch (Exception) { }
                    var obstacles = rv.ObstaclesNear(__instance, river, lake, a, LakeShapes.MaxReach + 80, unsized);
                    var (plan, how) = LakeShapes.Fit(a, dir, s0, e, Rnd, obstacles, cfg.LakeRiverClearance, join);
                    if (how == LakeShapes.FitResult.Dropped)
                    {
                        // Even a small pond would crowd another river: remove Rivers' lake (the source stays a plain river end).
                        rv.RemoveTip(river, lake);
                        CountOnce(ref statLakeDropped);
                        return;
                    }
                    pieces = plan;
                    shape = LakeShapes.Classify(plan);
                    rv.ReshapeLake(river, lake, pieces, seed);
                    CountOnce(ref how == LakeShapes.FitResult.Fits ? ref statLakeFits : ref how == LakeShapes.FitResult.Varied ? ref statLakeVaried
                        : ref how == LakeShapes.FitResult.Shrunk ? ref statLakeShrunk : ref statLakePond);
                }
                else
                {
                    shape = LakeShape.Teardrop;
                    pieces = new List<LakeShapes.Piece> { new LakeShapes.Piece(a, b, s0, e, -1) };
                }
                CountOnce(ref statLakes);
                CountOnce(ref shape == LakeShape.Teardrop ? ref statLakeShapes0 : ref shape == LakeShape.Oval ? ref statLakeShapes1
                    : ref shape == LakeShape.Finger ? ref statLakeShapes2 : ref shape == LakeShape.Winding ? ref statLakeShapes3 : ref statLakeShapes4);
                var origin = rv.RegionOrigin(__instance);
                if (!double.IsNaN(origin.X))
                {
                    double cx = 0, cz = 0;
                    foreach (var p in pieces) { cx += (p.A.X + p.B.X) * 0.5; cz += (p.A.Z + p.B.Z) * 0.5; }
                    foreach (var p in pieces) IndexOnce(origin.X + p.A.X, origin.Z + p.A.Z, origin.X + p.B.X, origin.Z + p.B.Z, Math.Max(p.SizeA, p.SizeB));
                    LogOnce(origin.X + cx / pieces.Count, origin.Z + cz / pieces.Count, "lake-source-" + shape.ToString().ToLowerInvariant());
                }
            }
            catch (Exception e)
            {
                lakeShapesOff = true;
                sapi?.Logger.Warning("[RiverFeatures] {0}", "source-lake reshaping failed and is off for the rest of the session (Rivers' own lakes and everything else keep working): " + e);
            }
        }

        static volatile bool lakeShapesOff;

        public static Exception ZonesFinalizer(object __instance, Exception __exception, ZoneState __state)
        {
            bool repeat = repeatBuild;
            currentRegion = __state?.Region;
            repeatBuild = __state?.Repeat ?? false;
            if (__state?.Region == null) terrain?.ClearCache();
            // A Rivers region whose build throws comes back without rivers; with Rivers Extended that looked like "no rivers at
            // all". Say so once, with the error, instead of passing it on silently (the exception itself still propagates).
            if (__exception != null)
            {
                Interlocked.Increment(ref statRegionErrors);
                if (Interlocked.Exchange(ref zonesErrorLogged, 1) == 0)
                    sapi?.Logger.Error("[RiverFeatures] {0}", "a Rivers region failed to build (its rivers are missing)" + (rextActive ? ", with Rivers Extended active" : "")
                        + "; logged once, later failures are counted in the shutdown line: " + __exception);
            }
            else if (!repeat && !disabled && rv != null)
            {
                try
                {
                    CountOnceAfter(ref statRegions);
                    if (rv.RegionRivers?.GetValue(__instance) is ICollection rs && rs.Count == 0) CountOnceAfter(ref statEmptyRegions);
                }
                catch (Exception) { }
            }
            return __exception;
        }

        // ---------------------------------------------------------------- Rivers Extended compatibility

        /// <summary>River nodes River Features added (delta channels, oxbows, traces); weak, so rebuilt regions can be collected.</summary>
        static readonly ConditionalWeakTable<object, object> ownNodes = new ConditionalWeakTable<object, object>();
        static readonly object ownMark = new object();

        public static void MarkOwn(object node) { if (node != null) ownNodes.AddOrUpdate(node, ownMark); }

        /// <summary>Whether a node was added by River Features.</summary>
        public static bool IsOwn(object node) => node != null && ownNodes.TryGetValue(node, out _);

        /// <summary>
        /// Pure decision for <see cref="RextMouthPrefix"/>: skip the call when any argument is a node River Features added.
        /// Rivers Extended's estuary extension (EstuaryExtensionPatch.TryExtendMouth, read from its IL) takes every river node
        /// with no parent node and no parent segment for a river mouth and extends it toward the sea by up to 144 blocks at 1.35x
        /// width. River Features' oxbows, traces and delta channels are such unparented chains, so without this each of them
        /// would get a false "estuary".
        /// </summary>
        public static bool ShouldSkipMouth(object[] args, System.Func<object, bool> isOwn)
        {
            if (args == null || isOwn == null) return false;
            foreach (var a in args) if (a != null && isOwn(a)) return true;
            return false;
        }

        /// <summary>Harmony prefix on Rivers Extended's TryExtendMouth: not for River Features' own nodes (returns false = not extended).</summary>
        public static bool RextMouthPrefix(object[] __args, ref bool __result)
        {
            try
            {
                if (!ShouldSkipMouth(__args, IsOwn)) return true;
                Interlocked.Increment(ref statRextSkipped);
                __result = false;
                return false;
            }
            catch (Exception) { return true; }
        }

        /// <summary>
        /// When Rivers Extended is loaded: patch its estuary extension so it leaves River Features' own chains alone. A missing
        /// or changed method is one clear warning (River Features keeps working; only the false estuaries may appear).
        /// </summary>
        void PatchRiversExtended(ICoreServerAPI api)
        {
            try
            {
                var rext = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "RiversExtended");
                var t = rext?.GetType("RainRiverPatch.EstuaryExtensionPatch");
                var m = t?.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                    .FirstOrDefault(x => x.Name == "TryExtendMouth" && x.ReturnType == typeof(bool));
                if (m == null)
                {
                    api.Logger.Warning("[RiverFeatures] {0}", "Rivers Extended is installed but its estuary extension (RainRiverPatch.EstuaryExtensionPatch.TryExtendMouth) was not found"
                        + (rext == null ? " (assembly RiversExtended not loaded)" : "") + "; this River Features version was checked against Rivers Extended 0.1.0. Its estuaries may also extend River Features' oxbows and traces; set EstuaryExtension.Enabled false in riversextended.json if they look wrong.");
                    return;
                }
                harmony.Patch(m, prefix: new HarmonyMethod(typeof(RiverHierarchySystem), nameof(RextMouthPrefix)));
                api.Logger.Notification("[RiverFeatures] {0}", "Rivers Extended compatibility: its estuary extension now skips River Features' oxbows, traces and delta channels (they are not river mouths).");
            }
            catch (Exception e)
            {
                api.Logger.Warning("[RiverFeatures] {0}", "could not adapt to Rivers Extended's estuary extension (" + e.Message + "); River Features keeps working, but Rivers Extended may extend its oxbows and traces like river mouths.");
            }
        }

        /// <summary>A session counter outside the build's repeat check (the finalizer already decided it is a first build).</summary>
        static void CountOnceAfter(ref long counter) => Interlocked.Increment(ref counter);

        static long statRegions, statEmptyRegions, statRegionErrors, statRextSkipped;
        static int zonesErrorLogged;

        /// <summary>The terrain estimate, bound once the world generator is initialised; null (one log line) when unavailable.</summary>
        static GameTerrain BindTerrain()
        {
            var t = terrain;
            if (t != null) return t.Ok ? t : null;
            var asm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "Rivers");
            t = GameTerrain.Bind(sapi, asm, rv.CfgLoaded.GetValue(null));
            terrain = t;
            if (Interlocked.Exchange(ref terrainLogged, 1) == 0)
            {
                if (t.Ok)
                {
                    bool pv = false;
                    try { pv = sapi.ModLoader.IsModEnabled("plainsandvalleys"); } catch (Exception) { }
                    sapi.Logger.Notification("[RiverFeatures] {0}", "terrain estimate bound (landform map + Rivers valley, " + t.LandformCount + " landforms"
                        + (pv ? ", including Plains and Valleys'" : "") + "): oxbows need relief <= " + cfg.OxbowMaxRelief + " blocks, headwaters <= " + cfg.HeadwaterMaxRise + " blocks above the water.");
                    if (t.UnreadableLandforms.Length > 0)
                        sapi.Logger.Warning("[RiverFeatures] {0}", "landform(s) with an unreadable terrain curve (terrainYKeyPositions / terrainYKeyThresholds missing or of different length): "
                            + string.Join(", ", t.UnreadableLandforms) + ". Deltas, oxbows and traces are not placed where they dominate.");
                }
                else sapi.Logger.Warning("[RiverFeatures] {0}", "terrain estimate unavailable (" + t.Missing + "): oxbow and headwater terrain checks are off.");
            }
            return t.Ok ? t : null;
        }

        /// <summary>Remembers the queue length (fork detection) and stops a river at MaxNodesPerRiver.</summary>
        public static bool RiverPrefix(object[] __args, ref bool __result, out int __state)
        {
            __state = -1;
            if (disabled) return true;
            try
            {
                if (__args[4] != null && rv.Nodes(__args[4]).Count >= cfg.MaxNodesPerRiver)
                {
                    CountOnce(ref statStopped);
                    __result = false;
                    return false; // skip Rivers' GenerateRiver: this branch ends here
                }
                if (__args[6] is ICollection q) __state = q.Count;
            }
            catch (Exception e) { Fail(e); }
            return true;
        }

        /// <summary>A fork enqueued two requests with the same stage: give the secondary one (picked by a position hash) less budget.</summary>
        public static void RiverPostfix(bool __result, object[] __args, int __state)
        {
            if (disabled || !__result || __state < 0 || cfg.TributaryLengthShare >= 1.0) return;
            try
            {
                if (!(__args[6] is ICollection q) || q.Count - __state != 2) return;
                object a = null, b = null;
                int i = 0;
                foreach (var r in (IEnumerable)q) { if (i == __state) a = r; else if (i == __state + 1) b = r; i++; }
                if (a == null || b == null) return;
                var start = (Vector2d)rv.ReqStartPos.GetValue(a);
                var secondary = RiverNet.Hash01(seed, (long)start.X, (long)start.Y, 41) < 0.5 ? a : b;
                int stage = (int)rv.ReqStage.GetValue(secondary);
                int maxNodes = CurrentMaxNodes();
                rv.ReqStage.SetValue(secondary, RiverNet.SecondaryStage(stage, maxNodes, cfg.TributaryLengthShare));
                CountOnce(ref statForks);
            }
            catch (Exception e) { Fail(e); }
        }

        static int CurrentMaxNodes()
        {
            var loaded = rv.CfgLoaded.GetValue(null);
            return loaded != null ? (int)rv.CfgMaxNodes.GetValue(loaded) : 20;
        }

        /// <summary>After Rivers sized one river: hierarchy and width caps, then deltas and oxbows (new nodes appended).</summary>
        public static void SizesPostfix(object __instance)
        {
            if (disabled) return;
            try
            {
                var nodes = rv.Nodes(__instance);
                if (nodes == null || nodes.Count == 0) return;
                CountOnce(ref statRivers);
                var net = rv.Read(nodes);

                // Terrain estimate (world coordinates = region origin + Rivers-local positions).
                var origin = rv.RegionOrigin(currentRegion);
                var gt = double.IsNaN(origin.X) ? null : BindTerrain();
                var model = gt?.Model(cfg.TerrainNoiseShare);

                // Headwaters on steep ground: remove source tips whose ground stands well above the water (sea level).
                if (model != null && cfg.HeadwaterMaxRise > 0 && cfg.HeadwaterMaxTrimNodes > 0)
                {
                    var trim = TerrainRules.HeadwatersToTrim(net,
                        (i, removed) => TerrainRules.HeadwaterRise(net, i, cfg.HeadwaterBankMargin, model, origin, removed) > cfg.HeadwaterMaxRise,
                        cfg.HeadwaterMaxTrimNodes, minKeep: 2);
                    if (trim.Count > 0)
                    {
                        var objs = trim.OrderByDescending(i => i).Select(i => nodes[i]).ToList(); // tips before their parents
                        foreach (var o in objs) rv.RemoveTip(__instance, o);
                        CountOnce(ref statTrimmed, objs.Count);
                        net = rv.Read(nodes);
                    }
                }

                var h = RiverNet.Classify(net);
                // Flight test 16: tributaries running right beside another channel are cut back where they crowd it.
                if (cfg.BranchMinSpacing > 0)
                {
                    var crowd = RiverNet.CrowdedBranches(net, h, cfg.BranchMinSpacing);
                    if (crowd.Count > 0)
                    {
                        var depth = RiverNet.Depths(net, h);
                        var objs = crowd.OrderByDescending(i => depth[i]).Select(i => nodes[i]).ToList(); // tips before their parents
                        foreach (var o in objs) rv.RemoveTip(__instance, o);
                        CountOnce(ref statBranchTrimmed, objs.Count);
                        net = rv.Read(nodes);
                        h = RiverNet.Classify(net);
                    }
                }
                int capped = RiverNet.CapTributaries(net, h, cfg.TributaryMaxSize, cfg.TributaryWidthShare, cfg.TributaryMinSize);
                rv.WriteSizes(nodes, net);
                CountOnce(ref statCapped, capped);

                // /rffind river: the main stem's length once the tree is final (after trims; deltas, oxbows and traces are
                // added below and are not part of it). First build of a region only, like every other log.
                if (!repeatBuild && !double.IsNaN(origin.X))
                    for (int i = 0; i < net.Count; i++)
                    {
                        if (net[i].Parent >= 0) continue;
                        var stem = RiverNet.MainStem(net, h, i);
                        if (stem == null) continue;
                        var s = stem.Value;
                        RiverLog.Add(new RiverLog.River((int)Math.Round(origin.X + s.Mouth.X), (int)Math.Round(origin.Z + s.Mouth.Z),
                            (int)Math.Round(origin.X + s.Source.X), (int)Math.Round(origin.Z + s.Source.Z), (int)Math.Round(s.Length), s.StemNodes, s.TotalNodes));
                    }

                // Calm headwaters: flow speed ramps up from the sources (Rivers gives every node speed 1).
                if (cfg.HeadwaterCalmBlocks > 0)
                {
                    var speeds = TerrainRules.HeadwaterSpeeds(net, h, cfg.HeadwaterCalmBlocks, cfg.HeadwaterMinSpeed);
                    int slowed = 0;
                    for (int i = 0; i < net.Count && i < nodes.Count; i++)
                    {
                        if (net[i].IsLake) continue;
                        rv.NodeSpeed.SetValue(nodes[i], speeds[i]);
                        if (speeds[i] < 1f) slowed++;
                    }
                    CountOnce(ref statSlowed, slowed);
                }

                var loaded = rv.CfgLoaded.GetValue(null);
                float riversMax = loaded != null ? (float)rv.CfgMaxSize.GetValue(loaded) : 50f;
                int regionSize = loaded != null ? (int)rv.CfgRegionSize.GetValue(loaded) : 32768;
                bool Inside(P2 p) => p.X > 64 && p.Z > 64 && p.X < regionSize - 64 && p.Z < regionSize - 64;
                if (dryOn && double.IsNaN(DryChannels.Cap)) DryChannels.Cap = DryBankCap(loaded);

                // Dry rivers (flight test 7): whole branches without water, likelier where it rains little.
                var dry = new bool[net.Count];
                if (dryOn && gt != null && cfg.DryRiverChance > 0)
                {
                    var o1 = origin; var drySrc = gt.AsClimateSource();
                    // Audit: rain through ClimateSources, so a registered climate source drives dry rivers too. Dry rivers are
                    // a rainfall rule (DryRainLimit), not part of the ClimateInfluence bias.
                    dry = RiverNet.DryRivers(net, h, cfg.DryRiverChance, cfg.DryRainLimit,
                        i => { var c = (net[i].Start + net[i].End) * 0.5; return ClimateSources.At(drySrc, o1.X + c.X, o1.Z + c.Z).Rain; },
                        i => RiverNet.Hash01(seed, (long)net[i].Start.X, (long)net[i].Start.Z, 300));
                    int nDry = 0;
                    for (int i = 0; i < net.Count && i < nodes.Count; i++)
                    {
                        if (!dry[i]) continue;
                        var n = nodes[i];
                        float s0 = Math.Min(net[i].StartSize, cfg.DryRiverMaxSize), s1 = Math.Min(net[i].EndSize, s0);
                        rv.NodeStartSize.SetValue(n, s0); rv.NodeEndSize.SetValue(n, s1);
                        net[i].StartSize = s0; net[i].EndSize = s1;
                        rv.NodeSpeed.SetValue(n, 0f);
                        rv.NodeEndFlag.SetValue(n, false); // no source lake at a dry tip
                        DryChannels.Register(n, new DryChannels.Info
                        {
                            FadeDownstream = net[i].Parent < 0,
                            Start = new Vector2d(net[i].Start.X, net[i].Start.Z), End = new Vector2d(net[i].End.X, net[i].End.Z),
                        });
                        nDry++;
                        // One /rffind entry per dry river: its most downstream dry node (the parent is wet or there is none).
                        int par = net[i].Parent;
                        if (par < 0 || par >= dry.Length || !dry[par])
                        {
                            var mid = (net[i].Start + net[i].End) * 0.5;
                            LogOnce(origin.X + mid.X, origin.Z + mid.Z, "dry-river");
                        }
                    }
                    CountOnce(ref statDryNodes, nDry);
                }

                // Features this postfix adds to the river (delta channels, oxbows, traces), Rivers-local: later ones keep clear of them.
                var deltaClamps = new List<(DryChannels.DepthClamp clamp, bool ownOnly)>();
                int firstAdded = nodes.Count;   // nodes from here on are River Features' own (marked at the end)
                var extras = new List<LakeShapes.Obstacle>();

                // Deltas at the mouth(s).
                for (int i = 0; i < net.Count; i++)
                {
                    var m = net[i];
                    if (m.Parent >= 0 || m.IsLake || dry[i]) continue;
                    // Rivers Extended: its estuary extension owns the river's own mouth (a new node carved out into the sea), so
                    // River Features' mouth fade is left out below; deltas stay on (DeltasWithRiversExtended). Their channels are
                    // separate chains marked as River Features' own, which Rivers Extended's estuaries skip (RextMouthPrefix).
                    if (rextActive && !cfg.DeltasWithRiversExtended) continue;
                    long mx = (long)m.Start.X, mz = (long)m.Start.Z;
                    // Flight test 7: deltas on land at the coast (ocean map), not fanned out at sea from Rivers' offshore mouth.
                    if (gt == null || !gt.HasOcean) { CountOnce(ref statDeltaNoOcean); continue; }
                    var o0 = origin;
                    var shore = ShoreDepth(gt, model, o0);
                    // Flight test 10: river mouths fade out at the coast. Rivers carves every channel column to the same depth, also
                    // out on the shelf; capping the bank factor seaward of the coast (DryChannels, the hook Rivers' terrain really
                    // calls) to a cut that ends at sea level leaves the sea floor alone, with full depth again at the coast.
                    if (dryOn && cfg.MouthShallowRange > 0 && double.IsNaN(mouthBankMax)) mouthBankMax = MouthBankCap(loaded);   // also for delta channel ends
                    if (dryOn && cfg.MouthShallowRange > 0 && !rextActive)
                    {
                        var cst = RiverNet.FindCoast(net, h, i, shore, cfg.DeltaShoreDepth);
                        if (cst != null)
                        {
                            double fade = Math.Max(8, cfg.MouthFadeBlocks);
                            var s0 = cst.Value.Coast + cst.Value.SeaDir * fade;
                            var e0 = s0 - cst.Value.SeaDir * (fade / 0.6);
                            var minfo = new DryChannels.Info { Cap = mouthBankMax, RelaxUpstream = true, Start = new Vector2d(s0.X, s0.Z), End = new Vector2d(e0.X, e0.Z) };
                            // 1.1.0-dev.15: the shoreline can lie further up the stem than the old ocean-zone edge did, so every node from the
                            // mouth up to the one holding the coast (and one more, for the relaxing stretch) gets the fade, not just 3.
                            for (int j = i, k = 0, past = -1; j >= 0 && k < 24 && past != 0; j = h.MainChild[j], k++)
                            {
                                DryChannels.Register(nodes[j], minfo);
                                if (past > 0) past--;
                                else if (past < 0 && RiverNet.DistToSegment(cst.Value.Coast, net[j].Start, net[j].End) < 1) past = 1;
                            }
                            CountOnce(ref statMouthColumns);
                        }
                    }
                    // Stage 2: the delta's character (size, bank material, moisture, plants, branching), leaned by the local
                    // climate at the river's last stretch (DeltaTraits). The shape (small / carving / shallow) is rolled as before.
                    var traits = DeltaTraitRules.Roll(ClimateSources.At(gt.AsClimateSource(), o0.X + m.End.X, o0.Z + m.End.Z),
                        cfg.ClimateInfluence, m.StartSize / Math.Max(1f, riversMax), cfg.DeltaScaleMin, cfg.DeltaScaleMax,
                        salt => RiverNet.Hash01(seed, mx, mz, 600 + salt));
                    var channels = RiverNet.CoastDelta(net, h, i, riversMax, cfg.Delta(),
                        shore, cfg.DeltaShoreDepth,
                        pts => model != null && cfg.DeltaMaxRise > 0 && TooHigh(pts, model, o0, cfg.DeltaMaxRise),
                        salt => RiverNet.Hash01(seed, mx, mz, 100 + salt), out P2 deltaApex, out int rolledCh, out float stemSize, RiverNet.ArmOvershoot(cfg.DeltaMaxSeaReach), traits.Scale, traits.Branching);
                    if (rolledCh > 0)
                    {
                        var rk = RiverNet.RollKind(cfg.Delta(), RiverNet.Hash01(seed, mx, mz, 100 + 4));   // the same roll CoastDelta made
                        CountOnce(ref rk == DeltaKind.Small ? ref statDeltaRolledSmall : ref rk == DeltaKind.Shallow ? ref statDeltaRolledShallow : ref statDeltaRolledCarving);
                    }
                    // A big delta reaches further: keep its bank character inside the region (margin 64 + bank reach + width).
                    double margin = DeltaTraitRules.BankReach(traits) + m.StartSize;
                    if (channels.Count == 0 || !channels.All(c => Inside(c.Start) && InsideBy(c.Start, regionSize, 64 + margin) && InsideBy(c.End, regionSize, 64 + margin))) continue;
                    CountOnce(ref statDeltaRolled, rolledCh); CountOnce(ref statDeltaPlaced, channels.Count);   // kept deltas only
                    int bIdx = 0;
                    // Flight test 16: shallow channels 1..5 blocks deeper, per delta, each channel +-1 around it. Flight test 16b: in
                    // their centre groove only (GrooveBankFor); the plain keeps ShallowDeltaDepth, 1-block water, as before 16.
                    int deltaExtra = 1 + (int)Math.Floor(RiverNet.Hash01(seed, mx, mz, 710) * 5);
                    // Flight test 17: the shallow plain varies 1..3 blocks of water: 0, 1 or 2 blocks below ShallowDeltaDepth
                    // (45/35/20%), per delta for the main stem and per channel around it.
                    int deltaPlain = RiverNet.PlainExtra(RiverNet.Hash01(seed, mx, mz, 740));
                    var pieces = new List<(P2 a, P2 b, float size)>();
                    // 1.1 delta arms: the stem past the apex narrows to about one arm's width (balanced arms instead of the
                    // full river with thin channels beside it). Not beside Rivers Extended, whose estuary owns the mouth.
                    if (!rextActive && stemSize < m.StartSize)
                        foreach (var (j, w0, w1) in RiverNet.NarrowStem(net, h, i, deltaApex, stemSize))
                        {
                            rv.NodeStartSize.SetValue(nodes[j], w0); rv.NodeEndSize.SetValue(nodes[j], w1);
                            net[j].StartSize = w0; net[j].EndSize = w1;
                            CountOnce(ref statDeltaStemNarrowed);
                        }
                    // Flight test 17 (-18280,-18235): one straight node read as a canal cut through the land, so each channel is
                    // a gently meandering path of connected pieces (RiverNet.Meander), unless the curve leaves low ground.
                    // 1.1 delta arms: a curve is kept only where it stays clear of the stem and of every other arm (ArmPaths).
                    var arms = new List<DeltaArm>();
                    int maxPlain = deltaPlain, maxExtra = deltaExtra;
                    var armPaths = RiverNet.ArmPaths(channels, RiverNet.StemLine(net, h, i), m.StartSize, deltaApex, (m.Start - deltaApex).Normalized(),
                        cfg.DeltaArmGap, ci => salt => RiverNet.Hash01(seed, mx, mz, 800 + 10 * ci + salt),
                        pts => model != null && cfg.DeltaMaxRise > 0 && TooHigh(pts, model, o0, cfg.DeltaMaxRise));
                    foreach (var c in channels)
                    {
                        int ci = bIdx;
                        int chExtra = Math.Clamp(deltaExtra + (int)Math.Floor(RiverNet.Hash01(seed, mx, mz, 720 + ci) * 3) - 1, 1, 5);
                        int chPlain = Math.Clamp(deltaPlain + (int)Math.Floor(RiverNet.Hash01(seed, mx, mz, 750 + ci) * 3) - 1, 0, 2);
                        maxPlain = Math.Max(maxPlain, chPlain); maxExtra = Math.Max(maxExtra, chExtra);
                        bool chDry = dryOn && DeltaTraitRules.ChannelDry(traits, RiverNet.Hash01(seed, mx, mz, 700 + bIdx++));
                        var path = armPaths[ci];
                        DryChannels.Info info;
                        if (chDry) info = new DryChannels.Info();   // dry or intermittent delta: an abandoned, gravelled distributary
                        else if (dryOn && (traits.Moisture < DeltaTraits.WetFrom || c.Kind == DeltaKind.Shallow))
                            info = new DryChannels.Info { Cap = ShallowBankCap(loaded, chPlain), Groove = true, GrooveBank = GrooveBankFor(chExtra) };
                        else if (dryOn && cfg.MouthShallowRange > 0 && !double.IsNaN(mouthBankMax))
                        {
                            // The channel's last 24 blocks lie past the coast: fade them out like the river mouth (no trench on the shelf).
                            var toApex = (c.End - c.Start).Normalized();
                            var ce = c.Start + toApex * (24 / 0.6);
                            info = new DryChannels.Info { Cap = mouthBankMax, RelaxUpstream = true, Start = new Vector2d(c.Start.X, c.Start.Z), End = new Vector2d(ce.X, ce.Z) };
                        }
                        else info = null;
                        // Pieces from the sea end (Start = downstream, as Rivers' nodes) up to the fork.
                        // Flight test 18 (-9989,-18836, 5046,-16668, -6939,-4359): every piece was its own AddChannel node, which
                        // Rivers jitters independently and never joins to the next, so the meander came out as a sawtooth of
                        // sharp corners. Now ONE linked chain (as oxbows): straight segments joined parent to child, so Rivers'
                        // connector sampling rounds every joint. A path of only two points (the straight fallback) stays a
                        // single jittered node, as before flight test 17.
                        float spd = chDry ? 0f : c.Speed;
                        int armFirst = nodes.Count;
                        if (path.Count > 2)
                        {
                            var chainPts = new List<P2>(path); chainPts.Reverse();   // sea end first: each node's parent is downstream
                            int before = nodes.Count;
                            rv.AddChain(__instance, chainPts, c.Size, seed, spd);
                            for (int k = before; k < nodes.Count; k++) if (info != null) DryChannels.Register(nodes[k], info);
                        }
                        else
                        {
                            var node = rv.AddChannel(__instance, c.Start, c.End, c.Size, spd, seed);
                            if (info != null) DryChannels.Register(node, info);
                        }
                        for (int k = path.Count - 1; k > 0; k--) pieces.Add((path[k], path[k - 1], c.Size));
                        if (chDry) CountOnce(ref statDeltaDryChannels);
                        arms.Add(new DeltaArm(armFirst, nodes.Count, c.Size, spd, chDry, info != null && info.Groove));
                    }
                    var dk = channels[0].Kind;
                    if (dk == DeltaKind.Shallow && dryOn)
                    {
                        // The river's last stretch becomes shallow and slow too, so the whole mouth is a flat delta plain: the
                        // main stem from the mouth up to the apex stays shallow, then deepens gradually over a rise of 160..320
                        // blocks (per delta) past the apex, with riffles along it (DryChannels Amp / Waves).
                        // Flight test 17: the rise was measured along the MOUTH's straight direction; on a bending river that
                        // distance never reached the end, so up to 16 nodes (kilometres) stayed shallow. Now each main-stem node
                        // gets its own Info along its own direction, offset (T0) by its distance ALONG THE RIVER past the apex.
                        var apex = deltaApex;
                        double rise = 160 + 160 * RiverNet.Hash01(seed, mx, mz, 730);
                        double amp = 0.1 + 0.2 * RiverNet.Hash01(seed, mx, mz, 731), waves = 1 + Math.Floor(RiverNet.Hash01(seed, mx, mz, 732) * 3);
                        double phase = 2 * Math.PI * RiverNet.Hash01(seed, mx, mz, 733);
                        var stem = RiverNet.StemRise(net, h, i, apex, rise);
                        for (int q = 0; q < stem.Count; q++)
                        {
                            var (j, t0) = stem[q];
                            var nd = net[j];
                            var dirJ = nd.UpDir;
                            DryChannels.Register(nodes[j], new DryChannels.Info
                            {
                                Cap = ShallowBankCap(loaded, deltaPlain), RelaxUpstream = true, Groove = true, GrooveBank = GrooveBankFor(deltaExtra),
                                Start = new Vector2d(nd.Start.X, nd.Start.Z), End = new Vector2d(nd.Start.X + dirJ.X * rise / 0.6, nd.Start.Z + dirJ.Z * rise / 0.6),
                                T0 = t0, Amp = amp, Waves = waves, Phase = phase,
                            });
                            if (q == 0) rv.NodeSpeed.SetValue(nodes[j], 0.3f);
                        }
                    }
                    // 1.1.0-dev.11: braids on the delta's own reaches (its wet arms and the stem below the apex), along the
                    // centre lines Rivers carves. Their side channels join the delta's banks (pieces) and the obstacles below.
                    if (cfg.BraidsEnabled && !braidsOff && !deltaBraidsOff)
                    {
                        var stemNodes = new List<int>();
                        for (int j = i, k = 0; j >= 0 && k < 24 && !net[j].IsLake; j = h.MainChild[j], k++) stemNodes.Add(j);
                        AddDeltaBraids(__instance, nodes, net, h, i, arms, stemNodes, !rextActive, deltaApex, dk == DeltaKind.Shallow && dryOn,
                            model, gt, origin, riversMax, loaded, p => Inside(p) && InsideBy(p, regionSize, 64 + margin), pieces, mx, mz);
                    }
                    CountOnce(ref dk == DeltaKind.Small ? ref statDeltaSmall : ref dk == DeltaKind.Shallow ? ref statDeltaShallow : ref statDeltaCarving);
                    // 1.1.0-dev.14: the delta's reach into the sea. The stem's part past the coast (Rivers starts a river out at sea,
                    // up to 2000 blocks out) counts for the delta only up to DeltaMaxSeaReach; past it a sea clamp holds every
                    // channel to a cut ending at sea level, tapering in over SeaTaper blocks before it.
                    double seaReach = cfg.DeltaMaxSeaReach;
                    var cstD = RiverNet.FindCoast(net, h, i, shore, cfg.DeltaShoreDepth);
                    // Diagnostics: how far the old coast test (Rivers' ocean-zone edge) put this delta's coast out past the shoreline.
                    var cstOld = RiverNet.FindCoast(net, h, i, q => gt.OceanAt(o0.X + q.X, o0.Z + q.Z), oceanThreshold);
                    if (cstD != null && cstOld != null) { CountOnce(ref statCoastShiftSum, (long)Math.Round((cstD.Value.Coast - cstOld.Value.Coast).Length)); CountOnce(ref statCoastShiftN); }
                    var seaPath = cstD != null ? RiverNet.SeaPath(net, h, i, cstD.Value.Coast) : new List<P2>();
                    P2 coastPt = seaPath.Count > 0 ? seaPath[0] : m.Start;
                    P2 seaEnd = seaPath.Count > 0 ? RiverNet.PointAlong(seaPath, seaReach) : m.Start;
                    var look = traits.Look;
                    CountOnce(ref statDeltaLooks[(int)look]);
                    {
                        var ap = deltaApex;
                        LogOnce(origin.X + ap.X, origin.Z + ap.Z, "delta-" + dk.ToString().ToLowerInvariant() + "-" + look.ToString().ToLowerInvariant());
                        // Bank character for the chunk pass (world coordinates): every distributary piece and the main stem from the
                        // apex to the mouth.
                        var zone = new DeltaZone { Traits = traits, Salt = (long)(RiverNet.Hash01(seed, mx, mz, 777) * long.MaxValue) };
                        foreach (var pc in pieces) zone.AddSegment(origin.X + pc.a.X, origin.Z + pc.a.Z, origin.X + pc.b.X, origin.Z + pc.b.Z, pc.size);
                        zone.AddSegment(origin.X + ap.X, origin.Z + ap.Z, origin.X + coastPt.X, origin.Z + coastPt.Z, m.StartSize);
                        zone.AddSegment(origin.X + coastPt.X, origin.Z + coastPt.Z, origin.X + seaEnd.X, origin.Z + seaEnd.Z, m.StartSize);
                        DeltaZones.Add(origin.X + ap.X, origin.Z + ap.Z, zone);
                        foreach (var pc in pieces) extras.Add(new LakeShapes.Obstacle(pc.a, pc.b, pc.size, pc.size));
                    }
                    // 1.1.0-dev.12: the delta's depth clamp (DryChannels.DepthClamp), added below to every node near it once all
                    // features are placed: nothing inside the delta carves deeper than its own deepest channel (shallow: the
                    // plain plus the deepest groove; carving: the river's own full depth at the mouth).
                    if (dryOn)
                    {
                        var dc = new DryChannels.DepthClamp { MaxSize = Math.Max(m.StartSize, channels.Max(c => c.Size)) };
                        if (dk == DeltaKind.Shallow) dc.Bank = ShallowBankCap(loaded, maxPlain) + GrooveBankFor(maxExtra);
                        foreach (var pc in pieces) dc.Add(pc.a.X, pc.a.Z, pc.b.X, pc.b.Z, pc.size);
                        dc.Add(deltaApex.X, deltaApex.Z, coastPt.X, coastPt.Z, m.StartSize);
                        dc.Add(coastPt.X, coastPt.Z, seaEnd.X, seaEnd.Z, m.StartSize);
                        deltaClamps.Add((dc, false));
                        // The sea clamp: capsules along the stem from the sea reach outward (their round ends start the cap at the
                        // reach itself). Beside Rivers Extended only on River Features' own nodes: its estuary owns the river's mouth.
                        var off = seaPath.Count > 0 ? RiverNet.PathFrom(seaPath, seaReach + m.StartSize + DryChannels.DepthClamp.Pad) : new List<P2>();
                        if (off.Count >= 2)
                        {
                            if (double.IsNaN(mouthBankMax)) mouthBankMax = MouthBankCap(loaded);
                            var sc = new DryChannels.DepthClamp { Bank = mouthBankMax, Ramp = RiverNet.SeaTaper(seaReach) };
                            for (int k = 0; k + 1 < off.Count; k++) sc.Add(off[k].X, off[k].Z, off[k + 1].X, off[k + 1].Z, m.StartSize);
                            deltaClamps.Add((sc, rextActive));
                            CountOnce(ref statDeltaSeaCapped);
                        }
                    }
                    CountOnce(ref statDeltas);
                    CountOnce(ref statDeltaChannels, channels.Count);
                }

                // Oxbows beside bends (computed on the tree before the delta nodes, which are not part of it). Varied shapes;
                // some are dry (an old channel floor above the water); none beside a dry river.
                var opt = cfg.Oxbow();
                if (!dryOn) opt.DryShare = 0;
                // Stage 2: every rolled oxbow tries several placements (smaller, mirrored, closer) and keeps the first that is
                // inside the region, on ground no steeper than OxbowMaxRelief, OxbowRiverClearance clear of every other river's
                // channel and lake in the region (source lakes: LakeRiverClearance / 2), and clear of this river's deltas and
                // traces; an oxbow is left out only when no placement fits.
                float OxSize(int node) => Math.Max(cfg.TributaryMinSize, net[node].StartSize * cfg.OxbowWidthShare);
                bool AcceptOxbow(List<P2> chain, int node)
                {
                    if (dry[node] || !chain.All(Inside)) return false;
                    float size = OxSize(node);
                    var pieces = new List<LakeShapes.Piece>();
                    for (int k = 0; k + 1 < chain.Count; k++) pieces.Add(new LakeShapes.Piece(chain[k], chain[k + 1], size, size, k - 1));
                    if (extras.Count > 0 && LakeShapes.Clearance(pieces, extras, chain[0], 0) < cfg.OxbowRiverClearance) return false;
                    if (currentRegion != null)
                    {
                        var mid = chain[chain.Count / 2];
                        var others = rv.ObstaclesNear(currentRegion, __instance, null, mid, 400, riversMax).Where(o => !o.Own).ToList();
                        if (others.Count > 0 && LakeShapes.Clearance(pieces, others, chain[0], 0) < cfg.OxbowRiverClearance) return false;
                        if (cfg.VariedSourceLakes)
                        {
                            var lakes = rv.ObstaclesNear(currentRegion, null, null, mid, 400, 0f, lakesOnly: true);
                            if (lakes.Count > 0 && LakeShapes.Clearance(pieces, lakes, chain[0], 0) < cfg.LakeRiverClearance * 0.5) return false;
                        }
                    }
                    if (model != null && cfg.OxbowMaxRelief > 0)
                    {
                        double relief = TerrainRules.OxbowRelief(chain, size, cfg.OxbowBankMargin, net, model, origin);
                        if (double.IsNaN(relief) || relief > cfg.OxbowMaxRelief) return false;
                    }
                    // Audit: OxbowsAt keeps every accepted placement, so register it now; the next oxbow on this river (a
                    // neighbouring bend, a mirrored or closer retry) then keeps clear of it.
                    foreach (var pc in pieces) extras.Add(new LakeShapes.Obstacle(pc.A, pc.B, size, size));
                    return true;
                }
                var oxbows = RiverNet.OxbowsAt(net, h, opt, (i, salt) => RiverNet.Hash01(seed, (long)net[i].Start.X, (long)net[i].Start.Z, 200 + salt),
                    AcceptOxbow, out int oxRejected);
                CountOnce(ref statOxbowsNoSpot, oxRejected);
                foreach (var ox in oxbows)
                {
                    var chain = ox.Points;
                    float size = OxSize(ox.Node);
                    if (ox.Attempt > 0) CountOnce(ref statOxbowsMoved);   // already in extras (AcceptOxbow)
                    int before = nodes.Count;
                    int added = rv.AddChain(__instance, chain, size, seed);
                    if (added <= 0) continue;
                    CountOnce(ref statOxbows);
                    LogOnce(origin.X + chain[chain.Count / 2].X, origin.Z + chain[chain.Count / 2].Z, ox.Dry ? "oxbow-dry" : "oxbow");
                    if (!ox.Dry) continue;
                    for (int k = before; k < nodes.Count; k++) DryChannels.Register(nodes[k], new DryChannels.Info());
                    CountOnce(ref statDryOxbows);
                }

                // Stage 2: traces of the past (dry side channels, backwaters, floodplain pockets), climate-leaned, each clear of
                // the river tree, of this river's deltas and oxbows, of every other river and lake of the region, on flat ground.
                if (cfg.TraceChance > 0)
                {
                    var climateSrc = gt?.AsClimateSource();
                    var o2 = origin;
                    var traces = Traces.Plan(net, h, cfg.Traces(),
                        i => { if (double.IsNaN(o2.X)) return ClimateSample.Unknown; var c = (net[i].Start + net[i].End) * 0.5; return ClimateSources.At(climateSrc, o2.X + c.X, o2.Z + c.Z); },
                        (i, salt) => RiverNet.Hash01(seed, (long)net[i].Start.X, (long)net[i].Start.Z, 900 + salt), extras,
                        t =>
                        {
                            if (dry[t.Node] || !t.Points.All(Inside)) return false;
                            if (t.Kind == TraceKind.Channel && !dryOn) return false;
                            var pieces = Traces.AsPieces(t);
                            if (currentRegion != null)
                            {
                                var others = rv.ObstaclesNear(currentRegion, __instance, null, t.Points[t.Points.Count / 2], 300, riversMax).Where(o => !o.Own).ToList();
                                if (others.Count > 0 && LakeShapes.Clearance(pieces, others, t.Points[0], 0) < cfg.TraceClearance) return false;
                            }
                            if (model != null && cfg.OxbowMaxRelief > 0)
                            {
                                double relief = TerrainRules.OxbowRelief(t.Points, t.Size, cfg.OxbowBankMargin, net, model, origin);
                                if (double.IsNaN(relief) || relief > cfg.OxbowMaxRelief) return false;
                            }
                            return true;
                        });
                    foreach (var t in traces)
                    {
                        int before = nodes.Count;
                        if (rv.AddChain(__instance, t.Points, t.Size, seed) <= 0) continue;
                        if (t.Kind == TraceKind.Channel)
                            for (int k = before; k < nodes.Count; k++) DryChannels.Register(nodes[k], new DryChannels.Info());
                        CountOnce(ref t.Kind == TraceKind.Channel ? ref statTraceChannel : ref t.Kind == TraceKind.Backwater ? ref statTraceBackwater : ref statTracePocket);
                        var mid = t.Points[t.Points.Count / 2];
                        if (!double.IsNaN(origin.X)) LogOnce(origin.X + mid.X, origin.Z + mid.Z, "trace-" + t.Kind.ToString().ToLowerInvariant());
                    }
                }

                // 1.1: braided main-stem reaches (BraidsEnabled and BraidMainStem, both off by default; paused). Added after every other feature, so nothing above changes;
                // the reach keeps clear of the deltas, oxbows and traces just added.
                if (cfg.BraidsEnabled && cfg.BraidMainStem && !braidsOff && (model == null || double.IsNaN(origin.X))) CountOnce(ref statBraidNoTerrain);
                if (cfg.BraidsEnabled && cfg.BraidMainStem && !braidsOff && model != null && !double.IsNaN(origin.X))
                    AddBraids(__instance, nodes, net, h, dry, firstAdded, model, origin, riversMax, loaded, Inside);

                // 1.1: alluvial fans (FansEnabled, off by default): dry distributaries from a slope-break apex, clear of every
                // feature above; rapids (below) keep clear of them in turn.
                if (cfg.FansEnabled && !fansOff && (model == null || double.IsNaN(origin.X))) CountOnce(ref statFanNoTerrain);
                if (cfg.FansEnabled && !fansOff && model != null && !double.IsNaN(origin.X))
                    AddFans(__instance, nodes, net, h, dry, firstAdded, model, origin, riversMax, Inside);

                // 1.1: rapids (RapidsEnabled, off by default): no nodes are added; a shallow stony band on steep-banked nodes,
                // clear of every feature above (braids included).
                if (cfg.RapidsEnabled && !rapidsOff && model != null && !double.IsNaN(origin.X))
                    AddRapids(nodes, net, h, dry, firstAdded, model, origin, loaded);

                // 1.1: sandy and rocky river character (RiverCharacterEnabled, off by default): no nodes are added and nothing
                // is carved; every wet node of the river tree gets a rockiness for the chunk pass (CharacterZones).
                if (cfg.RiverCharacterEnabled && !characterOff && (model == null || double.IsNaN(origin.X))) CountOnce(ref statCharNoTerrain);
                if (cfg.RiverCharacterEnabled && !characterOff && model != null && !double.IsNaN(origin.X))
                    AddCharacter(nodes, net, h, dry, model, origin, riversMax);

                // Every node this postfix added (delta channels, oxbows, traces) is marked as River Features' own, so Rivers
                // Extended's estuary extension does not take these unparented chains for river mouths (RextMouthPrefix).
                for (int k = firstAdded; k < nodes.Count; k++) MarkOwn(nodes[k]);

                // 1.1.0-dev.12: delta depth clamps on every node of this river that comes near a delta (tributaries, trace
                // pockets and backwaters, the stem, the arms themselves), so no node carves a pit into the delta.
                if (deltaClamps.Count > 0)
                {
                    var all = rv.Read(nodes);
                    for (int k = 0; k < all.Count && k < nodes.Count; k++)
                    {
                        var n = all[k];
                        double w = Math.Max(n.StartSize, n.EndSize);
                        bool any = false;
                        foreach (var (dc, ownOnly) in deltaClamps)
                            if ((!ownOnly || k >= firstAdded) && dc.Near(n.Start.X, n.Start.Z, n.End.X, n.End.Z, w)) { DryChannels.AddClamp(nodes[k], dc); any = true; }
                        if (any) CountOnce(ref statDeltaClamped);
                    }
                }
                // Flight test 16: every channel of this river (with its deltas, oxbows and traces) into the world river index,
                // which lakes from lakes.json keep their distance from.
                if (!double.IsNaN(origin.X))
                    foreach (var n in rv.Read(nodes))
                        IndexOnce(origin.X + n.Start.X, origin.Z + n.Start.Z, origin.X + n.End.X, origin.Z + n.End.Z, Math.Max(n.StartSize, n.EndSize));
            }
            catch (Exception e) { Fail(e); }
        }

        static long statFans, statFanChannels, statFanOutside, statFanNoTerrain;
        static readonly FanStats fanStats = new FanStats();
        static volatile bool fansOff;

        /// <summary>
        /// 1.1: alluvial fans on this river (Fans.Plan). The slope break is read on the landform away from Rivers' flattened
        /// valley (TerrainModel.At with edgeDistance = MaxValleyWidth) along the node's carved path (RiversAdapter.Polyline).
        /// Distributaries are dry channels (DryChannels' dry cap: floor above the sea, never water), so they cannot carry the
        /// stream's water anywhere or put anything into its wet channel; the chunk pass lays the gravel and sand cone
        /// (FanZones / FanSurface). Isolated: a failure switches only fans off for the session.
        /// </summary>
        static void AddFans(object river, IList nodes, List<NetNode> net, Hierarchy h, bool[] dry, int firstAdded, TerrainModel model,
            P2 origin, float riversMax, System.Func<P2, bool> inside)
        {
            try
            {
                if (!dryOn) return;
                var all = rv.Read(nodes);
                var keep = new List<P2>();
                var added = new List<LakeShapes.Obstacle>();
                for (int k = firstAdded; k < all.Count; k++)
                {
                    keep.Add(all[k].Start); keep.Add(all[k].End);
                    added.Add(new LakeShapes.Obstacle(all[k].Start, all[k].End, all[k].StartSize, all[k].EndSize));
                }
                var o = cfg.Fans();
                var run = new FanStats();
                double Clear(List<P2> pts, float size, P2 apex)
                {
                    var pieces = new List<LakeShapes.Piece>();
                    for (int k = 0; k + 1 < pts.Count; k++) pieces.Add(new LakeShapes.Piece(pts[k], pts[k + 1], size, size, k - 1));
                    double best = double.PositiveInfinity;
                    if (added.Count > 0) best = Math.Min(best, LakeShapes.Clearance(pieces, added, pts[0], 0));
                    if (currentRegion != null)
                    {
                        var mid = pts[pts.Count / 2];
                        // Every channel of the region, this river's own too; only its own channel at the apex is exempt.
                        var obs = rv.ObstaclesNear(currentRegion, river, null, mid, 600, riversMax);
                        if (obs.Count > 0) best = Math.Min(best, LakeShapes.Clearance(pieces, obs, apex, riversMax + 16));
                    }
                    return best;
                }
                double Ground(P2 p) => model.At(origin.X + p.X, origin.Z + p.Z, model.MaxValleyWidth, out _, out double hi) ? hi : double.NaN;
                var fans = Fans.Plan(net, h, dry, o, i => i < nodes.Count ? rv.Polyline(nodes[i]) : null, Ground, keep, Clear,
                    (i, salt) => RiverNet.Hash01(seed, (long)net[i].Start.X, (long)net[i].Start.Z, 1500 + salt), run);
                if (!repeatBuild) fanStats.Add(run);
                foreach (var f in fans)
                {
                    if (!f.Channels.All(ch => ch.All(inside))) { CountOnce(ref statFanOutside); continue; }
                    float speed = 1f;
                    try { speed = Convert.ToSingle(rv.NodeSpeed.GetValue(nodes[f.Node])); } catch (Exception) { }
                    foreach (var ch in f.Channels)
                    {
                        int before = nodes.Count;
                        rv.AddChain(river, ch, f.Size, seed, speed);
                        for (int k = before; k < nodes.Count; k++) DryChannels.Register(nodes[k], new DryChannels.Info());
                    }
                    CountOnce(ref statFans); CountOnce(ref statFanChannels, f.Channels.Count);
                    LogOnce(origin.X + f.Apex.X, origin.Z + f.Apex.Z, "fan");
                    FanZones.Add(new FanZone(origin.X + f.Apex.X, origin.Z + f.Apex.Z, f.Flow.X, f.Flow.Z, f.Radius, f.Spread + 10));
                }
            }
            catch (Exception e)
            {
                fansOff = true;
                sapi?.Logger.Warning("[RiverFeatures] {0}", "alluvial fans failed and are off for the rest of the session (everything else keeps working): " + e);
            }
        }

        /// <summary>One delta arm as added to the river: its nodes [First, End) in river.nodes, sea end first.</summary>
        readonly record struct DeltaArm(int First, int End, float Size, float Speed, bool Dry, bool Shallow);

        static long statDeltaBraids, statDeltaBraidChannels;
        static readonly DeltaBraidStats deltaBraidStats = new DeltaBraidStats();
        static volatile bool deltaBraidsOff;

        /// <summary>The carved centre line of consecutive nodes (RiversAdapter.Polyline of each, joined; shared joints once).</summary>
        static List<P2> CarvedLine(IList nodes, IEnumerable<int> idx)
        {
            var line = new List<P2>();
            foreach (int k in idx)
                foreach (var p in rv.Polyline(nodes[k]))
                    if (line.Count == 0 || (p - line[^1]).Length > 1e-6) line.Add(p);
            return line;
        }

        /// <summary>
        /// 1.1.0-dev.11: braids on one delta's own reaches (Braids.PlanOnDeltaLine): every wet arm, then the main stem between
        /// the coast and the apex (not beside Rivers Extended, whose estuary owns the mouth), each along the centre line
        /// Rivers carves for it (RiversAdapter.Polyline). Side channels are linked chains from the reach's sea end up to its
        /// upstream end, both on the carved line, with the reach's flow speed. Rivers keeps every channel's water at sea level
        /// - 1, so only bed depth varies: with the dry-channel hook a side channel's bed is capped 1 block below the water on
        /// shallow reaches (the shallow plain's own 1 block) and 1 or 2 elsewhere (Rapids.BedCap, the bed cap without the old
        /// off-by-one), so every side channel holds water and stays connected to its reach at both ends. Bars between the
        /// channels are laid by the chunk pass (BraidZones / BraidSurface); the side channels also join the delta's banks
        /// (<paramref name="pieces"/>). Isolated: a failure switches only delta braids off for the session.
        /// </summary>
        static void AddDeltaBraids(object river, IList nodes, List<NetNode> net, Hierarchy h, int mouth, List<DeltaArm> arms, List<int> stemNodes,
            bool stemOk, P2 apex, bool shallowStem, TerrainModel model, GameTerrain gt, P2 origin, float riversMax, object loaded,
            System.Func<P2, bool> inside, List<(P2 a, P2 b, float size)> pieces, long mx, long mz)
        {
            try
            {
                var o = cfg.DeltaBraids();
                if (o.MaxPerDelta <= 0 || model == null) return;   // no terrain estimate: the flat-delta check cannot run
                var o0 = origin;
                var shoreB = ShoreDepth(gt, model, o0);
                bool OnLand(P2 q) => shoreB(q) < cfg.DeltaShoreDepth;
                bool GroundOk(List<P2> pts) => Braids.Dense(pts, 8).All(OnLand)
                    && !(model != null && cfg.DeltaMaxRise > 0 && TooHigh(pts, model, o0, cfg.DeltaMaxRise));
                double Clear(List<P2> pts, float size)
                {
                    if (currentRegion == null) return double.PositiveInfinity;
                    var pc = new List<LakeShapes.Piece>();
                    for (int k = 0; k + 1 < pts.Count; k++) pc.Add(new LakeShapes.Piece(pts[k], pts[k + 1], size, size, k - 1));
                    var mid = pts[pts.Count / 2];
                    double best = double.PositiveInfinity;
                    var others = rv.ObstaclesNear(currentRegion, river, null, mid, 600, riversMax).Where(x => !x.Own).ToList();
                    if (others.Count > 0) best = Math.Min(best, LakeShapes.Clearance(pc, others, pts[0], 0));
                    var lakes = rv.ObstaclesNear(currentRegion, null, null, mid, 600, 0f, lakesOnly: true);
                    if (lakes.Count > 0) best = Math.Min(best, LakeShapes.Clearance(pc, lakes, pts[0], 0));
                    return best;
                }

                // The delta's reaches, each with its carved line (sea end first).
                var reaches = new List<(List<P2> line, float size, float speed, bool shallow, double seaKeep, int arm)>();
                for (int a = 0; a < arms.Count; a++)
                {
                    var arm = arms[a];
                    if (arm.End <= arm.First) continue;
                    var line = CarvedLine(nodes, Enumerable.Range(arm.First, arm.End - arm.First));
                    if (arm.Dry) { if (!repeatBuild) deltaBraidStats.Add(DeltaBraidStats.Reason.Dry); continue; }
                    reaches.Add((line, arm.Size, arm.Speed, arm.Shallow, o.SeaKeep, a));
                }
                var stemUsed = new HashSet<int>();
                if (stemOk && stemNodes.Count > 0)
                {
                    var full = CarvedLine(nodes, stemNodes);
                    var arc = Braids.ArcOf(full);
                    // Cut at the apex.
                    double apexArc = 0, bestD = double.MaxValue;
                    for (int k = 0; k + 1 < full.Count; k++)
                    {
                        double d = RiverNet.DistToSegment(apex, full[k], full[k + 1]);
                        if (d < bestD) { bestD = d; apexArc = arc[k] + Math.Min((apex - full[k]).Length, arc[k + 1] - arc[k]); }
                    }
                    var line = new List<P2>();
                    for (int k = 0; k < full.Count && arc[k] < apexArc; k++) line.Add(full[k]);
                    line.Add(apex);
                    // The stem keeps clear of its coast and its mouth fade (river mouths fade out past the coast).
                    var cst = RiverNet.FindCoast(net, h, mouth, ShoreDepth(gt, model, o0), cfg.DeltaShoreDepth);
                    double coastArc = double.NaN;
                    if (cst != null)
                    {
                        bestD = double.MaxValue;
                        for (int k = 0; k + 1 < line.Count; k++)
                        {
                            double d = RiverNet.DistToSegment(cst.Value.Coast, line[k], line[k + 1]);
                            if (d < bestD) { bestD = d; coastArc = arc[k] + Math.Min((cst.Value.Coast - line[k]).Length, arc[k + 1] - arc[k]); }
                        }
                    }
                    double acc = 0; float size = float.MaxValue;
                    foreach (int j in stemNodes)
                    {
                        if (acc >= apexArc) break;
                        stemUsed.Add(j);
                        size = Math.Min(size, net[j].StartSize);
                        acc += net[j].Length;
                    }
                    float speed = 1f;
                    try { speed = Convert.ToSingle(rv.NodeSpeed.GetValue(nodes[mouth])); } catch (Exception) { }
                    if (!double.IsNaN(coastArc) && line.Count >= 2 && size < float.MaxValue)
                        reaches.Add((line, size, speed, shallowStem, coastArc + 0.67 * Math.Max(8, cfg.MouthFadeBlocks) + 16, -1));
                }
                if (reaches.Count == 0) return;

                // Every other channel near the delta, as carved: the river tree (not the stem stretch a stem braid sits on),
                // the arms, and side channels placed before.
                double reachR = 0;
                foreach (var r in reaches) reachR = Math.Max(reachR, Braids.ArcOf(r.line)[^1]);
                reachR += 400;
                var tree = new List<(P2 a, P2 b, float size, int node)>();
                for (int j = 0; j < net.Count && j < nodes.Count; j++)
                {
                    if (RiverNet.DistToSegment(apex, net[j].Start, net[j].End) > reachR) continue;
                    var pl = rv.Polyline(nodes[j]);
                    float s = Math.Max(net[j].StartSize, net[j].EndSize);
                    for (int k = 0; k + 1 < pl.Count; k++) tree.Add((pl[k], pl[k + 1], s, j));
                }
                var armPieces = new List<(P2 a, P2 b, float size, int arm)>();
                foreach (var r in reaches) if (r.arm >= 0) for (int k = 0; k + 1 < r.line.Count; k++) armPieces.Add((r.line[k], r.line[k + 1], r.size, r.arm));
                for (int a = 0; a < arms.Count; a++)
                    if (arms[a].Dry && arms[a].End > arms[a].First)
                    {
                        var dl = CarvedLine(nodes, Enumerable.Range(arms[a].First, arms[a].End - arms[a].First));
                        for (int k = 0; k + 1 < dl.Count; k++) armPieces.Add((dl[k], dl[k + 1], arms[a].Size, a));
                    }
                var placed = new List<(P2 a, P2 b, float size)>();

                int count = 0;
                for (int ri = 0; ri < reaches.Count; ri++)
                {
                    var r = reaches[ri];
                    if (count >= o.MaxPerDelta) { if (!repeatBuild) deltaBraidStats.Add(DeltaBraidStats.Reason.Limit); continue; }
                    var others = new List<(P2 a, P2 b, float size)>(placed);
                    foreach (var t in tree) if (r.arm >= 0 || !stemUsed.Contains(t.node)) others.Add((t.a, t.b, t.size));
                    foreach (var ap in armPieces) if (ap.arm != r.arm) others.Add((ap.a, ap.b, ap.size));
                    int salt0 = 1800 + 50 * (r.arm >= 0 ? r.arm : 9);
                    var b = Braids.PlanOnDeltaLine(r.line, r.size, r.seaKeep, o.ApexKeep, o, others, GroundOk, Clear,
                        salt => RiverNet.Hash01(seed, mx, mz, salt0 + salt), out var reason,
                        (pts, edge) => TerrainRules.SlopeAlong(pts, model, o0, edge, out double max, out _) ? max : double.NaN);
                    if (b != null && !b.Channels.All(ch => ch.All(inside))) { b = null; reason = DeltaBraidStats.Reason.Outside; }
                    if (!repeatBuild) deltaBraidStats.Add(reason);
                    if (b == null) continue;
                    count++;
                    int depth = r.shallow ? 1 : RiverNet.Hash01(seed, mx, mz, salt0 + 49) < 0.5 ? 1 : 2;
                    var info = dryOn ? new DryChannels.Info { Cap = BedBankCap(loaded, depth) } : null;
                    foreach (var ch in b.Channels)
                    {
                        int before = nodes.Count;
                        rv.AddChain(river, ch, b.SubSize, seed, r.speed);
                        if (info != null) for (int k = before; k < nodes.Count; k++) DryChannels.Register(nodes[k], info);
                        for (int k = 0; k + 1 < ch.Count; k++) { pieces.Add((ch[k], ch[k + 1], b.SubSize)); placed.Add((ch[k], ch[k + 1], b.SubSize)); }
                    }
                    CountOnce(ref statDeltaBraids); CountOnce(ref statDeltaBraidChannels, b.Channels.Count);
                    LogOnce(origin.X + b.Mid.X, origin.Z + b.Mid.Z, "braid");
                    var zone = new BraidZone();
                    List<(double, double)> World(List<P2> pts) => pts.Select(p => (o0.X + p.X, o0.Z + p.Z)).ToList();
                    zone.AddChannel(World(b.Reach), b.StemSize);
                    foreach (var ch in b.Channels) zone.AddChannel(World(ch), b.SubSize);
                    BraidZones.Add(origin.X + b.Mid.X, origin.Z + b.Mid.Z, zone);
                }
            }
            catch (Exception e)
            {
                deltaBraidsOff = true;
                sapi?.Logger.Warning("[RiverFeatures] {0}", "delta braids failed and are off for the rest of the session (everything else keeps working): " + e);
            }
        }

        static long statBraids, statBraidChannels, statBraidNoTerrain, statBraidOutside;
        static volatile bool braidsOff;
        /// <summary>Why braids were not placed this session (Braids.Plan diagnostics), merged per river under its own lock.</summary>
        static BraidStats braidStats = new BraidStats();
        static readonly object braidStatsLock = new object();

        /// <summary>
        /// 1.1: braided reaches on this river (Braids.Plan). Each sub-channel is one linked chain (as oxbows and delta
        /// channels), from the reach's downstream end up to its upstream end, both on the stem, with the stem's flow speed; with
        /// the dry-channel hook its bed is capped 1 or 2 blocks below the water (per braid), the same cap mechanism as shallow
        /// delta channels. Isolated: a failure here switches only braids off for the session.
        /// </summary>
        static void AddBraids(object river, IList nodes, List<NetNode> net, Hierarchy h, bool[] dry, int firstAdded, TerrainModel model,
            P2 origin, float riversMax, object loaded, System.Func<P2, bool> inside)
        {
            try
            {
                // Features this postfix already added (delta channels, oxbows, traces): their ends are keep-clear points and
                // their channels obstacles.
                var all = rv.Read(nodes);
                var keep = new List<P2>();
                var added = new List<LakeShapes.Obstacle>();
                for (int k = firstAdded; k < all.Count; k++)
                {
                    keep.Add(all[k].Start); keep.Add(all[k].End);
                    added.Add(new LakeShapes.Obstacle(all[k].Start, all[k].End, all[k].StartSize, all[k].EndSize));
                }
                var o = cfg.Braids();
                var runStats = new BraidStats();
                long rx = (long)net[0].Start.X, rz = (long)net[0].Start.Z;
                double Clear(List<P2> pts, float size)
                {
                    var pieces = new List<LakeShapes.Piece>();
                    for (int k = 0; k + 1 < pts.Count; k++) pieces.Add(new LakeShapes.Piece(pts[k], pts[k + 1], size, size, k - 1));
                    double best = double.PositiveInfinity;
                    if (added.Count > 0) best = Math.Min(best, LakeShapes.Clearance(pieces, added, pts[0], 0));
                    if (currentRegion != null)
                    {
                        var mid = pts[pts.Count / 2];
                        var others = rv.ObstaclesNear(currentRegion, river, null, mid, 600, riversMax).Where(x => !x.Own).ToList();
                        if (others.Count > 0) best = Math.Min(best, LakeShapes.Clearance(pieces, others, pts[0], 0));
                        var lakes = rv.ObstaclesNear(currentRegion, null, null, mid, 600, 0f, lakesOnly: true);
                        if (lakes.Count > 0) best = Math.Min(best, LakeShapes.Clearance(pieces, lakes, pts[0], 0));
                    }
                    return best;
                }
                var braids = Braids.Plan(net, h, riversMax, o,
                    (pts, edge) => TerrainRules.SlopeAlong(pts, model, origin, edge, out double max, out _) ? max : double.NaN,
                    Clear, keep, dry, salt => RiverNet.Hash01(seed, rx, rz, 1000 + salt), runStats);
                if (!repeatBuild) lock (braidStatsLock) braidStats.Merge(runStats);
                foreach (var b in braids)
                {
                    if (!b.Channels.All(ch => ch.All(inside))) { CountOnce(ref statBraidOutside); continue; }
                    int depth = RiverNet.Hash01(seed, rx, rz, 1090) < 0.5 ? 1 : 2;
                    var info = dryOn ? new DryChannels.Info { Cap = BedBankCap(loaded, depth) } : null;
                    float speed = 1f;
                    try { speed = Convert.ToSingle(rv.NodeSpeed.GetValue(nodes[b.Nodes[0]])); } catch (Exception) { }
                    foreach (var ch in b.Channels)
                    {
                        int before = nodes.Count;
                        rv.AddChain(river, ch, b.SubSize, seed, speed);
                        if (info != null) for (int k = before; k < nodes.Count; k++) DryChannels.Register(nodes[k], info);
                    }
                    CountOnce(ref statBraids); CountOnce(ref statBraidChannels, b.Channels.Count);
                    LogOnce(origin.X + b.Mid.X, origin.Z + b.Mid.Z, "braid");
                    // Gravel bars for the chunk pass (world coordinates): the stem reach and every side channel. Registered on
                    // every build of the region (a rebuilt region replaces its zone), as deltas are.
                    var zone = new BraidZone();
                    var o0 = origin;
                    List<(double, double)> World(List<P2> pts) => pts.Select(p => (o0.X + p.X, o0.Z + p.Z)).ToList();
                    zone.AddChannel(World(b.Reach), b.StemSize);
                    foreach (var ch in b.Channels) zone.AddChannel(World(ch), b.SubSize);
                    BraidZones.Add(origin.X + b.Mid.X, origin.Z + b.Mid.Z, zone);
                }
            }
            catch (Exception e)
            {
                braidsOff = true;
                sapi?.Logger.Warning("[RiverFeatures] {0}", "braided reaches failed and are off for the rest of the session (everything else keeps working): " + e);
            }
        }

        static long statRapids;
        static volatile bool rapidsOff;

        /// <summary>
        /// 1.1: rapids on this river (Rapids.Plan). Rivers' water is always at sea level, so a rapid is a band where the bed
        /// rises to BedDepth blocks under the water: the node's bank factor is capped with a band profile (DryChannels, the
        /// same hook as dry and shallow channels) that ramps back at most one block per block, and the chunk pass lays cobbles
        /// and boulders there (RapidZones / RapidSurface). Nodes that already have a depth cap (dry rivers, delta stems, mouth
        /// fades) are left alone. Isolated: a failure switches only rapids off for the session.
        /// </summary>
        static void AddRapids(IList nodes, List<NetNode> net, Hierarchy h, bool[] dry, int firstAdded, TerrainModel model, P2 origin, object loaded)
        {
            try
            {
                var all = rv.Read(nodes);
                var keep = new List<P2>();
                for (int k = firstAdded; k < all.Count; k++) { keep.Add(all[k].Start); keep.Add(all[k].End); }
                var o = cfg.Rapids();
                double SlopeOf(int i)
                {
                    var n = net[i];
                    var line = new List<P2> { n.Start, n.End };
                    double off = Math.Max(n.StartSize, n.EndSize) + o.BankMargin, worst = double.NaN;
                    foreach (int side in new[] { 1, -1 })
                    {
                        if (!TerrainRules.SlopeAlong(Braids.Offset(line, side * off), model, origin, o.BankMargin, out double max, out _)) return double.NaN;
                        worst = double.IsNaN(worst) ? max : Math.Max(worst, max);
                    }
                    return worst;
                }
                var rapids = Rapids.Plan(net, h, o, SlopeOf, keep,
                    i => (i < dry.Length && dry[i]) || i >= nodes.Count || DryChannels.Has(nodes[i]),
                    (i, salt) => RiverNet.Hash01(seed, (long)net[i].Start.X, (long)net[i].Start.Z, 1200 + salt));
                int above = Math.Max(1, sapi.WorldManager.MapSizeY - Vintagestory.ServerMods.TerraGenConfig.seaLevel);
                foreach (var r in rapids)
                {
                    var n = net[r.Node];
                    // Channel first: the rapid follows the centre line Rivers carves (its jittered segments), the same path
                    // for the bed (Layer B) and the rocks (Layer C).
                    var path = new RapidPath(rv.Polyline(nodes[r.Node]));
                    double aAlong = r.BandFrom - r.RampIn, bandFrom = r.BandFrom, bandTo = r.BandTo, total = r.RampIn + (r.BandTo - r.BandFrom) + r.RampOut;
                    if (dryOn)
                        DryChannels.Register(nodes[r.Node], new DryChannels.Info
                        {
                            Band = true, Cap = Rapids.BedCap(HeightBoost(loaded), above, o.BedDepth),
                            Corridor = r.Corridor, CorridorFrom = aAlong, BankPerBlock = 1.0 / above, Path = path,
                            Start = new Vector2d(n.Start.X, n.Start.Z), End = new Vector2d(n.End.X, n.End.Z),
                            BandFrom = bandFrom, BandTo = bandTo,
                            RateIn = Rapids.RisePerBlock(r.RampIn, above), RateOut = Rapids.RisePerBlock(r.RampOut, above),
                        });
                    var a = path.PointAtAlong(aAlong) + origin; var b = path.PointAtAlong(aAlong + total) + origin;
                    var mid = path.PointAtAlong((bandFrom + bandTo) * 0.5) + origin;
                    RapidZones.Add(mid.X, mid.Z, new RapidZone(a.X, a.Z, b.X, b.Z, bandFrom - aAlong, bandTo - aAlong, r.Size, r.Corridor,
                        path.Offset(origin), aAlong, total));
                    CountOnce(ref statRapids);
                    LogOnce(mid.X, mid.Z, "rapids");
                }
            }
            catch (Exception e)
            {
                rapidsOff = true;
                sapi?.Logger.Warning("[RiverFeatures] {0}", "rapids failed and are off for the rest of the session (everything else keeps working): " + e);
            }
        }

        static long statCharSandy, statCharMixed, statCharRocky, statCharNoTerrain;
        static volatile bool characterOff;

        /// <summary>
        /// 1.1: river character of this river's nodes (RiverCharacter, Layer A). For every node of the river tree (not lakes,
        /// not River Features' own channels; dry nodes take part in the smoothing but get no zone): the mean ground slope
        /// along both banks and the ground height above the sea beside the valley, both on the terrain estimate along the
        /// node's carved centre line (RiversAdapter.Polyline), with its size, its distance from the sources and a per-node
        /// hash, give a rockiness 0..1; the ends are averaged with the neighbouring nodes (RiverCharacter.Joints). The chunk
        /// pass lays the surface (CharacterZones / RiverCharacterSurface). Registered on every build of the region (a rebuilt
        /// region replaces its zones), as rapids are. Isolated: a failure switches only river character off for the session.
        /// </summary>
        static void AddCharacter(IList nodes, List<NetNode> net, Hierarchy h, bool[] dry, TerrainModel model, P2 origin, float riversMax)
        {
            try
            {
                int n = Math.Min(net.Count, nodes.Count);
                var value = new double[net.Count];
                var lines = new List<P2>[net.Count];
                for (int i = 0; i < net.Count; i++)
                {
                    value[i] = double.NaN;
                    if (i >= n || net[i].IsLake) continue;
                    var nd = net[i];
                    var line = rv.Polyline(nodes[i]);
                    lines[i] = line;
                    double half = Math.Max(nd.StartSize, nd.EndSize);
                    double off = half + 8, slope = double.NaN;
                    // Mean ground slope along both banks (the steeper side counts).
                    foreach (int side in new[] { 1, -1 })
                        if (TerrainRules.SlopeAlong(Braids.Offset(line, side * off), model, origin, 8, out _, out double mean, 16))
                            slope = double.IsNaN(slope) ? mean : Math.Max(slope, mean);
                    // Valley relief: ground above the sea 32 blocks out from the channel edge, at a few points along the node.
                    double rel = 0; int cnt = 0;
                    for (int k = 0; k < line.Count; k++)
                    {
                        if (!model.At(origin.X + line[k].X, origin.Z + line[k].Z, 32, out _, out double hi)) continue;
                        rel += hi - model.SeaLevel; cnt++;
                    }
                    double relief = cnt > 0 ? rel / cnt : double.NaN;
                    double hash = RiverNet.Hash01(seed, (long)nd.Start.X, (long)nd.Start.Z, 1700);
                    value[i] = RiverCharacter.Rockiness(slope, relief, half / Math.Max(1f, riversMax), RiverCharacter.Headwater(h, i), hash, cfg.RiverCharacterRockyBias);
                }
                var ends = RiverCharacter.Joints(net, h, value);
                for (int i = 0; i < n; i++)
                {
                    if (double.IsNaN(value[i]) || lines[i] == null || (i < dry.Length && dry[i])) continue;
                    var nd = net[i];
                    var world = new List<P2>(lines[i].Count);
                    foreach (var p in lines[i]) world.Add(p + origin);
                    CharacterZones.Add(new CharacterZone(world, nd.StartSize, nd.EndSize, ends[i].start, ends[i].end,
                        RiverCharacter.BankWidth(cfg.RiverCharacterBankWidth, 1, 0) + RiverCharacterSurface.ZoneSlack));
                    var kind = RiverCharacter.Classify(value[i]);
                    CountOnce(ref kind == RiverCharacterKind.Sandy ? ref statCharSandy : ref kind == RiverCharacterKind.Rocky ? ref statCharRocky : ref statCharMixed);
                    if (!repeatBuild)
                    {
                        var mid = world[world.Count / 2];
                        FeatureLog.AddOncePerCell(mid.X, mid.Z, "river-" + kind.ToString().ToLowerInvariant(), 512);
                    }
                }
            }
            catch (Exception e)
            {
                characterOff = true;
                sapi?.Logger.Warning("[RiverFeatures] {0}", "river character failed and is off for the rest of the session (everything else keeps working): " + e);
            }
        }

        /// <summary>Whether the chunk pass lays sandy and rocky river beds and banks (RiverCharacterSurface; 1.1, RiverCharacterEnabled).</summary>
        public static bool CharacterSurfaceOn => !disabled && cfg != null && cfg.Enabled && cfg.RiverCharacterEnabled && rv != null;

        /// <summary>RiverCharacterBankWidth of the loaded config (3 when none).</summary>
        public static double CharacterBankWidth => cfg?.RiverCharacterBankWidth ?? 3;

        /// <summary>Rivers' heightBoost (8 when it cannot be read).</summary>
        static int HeightBoost(object riversConfig)
        {
            int boost = 8;
            try { var f = riversConfig?.GetType().GetField("heightBoost"); if (f != null) boost = Convert.ToInt32(f.GetValue(riversConfig)); } catch (Exception) { }
            return boost;
        }

        /// <summary>
        /// Bank-factor cap that leaves <paramref name="waterDepth"/> blocks of water over a braid side channel's bed
        /// (Rapids.BedCap: bed top at sea - 1 - depth). Before 1.1.0-dev.2 this was (heightBoost + depth) / aboveSea, which put
        /// the bed top one block too high: 1-deep side channels had no water and 2-deep ones only one block.
        /// </summary>
        static double BedBankCap(object riversConfig, int waterDepth)
        {
            int above = Math.Max(1, sapi.WorldManager.MapSizeY - Vintagestory.ServerMods.TerraGenConfig.seaLevel);
            return Rapids.BedCap(HeightBoost(riversConfig), above, waterDepth);
        }

        static string BraidReport() { lock (braidStatsLock) return braidStats.ToString(); }

        static bool InsideBy(P2 p, int regionSize, double margin) => p.X > margin && p.Z > margin && p.X < regionSize - margin && p.Z < regionSize - margin;

        static long statDeltaRolledSmall, statDeltaRolledCarving, statDeltaRolledShallow, statDeltaNarrowArms, statDeltaClamped, statDeltaSeaCapped, statCoastShiftSum, statCoastShiftN;
        static long statDeltaRolled, statDeltaPlaced, statBranchTrimmed, statOxbowsMoved, statOxbowsNoSpot, statDeltaDryChannels, statDeltaStemNarrowed, statTraceChannel, statTraceBackwater, statTracePocket;
        static readonly long[] statDeltaLooks = new long[6];

        /// <summary>Whether the chunk pass gives delta banks their character (DeltaSurface).</summary>
        public static bool DeltaSurfaceOn => !disabled && cfg != null && cfg.Enabled && cfg.DeltaSurface && rv != null;

        /// <summary>Whether the chunk pass lays gravel bars in braided reaches (BraidSurface; 1.1, BraidsEnabled).</summary>
        /// <summary>1.1.0-dev.12: whether braids are switched on in the config (for the /rffind braid hint).</summary>
        public static bool BraidsConfigured => cfg != null && cfg.BraidsEnabled;
        public static bool BraidSurfaceOn => !disabled && cfg != null && cfg.Enabled && cfg.BraidsEnabled && rv != null;

        /// <summary>Whether the chunk pass lays fan cones (FanSurface; 1.1, FansEnabled).</summary>
        public static bool FanSurfaceOn => !disabled && cfg != null && cfg.Enabled && cfg.FansEnabled && rv != null;

        /// <summary>Whether the chunk pass lays cobbles and boulders at rapids (RapidSurface; 1.1, RapidsEnabled).</summary>
        public static bool RapidSurfaceOn => !disabled && cfg != null && cfg.Enabled && cfg.RapidsEnabled && rv != null;

        static volatile bool dryOn;

        /// <summary>Bank factor whose carving floor is DryFloorAboveSea above the sea: (heightBoost - floor) / (map height - sea).</summary>
        static double DryBankCap(object riversConfig)
        {
            int boost = 8;
            try { var f = riversConfig?.GetType().GetField("heightBoost"); if (f != null) boost = Convert.ToInt32(f.GetValue(riversConfig)); } catch (Exception) { }
            int above = Math.Max(1, sapi.WorldManager.MapSizeY - Vintagestory.ServerMods.TerraGenConfig.seaLevel);
            return Math.Max(0, boost - cfg.DryFloorAboveSea) / (double)above;
        }

        /// <summary>Bank factor whose cut ends at sea level (nothing under the sea is dug): heightBoost / (map height - sea).</summary>
        static double MouthBankCap(object riversConfig)
        {
            int boost = 8;
            try { var f = riversConfig?.GetType().GetField("heightBoost"); if (f != null) boost = Convert.ToInt32(f.GetValue(riversConfig)); } catch (Exception) { }
            int above = Math.Max(1, sapi.WorldManager.MapSizeY - Vintagestory.ServerMods.TerraGenConfig.seaLevel);
            return boost / (double)above;
        }

        /// <summary>
        /// Flight test 16b: a shallow channel's own groove, ShallowDeltaGrooveDepth + extra blocks below the delta plain, in
        /// bank-factor units (0 when grooves are off). The plain itself stays at ShallowDeltaDepth (1-block water).
        /// </summary>
        static double GrooveBankFor(int extraDepth)
        {
            if (cfg.ShallowDeltaGrooveDepth <= 0) return 0;
            int above = Math.Max(1, sapi.WorldManager.MapSizeY - Vintagestory.ServerMods.TerraGenConfig.seaLevel);
            return (cfg.ShallowDeltaGrooveDepth + Math.Max(0, extraDepth)) / above;
        }

        /// <summary>Bank factor whose carving floor is ShallowDeltaDepth + extra below the sea: (heightBoost + depth) / (map height - sea).</summary>
        static double ShallowBankCap(object riversConfig, int extraDepth = 0)
        {
            int boost = 8;
            try { var f = riversConfig?.GetType().GetField("heightBoost"); if (f != null) boost = Convert.ToInt32(f.GetValue(riversConfig)); } catch (Exception) { }
            int above = Math.Max(1, sapi.WorldManager.MapSizeY - Vintagestory.ServerMods.TerraGenConfig.seaLevel);
            return (boost + cfg.ShallowDeltaDepth + Math.Max(0, extraDepth)) / (double)above;
        }

        static bool rextActive;
        static double mouthBankMax = double.NaN; // bank factor whose cut ends at sea level: heightBoost / (map height - sea)


        /// <summary>Whether any point of a delta channel has estimated ground more than maxRise above the sea (unknown counts as too high).</summary>
        static bool TooHigh(List<P2> pts, TerrainModel m, P2 origin, double maxRise)
        {
            foreach (var p in pts)
            {
                if (!m.At(origin.X + p.X, origin.Z + p.Z, 12, out _, out double hi)) return true; // the banks, 12 blocks out
                if (hi - m.SeaLevel > maxRise) return true;
            }
            return false;
        }
    }
}
