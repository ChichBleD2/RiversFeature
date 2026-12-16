using System;

namespace RiverFeatures.Rivers
{
    /// <summary>ModConfig/riverfeatures-rivers.json. Values out of range are clamped at load (Sanitize).</summary>
    public class HierarchyConfig
    {
        public bool Enabled = true;

        /// <summary>Keys this version does not know (a newer or older config): kept and written back unchanged, as in the lakes config.</summary>
        [Newtonsoft.Json.JsonExtensionData]
        public System.Collections.Generic.IDictionary<string, Newtonsoft.Json.Linq.JToken> UnknownKeys;

        /// <summary>
        /// Growth cap for a river's main stem from the mouth, in blocks; sets Rivers' maxNodes (stage limit) in memory. A cap,
        /// not a target: terrain, coasts, other rivers and spacing end most rivers sooner, and in-world tests topped out around
        /// 10000 to 11000 blocks even at 15000 to 20000. 0 = leave Rivers' value (about 5000).
        /// </summary>
        public int MaxRiverLengthBlocks = 10000;
        /// <summary>Safety cap on nodes per river (longer rivers branch more; this bounds the work per Rivers region).</summary>
        public int MaxNodesPerRiver = 900;
        /// <summary>Flight test 11: chance of a lake at a river's source (Rivers' own lakeChance roll at the end nodes). -1 = leave Rivers' value.</summary>
        public double SourceLakeChance = -1;
        /// <summary>Flight test 12: give source lakes varied shapes (oval, finger, winding, lobed) instead of Rivers' teardrop only.</summary>
        public bool VariedSourceLakes = true;
        /// <summary>Flight test 13: least land (blocks) between a source lake and any river channel or lake (only the join with its own river is excepted). Flight test 14: 14 left thin strips, now 32.</summary>
        public double LakeRiverClearance = 32;

        /// <summary>At a fork the main branch keeps the full remaining budget; the secondary keeps this share (Rivers: 1, symmetric).</summary>
        public double TributaryLengthShare = 0.6;
        /// <summary>A tributary is at most this share of the width of the river it joins (cascades at every secondary fork).</summary>
        public float TributaryWidthShare = 0.6f;
        /// <summary>Absolute width cap for any tributary (Rivers' widths are 14..50 by default).</summary>
        public float TributaryMaxSize = 28f;
        /// <summary>Tributaries are not narrowed below this.</summary>
        public float TributaryMinSize = 8f;

        public double DeltaChance = 0.35;
        public float DeltaMinRiverSize = 30f;
        public int DeltaMinBranches = 2;
        public int DeltaMaxBranches = 4;
        public double DeltaSpreadDegrees = 45;
        public int DeltaMinLength = 120;
        public int DeltaMaxLength = 260;
        public float DeltaWidthShare = 0.5f;

        /// <summary>Flight test 4: 0.2 gave 21 oxbows for 144 rivers; raised (with a lower bend threshold and more eligible rivers).</summary>
        public double OxbowChance = 0.65;
        public double OxbowMinBendDegrees = 12;
        public float OxbowMinRiverSize = 10f;
        public int OxbowMaxLevel = 2;

        /// <summary>File layout version; files from 0.1.0 (version 0/1) get the new oxbow defaults where they still hold the old ones.</summary>
        public int ConfigVersion = 0; // a file without the key is from 0.1.0; Migrate() sets CurrentVersion
        public const int CurrentVersion = 16;

        /// <summary>Upgrades an older file in place; returns true when anything changed (the caller saves).</summary>
        public bool Migrate()
        {
            if (ConfigVersion >= CurrentVersion) return false;
            if (ConfigVersion < 2)
            {
                if (OxbowChance == 0.2) OxbowChance = 0.65;
                if (OxbowMinBendDegrees == 20) OxbowMinBendDegrees = 12;
                if (OxbowMinRiverSize == 16f) OxbowMinRiverSize = 10f;
                if (OxbowMaxLevel == 1) OxbowMaxLevel = 2;
            }
            if (ConfigVersion < 6 && DeltaSmallShare == 0.35 && DeltaShallowShare == 0.3) { DeltaSmallShare = 0.334; DeltaShallowShare = 0.333; }
            if (ConfigVersion < 7 && LakeRiverClearance == 14) LakeRiverClearance = 32;
            // Version 13: the delta type split got its third weight; carving was "the rest" before, so an old file keeps its split.
            if (ConfigVersion < 13) DeltaCarvingShare = Math.Round(Math.Max(0, 1 - DeltaSmallShare - DeltaShallowShare), 3);
            // Version 14 (1.1.0-dev.16): the old braid tuning keys are gone (RemovedKeys); the new ones come with their defaults.
            // Version 15 (1.3.0-dev.1) only adds the headwater lake keys (HeadwaterLake*), with their defaults.
            // Version 16 (1.3.0-dev.2) only adds CoastClearance (open-sea protection), with its default.
            // Versions 3 to 12 only add keys (terrain checks, headwaters, stage 2, 1.1 feature flags, braid and fan tuning); no upgrade ever turns a feature on; their defaults come from the field initialisers.
            ConfigVersion = CurrentVersion;
            return true;
        }
        public int OxbowMinRadius = 30;
        public int OxbowMaxRadius = 60;
        public float OxbowWidthShare = 0.5f;

        /// <summary>
        /// Flight test 5: an oxbow is only made where the estimated ground across its footprint and banks (water at sea level
        /// included) varies by at most this many blocks. Rivers carves a fixed slot around sea level, so on higher or uneven
        /// ground the horseshoe became a pit with cliff walls. 0 = no terrain check.
        /// </summary>
        public double OxbowMaxRelief = 7;
        /// <summary>Bank width (blocks beyond the oxbow's edge) included in the relief check.</summary>
        public double OxbowBankMargin = 12;

        /// <summary>
        /// Headwaters: a source tip whose upstream half (and banks) has estimated ground more than this many blocks above the
        /// water (sea level) is removed, up to HeadwaterMaxTrimNodes nodes per source, so sources sit where Rivers' channel can
        /// hold water instead of in a high, stepped slot of separate pools. 0 = keep every source.
        /// </summary>
        public double HeadwaterMaxRise = 8;
        public int HeadwaterMaxTrimNodes = 3;
        public double HeadwaterBankMargin = 10;
        /// <summary>Flow speed ramps from HeadwaterMinSpeed at a source to Rivers' full speed this many blocks downstream (0 = off).</summary>
        public double HeadwaterCalmBlocks = 800;
        public double HeadwaterMinSpeed = 0.25;

        // ---- 1.3.0-dev.1: headwater lakes (HeadwaterLakes) ----
        /// <summary>Headwater lakes: lakes planned at river source tips before Rivers carves (terrain-checked), so sources do not end in Rivers' narrow 1-block finger. On by default.</summary>
        public bool HeadwaterLakesEnabled = true;
        /// <summary>Headwater lakes: chance per eligible source tip (Rivers' own lakeChance roll still applies to the rest).</summary>
        public double HeadwaterLakeChance = 0.3;
        /// <summary>Headwater lakes: half-width range at the widest (Rivers' own source lakes: 50..75).</summary>
        public float HeadwaterLakeMinSize = 24f;
        public float HeadwaterLakeMaxSize = 48f;
        /// <summary>Headwater lakes: highest estimated bank above the water around the lake (blocks).</summary>
        public double HeadwaterLakeMaxRise = 12;
        /// <summary>Headwater lakes: steepest estimated ground along the rim (blocks per block).</summary>
        public double HeadwaterLakeMaxRimSlope = 0.35;
        /// <summary>Headwater lakes: how far outside the lake the rim is checked (blocks); it must stand above the water all round (closed basin).</summary>
        public double HeadwaterLakeRimMargin = 12;
        /// <summary>Headwater lakes: hard cap per river.</summary>
        public int HeadwaterLakesPerRiver = 6;
        /// <summary>Headwater lakes: chance that a lake gets a second outlet arm (rejoins its river further down).</summary>
        public double HeadwaterLakeDualChance = 0.15;
        /// <summary>Second outlet: angle between the two outlets at the lake (degrees), least and most.</summary>
        public double HeadwaterLakeArmMinSpread = 30;
        public double HeadwaterLakeArmMaxSpread = 90;
        /// <summary>Second outlet: where it rejoins the river, in blocks along the river from the lake, least and most.</summary>
        public double HeadwaterLakeArmMinLength = 160;
        public double HeadwaterLakeArmMaxLength = 640;
        /// <summary>Second outlet: along its first this-many blocks it keeps the full gap from the first outlet.</summary>
        public double HeadwaterLakeArmSeparation = 120;
        /// <summary>Second outlet: least land between it and the first outlet, other channels and its lake (blocks).</summary>
        public double HeadwaterLakeArmGap = 16;
        /// <summary>1.3.0-dev.2: least land (blocks) between the open sea and every channel or lake River Features adds (headwater
        /// lakes and their second outlets, river braids, oxbows, traces); delta arms may reach the sea only at their own river's
        /// mouth and keep it along the way. 0 = only the carved channel itself must stay on land.</summary>
        public double CoastClearance = 24;

        /// <summary>How much of the landform noise counts as ground: the estimate spans solid probability 0.5 +- 0.3 x this (1 = 0.2..0.8; higher = stricter).</summary>
        public double TerrainNoiseShare = 1;

        /// <summary>
        /// Flight test 7: a delta distributary is dropped where the estimated ground along it stands more than this many
        /// blocks above the sea (so deltas form on low coastal plains, not through coastal hills).
        /// </summary>
        public double DeltaMaxRise = 6;
        /// <summary>1.1: least land (blocks) between neighbouring delta arms, and between an arm and the main stem; arms leave the apex at angles wide enough for it.</summary>
        public double DeltaArmGap = 16;
        /// <summary>
        /// 1.1.0-dev.14: how far (blocks) a delta may carve past the coast, measured from where the main stem and each arm
        /// reach the sea. Arm ends stop within it, and every channel of the delta (and, without Rivers Extended, the river's
        /// own offshore mouth) tapers out over the last 32 blocks to a cut that ends at sea level: nothing is carved further
        /// out into the open water.
        /// </summary>
        public double DeltaMaxSeaReach = 48;
        /// <summary>
        /// 1.1.0-dev.15: estimated water depth (blocks) at which deltas, river-mouth fades and delta braids take the water
        /// for the sea: the shoreline. Before 1.1.0-dev.15 they used Rivers' oceanThreshold (30 blocks of submerged land,
        /// the edge of Rivers' ocean zones), so a delta's coast lay far out past the real shore and its arms ran on across
        /// the whole shallow shelf.
        /// </summary>
        public double DeltaShoreDepth = 2;
        /// <summary>Flight test 9: delta types. Small = a simple mouth with a short two-channel delta; Shallow = a long, wide, slow delta whose channels (and the river's last stretch) are at most ShallowDeltaDepth deep with gentle banks; the rest carve the full delta.</summary>
        public double DeltaSmallShare = 0.334; // flight test 11: a third each (small, shallow, carving)
        public double DeltaShallowShare = 0.333;
        /// <summary>Version 13: carving deltas get their own weight. The three type weights (small, shallow, carving) are normalised, so they need not add up to 1.</summary>
        public double DeltaCarvingShare = 0.333;
        public int ShallowDeltaDepth = 2;
        /// <summary>Flight test 11: rivulets in shallow deltas, a narrow groove this many blocks below the flat delta floor along each channel (0 = off).</summary>
        public double ShallowDeltaGrooveDepth = 3;
        /// <summary>
        /// River mouths: where a channel runs into the sea, Rivers' carving depth fades out past the coast (over
        /// MouthFadeBlocks) down to a depth that cuts nothing below sea level, so a river no longer digs a trench across the
        /// shelf or leaves a cliff at the shore. Only an on/off switch now: any value above 0 = on, 0 = off (the number was
        /// an oceanicity range for the removed SampleRiver patch and is kept so existing configs still load).
        /// </summary>
        public double MouthShallowRange = 60;
        /// <summary>With Rivers Extended installed: still make River Features deltas beside its estuaries (they do not replace deltas). River Features' mouth fade stays off there either way, since Rivers Extended's estuary owns the river's own mouth.</summary>
        public bool DeltasWithRiversExtended = true;
        /// <summary>Flight test 10: river mouths and delta channels fade to a cut ending at sea level over this many blocks past the coast (0 MouthShallowRange = off).</summary>
        public double MouthFadeBlocks = 40;

        /// <summary>Flight test 7: share of oxbows that are dry (an old channel floor above the water level).</summary>
        public double DryOxbowShare = 0.3;
        /// <summary>
        /// Dry rivers (wadis): chance that a river or a tributary branch is dry, scaled by dryness:
        /// chance x (DryRainLimit - rainfall) / DryRainLimit, so full chance with no rain, none at DryRainLimit (0..1) or wetter.
        /// </summary>
        public double DryRiverChance = 0.6;
        public double DryRainLimit = 0.4;
        /// <summary>Widest dry river (Rivers' size is the half-width, so 12 = about 24 blocks wide).</summary>
        public float DryRiverMaxSize = 12f;
        /// <summary>The floor of dry channels (dry rivers, dry oxbows) stays at least this many blocks above sea level, so no water forms.</summary>
        public int DryFloorAboveSea = 3;

        // ---- Stage 2: delta character, climate, traces of the past, oxbow clearance ----
        /// <summary>
        /// How strongly local climate (the game's climate map, or a climate source another mod registers) leans delta looks and
        /// traces of the past: 0 = climate-blind, 1 = full. Dry and intermittent deltas and old dry channels lean to dry land,
        /// marshy and overgrown deltas, backwaters and pockets to wet land. Traces of every kind occur everywhere; delta looks
        /// lean harder: at 0.7, very wet land (rain 0.8+) never rolls a dry delta. Dry rivers do not use this (DryRainLimit).
        /// </summary>
        public double ClimateInfluence = 0.7;
        /// <summary>Delta size range (x the usual apex distance; width x its square root). Bigger rivers lean to the top of the range.</summary>
        public double DeltaScaleMin = 0.6;
        public double DeltaScaleMax = 1.6;
        /// <summary>Delta banks get their look (sand, mud, gravel, rock and plants by moisture and vegetation). false = plain banks.</summary>
        public bool DeltaSurface = true;
        /// <summary>Chance per main-stem or first-branch river node of a trace of the past (dry side channel, backwater or floodplain pocket). 0 = none.</summary>
        public double TraceChance = 0.25;
        /// <summary>Least land (blocks) between a trace and any other channel, lake, oxbow or delta (its own river's floodplain excepted).</summary>
        public double TraceClearance = 24;
        /// <summary>Least land (blocks) between an oxbow and any OTHER river's channel or lake in the region (its own river: its width + 6).</summary>
        public double OxbowRiverClearance = 20;
        /// <summary>Flight test 16: least land (blocks) between a tributary and any channel it is not joined to; a tributary running closer (base Rivers branches can run right beside the main stem) is cut back from there. 0 = off.</summary>
        public double BranchMinSpacing = 32;

        // ---- 1.1: feature flags (BraidsEnabled and RapidsEnabled are on by default since 1.1.0-dev.22; the others are read and saved but not used yet) ----
        /// <summary>Experimental (1.1): braided channels (BraidNet) with bars (BraidSurface), and the Braided delta type. On by default since 1.1.0-dev.22 (existing files keep their value).</summary>
        public bool BraidsEnabled = true;
        /// <summary>1.1.0-dev.16: braids also on main stems and large tributaries over low, flat ground (not only in deltas).</summary>
        public bool BraidOnRivers = true;
        /// <summary>1.1.0-dev.16: chance per slot along a river line (one braid's length plus BraidSpacing) of a braid.</summary>
        public double BraidRiverChance = 0.5;   // 1.1.0-dev.25: was 0.35
        /// <summary>1.1.0-dev.11: chance per slot along a delta reach (wet arms, the stem below the apex) of a braid; Braided deltas always try.</summary>
        public double BraidDeltaChance = 0.5;
        /// <summary>1.1.0-dev.16: steepest estimated ground (blocks per block) along the reach and across the side channels' room.</summary>
        public double BraidFlatSlope = 0.05;   // 1.1.0-dev.25: was 0.03
        /// <summary>1.1.0-dev.16: narrowest river (half-width, blocks) that braids on its own line outside deltas.</summary>
        public double BraidMinRiverSize = 10;
        /// <summary>1.1.0-dev.16: highest bank (blocks above the sea) next to a river braid's side channels; 0 = no limit.</summary>
        public double BraidMaxRise = 8;   // 1.1.0-dev.25: was 6
        /// <summary>1.1.0-dev.16: share of the parent's flow the side channels of one braid take together (each width ~ sqrt(its share)).</summary>
        public double BraidSideFlowShare = 0.45;
        /// <summary>1.1.0-dev.16: sinuosity of a side channel's meander (1 = straight).</summary>
        public double BraidSinuosity = 1.1;   // 1.1.0-dev.25: was 1.15
        /// <summary>1.1.0-dev.16: meander belt width over channel width (sets the wavelength).</summary>
        public double BraidBeltRatio = 2.5;   // 1.1.0-dev.25: was 3
        /// <summary>1.1.0-dev.16: blocks of parent channel kept free between two braids on one line (there is no count cap).</summary>
        public double BraidSpacing = 96;   // 1.1.0-dev.25: was 160
        /// <summary>1.1.0-dev.23: shortest braid (blocks); a braid is max(BraidMinLength, BraidLengthWidths x the river width) long, times BraidLengthMultiplier.</summary>
        public double BraidMinLength = 64;
        /// <summary>1.1.0-dev.23: braid length in river widths (2 x half-width) on wide rivers (was 16, fixed).</summary>
        public double BraidLengthWidths = 8;
        /// <summary>1.1.0-dev.23: multiplier on every braid's length (replaces the fixed random 1..1.6 stretch; 1 = the base length).</summary>
        public double BraidLengthMultiplier = 1.0;
        /// <summary>1.1.0-dev.24: chance per try that a cross-link joins two neighbouring channels of a braid (side channels or a side channel and the river).</summary>
        public double BraidLinkChance = 0.5;
        /// <summary>1.1.0-dev.24: cross-link tries per pair of neighbouring braid channels.</summary>
        public int BraidLinksPerPair = 2;
        /// <summary>1.1.0-dev.24: cross-link tries per pair of neighbouring arms of a Braided delta (was 2, fixed).</summary>
        public int DeltaLinksPerPair = 2;
        /// <summary>1.1.0-dev.16: a Braided delta's braided stretch runs on up the stem past its apex by this share of its coast-to-apex length.</summary>
        public double BraidedApexReach = 0.6;
        /// <summary>1.1.0-dev.16: weight of the Braided delta type next to DeltaSmallShare, DeltaShallowShare and DeltaCarvingShare (BraidsEnabled only).</summary>
        public double DeltaBraidedShare = 0.333;
        /// <summary>Experimental (1.1): rapids (Rapids.Plan), shallow stony bands with cracked rock, gravel and boulders (RapidSurface). On by default since 1.1.0-dev.22 (existing files keep their value).</summary>
        public bool RapidsEnabled = true;
        /// <summary>Rapids tuning (version 13; defaults are the former built-in values): chance per eligible node.</summary>
        public double RapidChance = 0.35;
        /// <summary>Rapids tuning: least and steepest bank ground slope (blocks per block) for a rapid.</summary>
        public double RapidMinSlope = 0.08;
        public double RapidMaxSlope = 1.0;
        /// <summary>Rapids tuning: no rapids on narrower channels (Rivers' size, half-width).</summary>
        public double RapidMinRiverSize = 6;
        public int RapidMaxPerRiver = 3;
        /// <summary>Rapids tuning: least distance from mouths, confluences, lakes, features and other rapids.</summary>
        public double RapidKeepClear = 150;
        /// <summary>Paused, experimental (1.1): alluvial fans (Fans.Plan) where dry rivers and small tributary tips leave steep ground, with dry distributaries and a gravel and sand cone (FanSurface). Off by default.</summary>
        public bool FansEnabled = false;
        /// <summary>Fan tuning (1.1, experimental; FanOptions): chance per candidate node with a slope break.</summary>
        public double FanChance = 0.5;
        /// <summary>Fan tuning: least ground slope upstream of the apex (blocks per block, on the landform away from Rivers' valley).</summary>
        public double FanMinUpSlope = 0.06;
        /// <summary>Fan tuning: steepest ground slope downstream of the apex.</summary>
        public double FanMaxDownSlope = 0.025;
        /// <summary>Fan tuning: least blocks from the apex to mouths, confluences, lakes and features already placed.</summary>
        public double FanKeepClear = 150;
        /// <summary>Fan tuning: only streams up to this half-width (Rivers' size) get fans.</summary>
        public double FanMaxStreamSize = 14;
        /// <summary>Fan tuning: whether dry rivers can be apex sources (off: only small tributary tips). Fans are paused; keep this off.</summary>
        public bool FanFromDryRivers = false;
        /// <summary>Experimental (1.1): sandy and rocky river character (RiverCharacter, RiverCharacterSurface): sand, gravel or stone on the bed and a bank strip. Off by default.</summary>
        public bool RiverCharacterEnabled = false;
        /// <summary>River character tuning: base width of the bank strip in blocks from the water (varied 0.6..1.4 x along the river, wider on sandy reaches). 0 = bed only.</summary>
        public double RiverCharacterBankWidth = 3;
        /// <summary>River character tuning: added to every reach's rockiness (-1..1): positive = stonier rivers, negative = sandier.</summary>
        public double RiverCharacterRockyBias = 0;
        /// <summary>River character tuning (1.1.0-dev.34): share of the river bed covered, in noisy patches (0..1). The rest keeps Rivers' own bed (muddy gravel). 1 = the whole bed.</summary>
        public double RiverCharacterBedCover = 0.2;

        /// <summary>
        /// World-creation setting rhOxbowChance (worldconfig.json): a number 0..1 replaces OxbowChance for this world;
        /// "config", empty or null keeps it. Returns true when applied. Pure.
        /// </summary>
        public bool ApplyWorldOxbow(string value)
        {
            if (!TryWorldNumber(value, 0, 1, out double d)) return false;
            OxbowChance = d;
            return true;
        }

        static bool TryWorldNumber(string value, double lo, double hi, out double d)
        {
            d = 0;
            if (string.IsNullOrWhiteSpace(value) || value.Trim() == "config") return false;
            return double.TryParse(value.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)
                && !double.IsNaN(d) && d >= lo && d <= hi;
        }

        /// <summary>
        /// All world-creation settings (worldconfig.json): rhRiverLength (blocks, 0 = Rivers' own length), rhDeltaChance and
        /// rhOxbowChance (0..1). "config" or anything unreadable keeps the mod config value. Returns one line per applied value.
        /// </summary>
        public System.Collections.Generic.List<string> ApplyWorldSettings(Func<string, string> get)
        {
            var applied = new System.Collections.Generic.List<string>();
            if (get == null) return applied;
            string G(string k) { try { return get(k); } catch (Exception) { return null; } }
            var ic = System.Globalization.CultureInfo.InvariantCulture;
            if (TryWorldNumber(G("rhRiverLength"), 0, 30000, out double len)) { MaxRiverLengthBlocks = (int)len; applied.Add("rhRiverLength = " + MaxRiverLengthBlocks.ToString(ic)); }
            if (TryWorldNumber(G("rhDeltaChance"), 0, 1, out double dc)) { DeltaChance = dc; applied.Add("rhDeltaChance = " + dc.ToString(ic)); }
            if (ApplyWorldOxbow(G("rhOxbowChance"))) applied.Add("rhOxbowChance = " + OxbowChance.ToString(ic));
            if (TryWorldNumber(G("rhDryRiverChance"), 0, 1, out double dr)) { DryRiverChance = dr; applied.Add("rhDryRiverChance = " + dr.ToString(ic)); }
            if (TryWorldNumber(G("rhSourceLakeChance"), 0, 1, out double sl)) { SourceLakeChance = sl; applied.Add("rhSourceLakeChance = " + sl.ToString(ic)); }
            if (TryWorldNumber(G("rhLakeShapes"), 0, 1, out double ls)) { VariedSourceLakes = ls >= 0.5; applied.Add("rhLakeShapes = " + (VariedSourceLakes ? "varied" : "Rivers teardrop")); }
            return applied;
        }

        /// <summary>
        /// Keys of features removed from the mod: dropped from the file (not kept as unknown keys). The experimental
        /// flow-through lakes were removed after in-game testing: their links missed lakes by unpredictable distances.
        /// </summary>
        public static readonly string[] RemovedKeys = { "FlowThroughLakes", "LakeLinkMaxLength", "LakeLinkMaxRise", "LakeLinkLandformWater", "LakeLinkSourceLakes", "LakeLinksPerRiver",
            // 1.1.0-dev.16: the old braid planners and their caps (replaced by BraidNet).
            "BraidKeepClear", "BraidMinWidthShare", "BraidMaxSlope", "BraidValleyFlatWidth", "BraidMinReach", "BraidMaxPerDelta", "BraidMainStem", "BraidDeltaMaxSlope",
            // 1.1.0-dev.28: a planned feature flag that never had an effect, dropped from the mod.
            "LagoonsEnabled" };

        public void Sanitize()
        {
            if (UnknownKeys != null) foreach (var k in RemovedKeys) UnknownKeys.Remove(k);
            MaxRiverLengthBlocks = Math.Clamp(MaxRiverLengthBlocks, 0, 30000);
            MaxNodesPerRiver = Math.Clamp(MaxNodesPerRiver, 50, 5000);
            TributaryLengthShare = Clamp(TributaryLengthShare, 0.1, 1.0, 0.6);
            TributaryWidthShare = (float)Clamp(TributaryWidthShare, 0.1, 1.0, 0.6);
            TributaryMaxSize = (float)Clamp(TributaryMaxSize, 2, 200, 28);
            TributaryMinSize = (float)Clamp(TributaryMinSize, 1, TributaryMaxSize, 8);
            DeltaChance = Clamp(DeltaChance, 0, 1, 0.35);
            DeltaMinRiverSize = (float)Clamp(DeltaMinRiverSize, 1, 200, 30);
            DeltaMinBranches = Math.Clamp(DeltaMinBranches, 2, 8);
            DeltaMaxBranches = Math.Clamp(DeltaMaxBranches, DeltaMinBranches, 8);
            DeltaSpreadDegrees = Clamp(DeltaSpreadDegrees, 5, 80, 45);
            DeltaMinLength = Math.Clamp(DeltaMinLength, 20, 1000);
            DeltaMaxLength = Math.Clamp(DeltaMaxLength, DeltaMinLength, 2000);
            DeltaWidthShare = (float)Clamp(DeltaWidthShare, 0.1, 1.0, 0.5);
            OxbowChance = Clamp(OxbowChance, 0, 1, 0.65);
            OxbowMinBendDegrees = Clamp(OxbowMinBendDegrees, 1, 170, 12);
            OxbowMinRiverSize = (float)Clamp(OxbowMinRiverSize, 1, 200, 10);
            OxbowMaxLevel = Math.Clamp(OxbowMaxLevel, 0, 20);
            OxbowMinRadius = Math.Clamp(OxbowMinRadius, 8, 300);
            OxbowMaxRadius = Math.Clamp(OxbowMaxRadius, OxbowMinRadius, 400);
            OxbowWidthShare = (float)Clamp(OxbowWidthShare, 0.1, 1.0, 0.5);
            OxbowMaxRelief = Clamp(OxbowMaxRelief, 0, 200, 7);
            OxbowBankMargin = Clamp(OxbowBankMargin, 0, 64, 12);
            HeadwaterMaxRise = Clamp(HeadwaterMaxRise, 0, 200, 8);
            HeadwaterMaxTrimNodes = Math.Clamp(HeadwaterMaxTrimNodes, 0, 10);
            HeadwaterBankMargin = Clamp(HeadwaterBankMargin, 0, 64, 10);
            HeadwaterCalmBlocks = Clamp(HeadwaterCalmBlocks, 0, 5000, 800);
            HeadwaterMinSpeed = Clamp(HeadwaterMinSpeed, 0.05, 1.0, 0.25);
            HeadwaterLakeChance = Clamp(HeadwaterLakeChance, 0, 1, 0.3);
            HeadwaterLakeMinSize = (float)Clamp(HeadwaterLakeMinSize, 8, 75, 24);
            HeadwaterLakeMaxSize = (float)Clamp(HeadwaterLakeMaxSize, HeadwaterLakeMinSize, 75, 48);
            HeadwaterLakeMaxRise = Clamp(HeadwaterLakeMaxRise, 0, 200, 12);
            HeadwaterLakeMaxRimSlope = Clamp(HeadwaterLakeMaxRimSlope, 0.01, 4, 0.35);
            HeadwaterLakeRimMargin = Clamp(HeadwaterLakeRimMargin, 2, 64, 12);
            HeadwaterLakesPerRiver = Math.Clamp(HeadwaterLakesPerRiver, 0, 32);
            HeadwaterLakeDualChance = Clamp(HeadwaterLakeDualChance, 0, 1, 0.15);
            HeadwaterLakeArmMinSpread = Clamp(HeadwaterLakeArmMinSpread, 15, 150, 30);
            HeadwaterLakeArmMaxSpread = Clamp(HeadwaterLakeArmMaxSpread, HeadwaterLakeArmMinSpread, 150, 90);
            HeadwaterLakeArmMinLength = Clamp(HeadwaterLakeArmMinLength, 64, 2000, 160);
            HeadwaterLakeArmMaxLength = Clamp(HeadwaterLakeArmMaxLength, HeadwaterLakeArmMinLength, 2000, 640);
            HeadwaterLakeArmSeparation = Clamp(HeadwaterLakeArmSeparation, 0, 1000, 120);
            HeadwaterLakeArmGap = Clamp(HeadwaterLakeArmGap, 4, 96, 16);
            CoastClearance = Clamp(CoastClearance, 0, 200, 24);
            TerrainNoiseShare = Clamp(TerrainNoiseShare, 0, 1, 1);
            DeltaMaxRise = Clamp(DeltaMaxRise, 0, 200, 6);
            DeltaArmGap = Clamp(DeltaArmGap, 0, 64, 16);
            DeltaMaxSeaReach = Clamp(DeltaMaxSeaReach, 8, 400, 48);
            DeltaShoreDepth = Clamp(DeltaShoreDepth, 0, 30, 2);
            DeltaSmallShare = Clamp(DeltaSmallShare, 0, 1, 0.334);
            DeltaShallowShare = Clamp(DeltaShallowShare, 0, 1, 0.333);
            DeltaCarvingShare = Clamp(DeltaCarvingShare, 0, 1, 0.333);
            if (DeltaSmallShare + DeltaShallowShare + DeltaCarvingShare <= 0) { DeltaSmallShare = 0.334; DeltaShallowShare = 0.333; DeltaCarvingShare = 0.333; }
            RapidChance = Clamp(RapidChance, 0, 1, 0.35);
            RapidMinSlope = Clamp(RapidMinSlope, 0, 2, 0.08);
            RapidMaxSlope = Clamp(RapidMaxSlope, RapidMinSlope, 4, 1.0);
            RapidMinRiverSize = Clamp(RapidMinRiverSize, 1, 50, 6);
            RapidMaxPerRiver = Math.Clamp(RapidMaxPerRiver, 0, 20);
            RapidKeepClear = Clamp(RapidKeepClear, 0, 2000, 150);
            ShallowDeltaGrooveDepth = Clamp(ShallowDeltaGrooveDepth, 0, 6, 3);
            ShallowDeltaDepth = Math.Clamp(ShallowDeltaDepth, 1, 6);
            MouthShallowRange = Clamp(MouthShallowRange, 0, 255, 60);
            MouthFadeBlocks = Clamp(MouthFadeBlocks, 8, 200, 40);
            DryOxbowShare = Clamp(DryOxbowShare, 0, 1, 0.3);
            DryRiverChance = Clamp(DryRiverChance, 0, 1, 0.6);
            SourceLakeChance = double.IsNaN(SourceLakeChance) || SourceLakeChance < 0 ? -1 : Math.Min(1, SourceLakeChance);
            LakeRiverClearance = Clamp(LakeRiverClearance, 0, 96, 32);
            BraidRiverChance = Clamp(BraidRiverChance, 0, 1, 0.5);
            BraidDeltaChance = Clamp(BraidDeltaChance, 0, 1, 0.5);
            BraidFlatSlope = Clamp(BraidFlatSlope, 0.001, 0.5, 0.05);
            BraidMinRiverSize = Clamp(BraidMinRiverSize, 3, 64, 10);
            BraidMaxRise = Clamp(BraidMaxRise, 0, 100, 8);
            BraidSideFlowShare = Clamp(BraidSideFlowShare, 0.1, 0.8, 0.45);
            BraidSinuosity = Clamp(BraidSinuosity, 1, 2, 1.1);
            BraidBeltRatio = Clamp(BraidBeltRatio, 0, 10, 2.5);
            BraidSpacing = Clamp(BraidSpacing, 0, 2000, 96);
            BraidMinLength = Clamp(BraidMinLength, 32, 1000, 64);
            BraidLengthWidths = Clamp(BraidLengthWidths, 2, 40, 8);
            BraidLengthMultiplier = Clamp(BraidLengthMultiplier, 0.25, 3, 1.0);
            BraidLinkChance = Clamp(BraidLinkChance, 0, 1, 0.5);
            BraidLinksPerPair = Math.Clamp(BraidLinksPerPair, 0, 6);
            DeltaLinksPerPair = Math.Clamp(DeltaLinksPerPair, 0, 6);
            BraidedApexReach = Clamp(BraidedApexReach, 0, 2, 0.6);
            DeltaBraidedShare = Clamp(DeltaBraidedShare, 0, 1, 0.333);
            FanChance = Clamp(FanChance, 0, 1, 0.5);
            FanMinUpSlope = Clamp(FanMinUpSlope, 0, 2, 0.06);
            FanMaxDownSlope = Clamp(FanMaxDownSlope, 0, 1, 0.025);
            FanKeepClear = Clamp(FanKeepClear, 0, 2000, 150);
            FanMaxStreamSize = Clamp(FanMaxStreamSize, 1, 50, 14);
            DryRainLimit = Clamp(DryRainLimit, 0, 1, 0.4);
            DryRiverMaxSize = (float)Clamp(DryRiverMaxSize, 2, 50, 12);
            DryFloorAboveSea = Math.Clamp(DryFloorAboveSea, 1, 7);
            ClimateInfluence = Clamp(ClimateInfluence, 0, 1, 0.7);
            DeltaScaleMin = Clamp(DeltaScaleMin, 0.3, 2.5, 0.6);
            DeltaScaleMax = Clamp(DeltaScaleMax, DeltaScaleMin, 2.5, 1.6);
            TraceChance = Clamp(TraceChance, 0, 1, 0.25);
            TraceClearance = Clamp(TraceClearance, 0, 96, 24);
            OxbowRiverClearance = Clamp(OxbowRiverClearance, 0, 96, 20);
            BranchMinSpacing = Clamp(BranchMinSpacing, 0, 200, 32);
            RiverCharacterBankWidth = Clamp(RiverCharacterBankWidth, 0, 6, 3);
            RiverCharacterRockyBias = Clamp(RiverCharacterRockyBias, -1, 1, 0);
            RiverCharacterBedCover = Clamp(RiverCharacterBedCover, 0, 1, 0.2);
        }

        public TraceOptions Traces() => new TraceOptions
        {
            Chance = TraceChance, MaxLevel = Math.Min(OxbowMaxLevel, 1), MinRiverSize = OxbowMinRiverSize, Clearance = TraceClearance,
            ClimateInfluence = ClimateInfluence,
        };

        static double Clamp(double v, double lo, double hi, double def) => double.IsNaN(v) || double.IsInfinity(v) ? def : Math.Clamp(v, lo, hi);

        /// <summary>1.1.0-dev.16: braid options (BraidNet) with the tunable keys applied; <paramref name="chance"/> per slot. In deltas
        /// side channels keep DeltaArmGap (at least 8) from the other arms, elsewhere BraidNetOptions' own clearance.</summary>
        public BraidNetOptions BraidNet(double chance, bool delta = false)
        {
            var o = new BraidNetOptions
            {
                Chance = chance, Spacing = BraidSpacing, MaxSlope = BraidFlatSlope,
                SideFlowMin = Math.Max(0.1, BraidSideFlowShare - 0.15), SideFlowMax = Math.Min(0.8, BraidSideFlowShare + 0.15),
                Sinuosity = BraidSinuosity, BeltRatio = BraidBeltRatio,
                ReachMin = BraidMinLength, ReachWidths = BraidLengthWidths, ReachMultiplier = BraidLengthMultiplier, LinkChance = BraidLinkChance, LinksPerPair = BraidLinksPerPair,
            };
            if (delta)
            {
                // 1.1.0-dev.18: delta reaches are short and close together: steeper splits, smaller bends, at most 2 side channels.
                o.Clearance = Math.Max(8, DeltaArmGap * 0.75);
                o.SplitDegrees = 35; o.BeltRatio = BraidBeltRatio * 0.6; o.MaxChannels = 2;
                o.ReachMin = Math.Min(80, BraidMinLength); o.ReachWidths = Math.Min(10, BraidLengthWidths); o.LateralMin = 0.3; o.LateralMax = 0.6;
            }
            return o;
        }

        /// <summary>Fan options with the tunable keys applied (the rest keep FanOptions' defaults).</summary>
        public FanOptions Fans() => new FanOptions
        {
            Chance = FanChance, MinUpSlope = FanMinUpSlope, MaxDownSlope = FanMaxDownSlope, KeepClear = FanKeepClear, MaxStreamSize = (float)FanMaxStreamSize,
            Enabled = FansEnabled, FromDryRivers = FanFromDryRivers,
        };

        /// <summary>
        /// The delta type split as shares that add up to 1: the three weights (DeltaSmallShare, DeltaShallowShare, DeltaCarvingShare)
        /// normalised. The defaults (0.334, 0.333, 0.333) give the same split as before version 13. Pure.
        /// </summary>
        public (double small, double shallow, double carving) DeltaTypeShares()
        {
            double s = Math.Max(0, DeltaSmallShare), h = Math.Max(0, DeltaShallowShare), c = Math.Max(0, DeltaCarvingShare), sum = s + h + c;
            if (!(sum > 0) || double.IsInfinity(sum)) return (0.334, 0.333, 0.333);
            return (s / sum, h / sum, c / sum);
        }

        /// <summary>
        /// 1.1.0-dev.16: the delta type split with the Braided type: DeltaBraidedShare is a fourth weight beside the three
        /// (normalised together), and 0 while BraidsEnabled is off (the three keep DeltaTypeShares' split then). Pure.
        /// </summary>
        public (double small, double shallow, double carving, double braided) DeltaKindShares()
        {
            var (s, h, c) = DeltaTypeShares();
            double raw = Math.Max(0, DeltaSmallShare) + Math.Max(0, DeltaShallowShare) + Math.Max(0, DeltaCarvingShare);
            if (!(raw > 0) || double.IsInfinity(raw)) raw = 1;
            double b = BraidsEnabled ? Math.Max(0, DeltaBraidedShare) : 0;
            double bs = b / (raw + b), rest = 1 - bs;
            return (s * rest, h * rest, c * rest, bs);
        }

        /// <summary>1.3.0-dev.1: headwater lake options with the tunable keys applied (the rest keep HeadwaterLakeOptions' defaults).</summary>
        public HeadwaterLakeOptions HeadwaterLakes() => new HeadwaterLakeOptions
        {
            Chance = HeadwaterLakesEnabled ? HeadwaterLakeChance : 0, MinSize = HeadwaterLakeMinSize, MaxSize = HeadwaterLakeMaxSize,
            MaxRise = HeadwaterLakeMaxRise, MaxRimSlope = HeadwaterLakeMaxRimSlope, RimMargin = HeadwaterLakeRimMargin,
            ShoreDepth = DeltaShoreDepth, Clearance = LakeRiverClearance, MaxPerRiver = HeadwaterLakesPerRiver,
            DualChance = HeadwaterLakeDualChance, MinSpread = HeadwaterLakeArmMinSpread, MaxSpread = HeadwaterLakeArmMaxSpread,
            ArmMinLength = HeadwaterLakeArmMinLength, ArmMaxLength = HeadwaterLakeArmMaxLength,
            SeparationBlocks = HeadwaterLakeArmSeparation, ArmGap = HeadwaterLakeArmGap,
        };

        /// <summary>Rapid options with the tunable keys applied (the rest keep RapidOptions' defaults).</summary>
        public RapidOptions Rapids() => new RapidOptions
        {
            Chance = RapidChance, MinSlope = RapidMinSlope, MaxSlope = RapidMaxSlope, MinRiverSize = (float)RapidMinRiverSize,
            MaxPerRiver = RapidMaxPerRiver, KeepClear = RapidKeepClear,
        };

        public DeltaOptions Delta() => new DeltaOptions
        {
            Chance = DeltaChance, MinRiverSize = DeltaMinRiverSize, MinBranches = DeltaMinBranches, MaxBranches = DeltaMaxBranches,
            SpreadDegrees = DeltaSpreadDegrees, MinLength = DeltaMinLength, MaxLength = DeltaMaxLength, WidthShare = DeltaWidthShare,
            MinBranchSize = TributaryMinSize, SmallShare = DeltaKindShares().small, ShallowShare = DeltaKindShares().shallow, BraidedShare = DeltaKindShares().braided,
            ArmGap = DeltaArmGap,
        };

        public OxbowOptions Oxbow() => new OxbowOptions
        {
            Chance = OxbowChance, MinBendDegrees = OxbowMinBendDegrees, MinRiverSize = OxbowMinRiverSize, MaxLevel = OxbowMaxLevel,
            MinRadius = OxbowMinRadius, MaxRadius = OxbowMaxRadius, WidthShare = OxbowWidthShare, DryShare = DryOxbowShare,
        };
    }
}
