using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace RiverFeatures
{
    /// <summary>
    /// Where River Features placed things this session, for /rffind (flight test 10: "I can't find deltas or swamps").
    /// Deltas and oxbows are logged when Rivers builds a region's network (positions known before the chunks exist);
    /// swamps when a chunk column with at least 64 swamp columns is generated. Bounded (oldest dropped past 50000).
    /// </summary>
    public static class FeatureLog
    {
        public readonly record struct Entry(int X, int Z, string Kind);
        static readonly ConcurrentQueue<Entry> entries = new ConcurrentQueue<Entry>();

        public static void Add(double x, double z, string kind)
        {
            entries.Enqueue(new Entry((int)Math.Round(x), (int)Math.Round(z), kind));
            while (entries.Count > 50000 && entries.TryDequeue(out _)) { }
        }

        static readonly ConcurrentDictionary<(string, int, int), byte> cells = new ConcurrentDictionary<(string, int, int), byte>();

        /// <summary>Adds an entry unless this kind already has one in the same cell (one entry per lake that spans chunks).</summary>
        public static void AddOncePerCell(double x, double z, string kind, int cell)
        {
            var key = (kind, (int)Math.Floor(x / cell), (int)Math.Floor(z / cell));
            if (cells.TryAdd(key, 0)) Add(x, z, kind);
        }

        public static void Clear() { while (entries.TryDequeue(out _)) { } cells.Clear(); }

        /// <summary>
        /// Whether an entry kind answers a query (pure): the kind starts with the query, or every dash-separated word of the
        /// query is one of the kind's words. Deltas are logged as "delta-&lt;shape&gt;-&lt;look&gt;", so "delta", "delta-shallow",
        /// "delta-marshy" and "delta-shallow-marshy" all find a shallow marshy delta.
        /// </summary>
        public static bool Matches(string kind, string query)
        {
            if (string.IsNullOrEmpty(query)) return true;
            if (kind.StartsWith(query, StringComparison.Ordinal)) return true;
            var words = kind.Split('-');
            foreach (var q in query.Split('-', StringSplitOptions.RemoveEmptyEntries))
                if (Array.IndexOf(words, q) < 0) return false;
            return true;
        }

        /// <summary>Query aliases (pure): plurals and other spellings people type.</summary>
        public static string Normalize(string kind)
        {
            kind = (kind ?? "delta").Trim().ToLowerInvariant();
            switch (kind)
            {
                case "river-dry": case "dryriver": case "wadi": return "dry-river";
                case "lakes": return "lake";
                case "source-lake": case "sourcelake": return "lake-source";
                // 1.3.0-dev.1: headwater lakes ("lake-headwater-<shape>", "-dual" with a second outlet) and plain source tips.
                case "headwater": case "headwaters": case "headwater-lake": case "headwater-lakes": case "headwaterlake": return "lake-headwater";
                case "dual": case "dual-outlet": case "dual-outlets": case "headwater-dual": return "lake-headwater-dual";
                case "source-tips": case "sourcetip": case "tip": case "tips": return "source-tip";
                case "deltas": return "delta";
                case "traces": case "past": return "trace";
                case "oxbows": return "oxbow";
                case "swamps": case "marsh": return "swamp";
                case "marsh-delta": case "swampy": return "delta-marshy";
                case "dry-delta": return "delta-dry";
                case "fans": case "alluvial-fan": case "alluvialfan": return "fan";
                // 1.1.0-dev.23: "/rffind braids" found nothing because braids are logged as "braid".
                case "braids": case "braid-channel": case "braid-channels": case "braided-channel": case "braided-channels": return "braid";
                case "rapid": return "rapids";
                case "braided-delta": case "braided-deltas": return "delta-braided";
                default: return kind;
            }
        }

        /// <summary>Every kind logged this session with its count, for /rffind kinds.</summary>
        public static string KindsSummary()
        {
            var groups = entries.GroupBy(e => e.Kind).OrderBy(g => g.Key).Select(g => g.Key + " " + g.Count()).ToList();
            return groups.Count == 0 ? "nothing logged yet" : string.Join(", ", groups);
        }

        const string KindsHelp = "river [all] [minBlocks] [maxBlocks] (by main-stem length, rivers within 24000 blocks of you; no numbers = the longest; all = the whole session), river [all] area <min> [max] (whole-river channel area in blocks², e.g. 250k or 1.5m), river [all] width <min> [max] (widest channel in blocks), river largest | smallest (by area), river help, lake (source lakes; plain lakes are deferred in 1.0.0), lake-source (-oval, -finger, -winding, -lobed, -teardrop), headwater (headwater lakes; dual = only those with a second outlet), source-tip (sources left as Rivers' plain tip that tapers to 1 block; source-tip-trimmed = cut back on steep ground, ends blunt), delta (shape: small, carving, shallow, braided; look: sandy, marshy, overgrown, dry, intermittent, rocky; e.g. delta-marshy, delta-shallow-dry), oxbow, oxbow-dry, dry-river, trace (-channel, -backwater, -pocket), swamp, braid, rapids, fan, river-sandy, river-mixed and river-rocky (1.1, experimental, only when enabled); '/rffind kinds' lists what was logged";
        /// <summary>
        /// 1.1.0-dev.12: the /rffind reply when nothing of <paramref name="kind"/> was logged. For braids it says why when they
        /// are off (BraidsEnabled false in the config file): no braid is made or logged until it is switched on. Pure.
        /// </summary>
        public static string NoHits(string kind, bool braidsEnabled)
        {
            string s = "No '" + kind + "' logged this session (kinds: " + KindsHelp + "). Explore or restart to log new regions.";
            if (kind != null && kind.StartsWith("braid", StringComparison.OrdinalIgnoreCase))
                s += braidsEnabled
                    ? " Braids are on (BraidsEnabled): they form only over low, flat ground (BraidFlatSlope, BraidMaxRise) on rivers and in deltas, in newly generated regions; the server log's '1.1 braided channels' line at shutdown lists why stretches were left out."
                    : " Braids are OFF: set BraidsEnabled to true in ModConfig/riverfeatures-rivers.json (or the Config lib page), restart and explore new regions.";
            return s;
        }

        public static void Register(ICoreServerAPI api)
        {
            api.ChatCommands.Create("rffind")
                .WithDescription("River Features: the nearest source lakes, deltas (by shape or look), oxbows, dry rivers, traces of the past or swamps placed this session; '/rffind river [min] [max]' finds rivers by main-stem length, '/rffind river area|width <min> [max]' and '/rffind river largest|smallest' by size (area in blocks², width in blocks). '/rffind kinds' lists the kinds logged.")
                .RequiresPrivilege(Privilege.controlserver)
                .RequiresPlayer()
                .WithArgs(api.ChatCommands.Parsers.OptionalWord("kind"), api.ChatCommands.Parsers.OptionalWord("min"), api.ChatCommands.Parsers.OptionalWord("max"), api.ChatCommands.Parsers.OptionalWord("extra"), api.ChatCommands.Parsers.OptionalWord("more"))
                .HandleWith(args =>
                {
                    try
                    {
                        string kind = Normalize(args[0] as string);
                        if (kind == "kinds" || kind == "list") return TextCommandResult.Success("Logged this session: " + KindsSummary() + "; rivers " + RiverLog.Count + ".\nQueries: " + KindsHelp + ".");
                        var at = args.Caller.Player.Entity.Pos.AsBlockPos;
                        if (kind == "river" || kind == "rivers")
                        {
                            // /rffind river [min] [max]: rivers by main-stem length (blocks), longest first or nearest in range.
                            // Rivers near the player by default; '/rffind river all [min] [max]' covers the whole session.
                            var words = new System.Collections.Generic.List<string>();
                            for (int k = 1; k <= 4; k++) if (args[k] is string w && !string.IsNullOrWhiteSpace(w)) words.Add(w.Trim());
                            bool everywhere = words.Count > 0 && string.Equals(words[0], "all", StringComparison.OrdinalIgnoreCase);
                            if (everywhere) words.RemoveAt(0);
                            string a1 = words.Count > 0 ? words[0] : null, a2 = words.Count > 1 ? words[1] : null;
                            if (a1 != null && (a1.Equals("help", StringComparison.OrdinalIgnoreCase) || a1 == "?")) return TextCommandResult.Success(RiverLog.Usage);
                            // 1.3.0-dev.3: rivers by size (area in blocks², widest channel in blocks, largest / smallest by area).
                            var sq = RiverLog.ParseSizeQuery(a1);
                            if (sq != null)
                            {
                                long? smin = null, smax = null;
                                if ((sq == RiverLog.SizeQuery.Area || sq == RiverLog.SizeQuery.Width)
                                    && !RiverLog.TryParseSizeRange(a2, words.Count > 2 ? words[2] : null, out smin, out smax, out string serr))
                                    return TextCommandResult.Error(serr + ".\n" + RiverLog.Usage);
                                return TextCommandResult.Success(RiverLog.SizeReply(RiverLog.All(), sq.Value, smin, smax, at.X, at.Z,
                                    api.WorldManager.MapSizeX / 2, api.WorldManager.MapSizeZ / 2, everywhere));
                            }
                            if (!RiverLog.TryParseRange(a1, a2, out int? min, out int? max, out string err))
                                return TextCommandResult.Error(err + ".\n" + RiverLog.Usage);
                            return TextCommandResult.Success(RiverLog.Reply(RiverLog.All(), min, max, at.X, at.Z,
                                api.WorldManager.MapSizeX / 2, api.WorldManager.MapSizeZ / 2, everywhere));
                        }
                        var hits = entries.Where(e => Matches(e.Kind, kind))
                            .Select(e => (e, d: Math.Sqrt((double)(e.X - at.X) * (e.X - at.X) + (double)(e.Z - at.Z) * (e.Z - at.Z))))
                            .OrderBy(t => t.d).Take(8).ToList();
                        int total = entries.Count(e => Matches(e.Kind, kind));
                        if (hits.Count == 0) return TextCommandResult.Success(NoHits(kind, Rivers.RiverHierarchySystem.BraidsConfigured));
                        int ox = api.WorldManager.MapSizeX / 2, oz = api.WorldManager.MapSizeZ / 2; // the HUD shows positions relative to the map centre
                        var sb = new StringBuilder().Append(total).Append(" '").Append(kind).Append("' this session; nearest (absolute X,Z, then map X,Z as the HUD shows):\n");
                        foreach (var (e, d) in hits)
                            sb.Append(e.Kind).Append(" at ").Append(e.X).Append(',').Append(e.Z)
                              .Append(" (map ").Append(e.X - ox).Append(", ").Append(e.Z - oz).Append("), ").Append((int)d).Append(" blocks away\n");
                        return TextCommandResult.Success(sb.ToString());
                    }
                    catch (Exception ex) { return TextCommandResult.Error("rffind failed: " + ex.Message); }
                });
        }
    }
}
