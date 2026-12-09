using System;
using System.Collections.Generic;

namespace RiverFeatures.Rivers
{
    /// <summary>Options for braided reaches (1.1, behind HierarchyConfig.BraidsEnabled). Sizes follow Rivers: size = half-width.</summary>
    public sealed class BraidOptions
    {
        /// <summary>Chance per river (after the eligibility checks) of trying a braid at all.</summary>
        public double Chance = 1.0;
        /// <summary>The stem's half-width along the whole reach must be at least this share of Rivers' maxSize.</summary>
        public double MinWidthShare = 0.6;
        /// <summary>Shortest reach (blocks along the stem); the reach is MinReach .. 1.5 x MinReach long.</summary>
        public double MinReach = 300;
        /// <summary>
        /// Steepest ground allowed, in blocks of estimated ground height per block along the reach (TerrainRules.SlopeAlong max,
        /// the hi estimate, sampled every 10 blocks): 0.02 = at most 0.2 blocks of rise per 10 blocks, i.e. a flat valley floor.
        /// Checked on the stem's centre line and on both valley lines (ValleyFlatWidth).
        /// </summary>
        public double MaxSlope = 0.02;
        /// <summary>The valley must be flat this many stem widths (2 x size) out from the stem's centre line, on both sides.</summary>
        public double ValleyFlatWidth = 2;
        public int MaxPerRiver = 1;
        /// <summary>Total channels of a braid, the stem included (the stem stays full width and counts as one).</summary>
        public int MinCount = 2, MaxCount = 4;
        /// <summary>Bar width (land between neighbouring channels, edge to edge) as a share of the stem width (2 x size).</summary>
        public double LateralMin = 0.6, LateralMax = 1.2;
        /// <summary>Least distance (blocks) from the reach to the mouth, the source, confluences, lakes and features already placed.</summary>
        public double KeepClear = 200;
        /// <summary>Least land (blocks) between a sub-channel and any river node that is not this reach's stem (own tree), and for the caller's clearance check.</summary>
        public double TreeClearance = 24;
        /// <summary>Sideways meander cap for sub-channels (RiverNet.Meander maxFrac); low, so they wander gently.</summary>
        public double MeanderFrac = 0.03;
        /// <summary>Sub-channels split off and rejoin within this many stem widths of the reach ends; the gap check skips that zone.</summary>
        public double EndZone = 1.5;
        /// <summary>Least land (blocks, edge to edge) between neighbouring channels is the sub-channel's half-width plus this (MinGap).</summary>
        public double GapMargin = 4;
    }

    /// <summary>
    /// Why braids were not placed (diagnostics for the shutdown log). Per river: the furthest stage any candidate reach got
    /// to (<see cref="RiverStage"/>). Per candidate reach: the rule that rejected it (<see cref="Rejected"/>). Plus the least
    /// slopes and the widest and longest stems seen, to tune the thresholds against real worlds. Not thread-safe: one per
    /// Plan call, then <see cref="Merge"/> under a lock.
    /// </summary>
    public sealed class BraidStats
    {
        /// <summary>Ordered: a later stage means the river got further through the checks.</summary>
        public enum Stage { Chance, StemTooShort, Dry, Narrow, NearFeature, SlopeUnknown, CentreSlope, ValleySlope, StemGap, ChannelGap, TreeGap, Clearance, Placed }
        public static readonly int StageCount = Enum.GetValues(typeof(Stage)).Length;

        public long Rivers;
        /// <summary>Per river: the furthest stage reached (Placed = braided).</summary>
        public readonly long[] RiverStage = new long[StageCount];
        /// <summary>Per candidate reach: the rule that rejected it (Placed counts accepted reaches).</summary>
        public readonly long[] Rejected = new long[StageCount];
        /// <summary>Least centre-line / valley-line slope seen on a reach that passed the width and keep-clear checks (NaN = none).</summary>
        public double MinCentreSlope = double.NaN, MinValleySlope = double.NaN;
        /// <summary>Widest stem (least size over a candidate reach) seen, and the size the width rule asks for.</summary>
        public double MaxStemSize = double.NaN, NeededSize = double.NaN;
        /// <summary>Longest main stem seen (blocks) and the length a reach needs (2 x KeepClear + reach).</summary>
        public double MaxStemLength = double.NaN, NeededLength = double.NaN;

        internal static double Min(double a, double b) => double.IsNaN(a) ? b : double.IsNaN(b) ? a : Math.Min(a, b);
        internal static double Max(double a, double b) => double.IsNaN(a) ? b : double.IsNaN(b) ? a : Math.Max(a, b);

        public void Merge(BraidStats o)
        {
            if (o == null) return;
            Rivers += o.Rivers;
            for (int k = 0; k < StageCount; k++) { RiverStage[k] += o.RiverStage[k]; Rejected[k] += o.Rejected[k]; }
            MinCentreSlope = Min(MinCentreSlope, o.MinCentreSlope); MinValleySlope = Min(MinValleySlope, o.MinValleySlope);
            MaxStemSize = Max(MaxStemSize, o.MaxStemSize); NeededSize = Max(NeededSize, o.NeededSize);
            MaxStemLength = Max(MaxStemLength, o.MaxStemLength); NeededLength = Max(NeededLength, o.NeededLength);
        }

        static string F(double v) => double.IsNaN(v) ? "-" : v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

        static string List(long[] a)
        {
            var parts = new List<string>();
            for (int k = 0; k < StageCount; k++) if (a[k] > 0) parts.Add((Stage)k + " " + a[k]);
            return parts.Count == 0 ? "none" : string.Join(", ", parts);
        }

        public override string ToString() =>
            $"rivers checked {Rivers}; furthest stage per river: {List(RiverStage)}; candidate reaches by outcome: {List(Rejected)}; " +
            $"longest stem {F(MaxStemLength)} blocks (a reach needs {F(NeededLength)}), widest reach size {F(MaxStemSize)} (needs {F(NeededSize)}), " +
            $"least slope centre {F(MinCentreSlope)} / valley {F(MinValleySlope)}";
    }

    /// <summary>
    /// Options for delta braids (1.1.0-dev.11, behind HierarchyConfig.BraidsEnabled): side channels on the delta's own reaches,
    /// its arms and the main stem between the mouth and the apex. Sizes follow Rivers: size = half-width.
    /// </summary>
    public sealed class DeltaBraidOptions
    {
        /// <summary>Chance per delta reach (each wet arm and the stem below the apex) of trying a braid.</summary>
        public double Chance = 0.5;
        /// <summary>Most braids per delta.</summary>
        public int MaxPerDelta = 2;
        /// <summary>Total channels of a braid, the arm included.</summary>
        public int MinCount = 2, MaxCount = 3;
        /// <summary>Blocks an arm's reach keeps from its sea end (24 blocks past the coast, the fade-out over the last 40); the stem keeps its coast plus its mouth fade instead.</summary>
        public double SeaKeep = 48;
        /// <summary>Blocks a reach keeps from the apex, where the arms leave the stem.</summary>
        public double ApexKeep = 48;
        /// <summary>Reach length as a share of the usable line (rolled between the two), at least MinReach and 2 x the end zone + 32.</summary>
        public double ReachMin = 0.45, ReachMax = 0.75;
        public double MinReach = 64;
        /// <summary>Bar width (land between neighbouring channels) as a share of the reach's width (2 x size).</summary>
        public double LateralMin = 0.5, LateralMax = 1.0;
        /// <summary>Least land between a side channel and its own line or another side channel is the side channel's half-width plus this.</summary>
        public double GapMargin = 4;
        /// <summary>Side channels split off and rejoin within this many reach widths of the reach ends.</summary>
        public double EndZone = 1.5;
        public double MeanderFrac = 0.03;
        /// <summary>Least land (blocks) between a side channel and any other channel (other arms, the tree, other rivers, lakes).</summary>
        public double Clearance = 16;
        /// <summary>Narrowest side channel (half-width); fewer channels are tried before the reach is given up.</summary>
        public float MinSubSize = 3;
        /// <summary>
        /// Steepest ground allowed (blocks of estimated ground height per block, TerrainRules.SlopeAlong max, hi estimate) on the
        /// reach's centre line and on the room line of every side that gets a side channel: braids only on flat deltas.
        /// </summary>
        public double MaxSlope = 0.04;
    }

    /// <summary>Why delta reaches got no braid (shutdown log). Thread-safe counters.</summary>
    public sealed class DeltaBraidStats
    {
        /// <summary>Ordered: a later reason means the reach got further through the checks.</summary>
        public enum Reason { Chance, Dry, Short, Narrow, Slope, Room, OwnGap, ChannelGap, OtherGap, Ground, Clearance, Outside, Limit, Placed }
        public static readonly int Count = Enum.GetValues(typeof(Reason)).Length;
        readonly long[] counts = new long[Count];

        public void Add(Reason r) => System.Threading.Interlocked.Increment(ref counts[(int)r]);
        public long this[Reason r] => System.Threading.Interlocked.Read(ref counts[(int)r]);
        public void Clear() { for (int k = 0; k < Count; k++) System.Threading.Interlocked.Exchange(ref counts[k], 0); }

        public override string ToString()
        {
            var parts = new List<string>();
            for (int k = 0; k < Count; k++) { long v = this[(Reason)k]; if (v > 0) parts.Add((Reason)k + " " + v); }
            return parts.Count == 0 ? "none" : string.Join(", ", parts);
        }
    }

    /// <summary>
    /// One planned braid: the stem reach (Rivers-local points, mouth side first) and the extra sub-channels (each starts at the
    /// reach's downstream end and ends at its upstream end, both ON the stem). The stem keeps its width and is one of the
    /// <see cref="Count"/> channels; <see cref="SubSize"/> = stem size / Count x 1.1.
    /// </summary>
    public sealed record BraidReach(List<P2> Reach, List<List<P2>> Channels, float StemSize, float SubSize, int Count, P2 Mid, List<int> Nodes, int Root);

    /// <summary>
    /// Braided channels (1.1): on a wide river crossing a long, flat valley floor, the stem is joined by one to three narrower
    /// side channels that split off and rejoin it, leaving bars between them. Nothing moves the river: the sub-channels are
    /// extra chains the caller adds like oxbows. Pure and deterministic (no game or Rivers types).
    /// Guards: the reach keeps <see cref="BraidOptions.KeepClear"/> from the mouth, sources, confluences, lakes and the caller's
    /// points; every sub-channel keeps subSize + GapMargin of land from the stem and from every other sub-channel (except within
    /// EndZone stem widths of the shared ends) and TreeClearance from every other node of the tree; the caller's clearance
    /// function covers other rivers and lakes. Any failure drops the whole braid at that place.
    /// </summary>
    public static class Braids
    {
        /// <summary>Least land between a sub-channel and its neighbours (stem or another sub-channel).</summary>
        public static double MinGap(float subSize, BraidOptions o) => subSize + o.GapMargin;

        /// <param name="slope">(points, edgeDistance) -&gt; steepest ground slope along the points (NaN = unknown).</param>
        /// <param name="clearance">(points, half-width) -&gt; land to other rivers, lakes and features (+inf = none near).</param>
        /// <param name="keepClear">Extra points the reach must keep KeepClear from (delta apexes, oxbows, traces); may be null.</param>
        /// <param name="exclude">Nodes a reach may not use (dry rivers); may be null.</param>
        /// <param name="rnd">Deterministic [0, 1) by salt.</param>
        public static List<BraidReach> Plan(IReadOnlyList<NetNode> nodes, Hierarchy h, float riversMaxSize, BraidOptions o,
            Func<IReadOnlyList<P2>, double, double> slope, Func<List<P2>, float, double> clearance,
            IReadOnlyList<P2> keepClear, bool[] exclude, Func<int, double> rnd, BraidStats stats = null)
        {
            var result = new List<BraidReach>();
            if (nodes == null || h == null || o == null || rnd == null || slope == null || nodes.Count == 0 || o.MaxPerRiver <= 0) return result;
            if (stats != null) stats.Rivers++;
            if (rnd(0) >= o.Chance) { if (stats != null) stats.RiverStage[(int)BraidStats.Stage.Chance]++; return result; }
            var best = BraidStats.Stage.Chance;

            // Points every reach keeps clear of: mouths, sources, confluences, lakes, the caller's features.
            var forbidden = new List<P2>();
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (n.IsLake) { forbidden.Add(n.Start); forbidden.Add(n.End); continue; }
                if (n.Parent < 0) forbidden.Add(n.Start);                       // mouth
                if (h.Children[i].Count == 0) forbidden.Add(n.End);              // source
                if (h.Children[i].Count >= 2) forbidden.Add(n.End);              // confluence
            }
            if (keepClear != null) forbidden.AddRange(keepClear);

            for (int root = 0; root < nodes.Count && result.Count < o.MaxPerRiver; root++)
            {
                if (nodes[root].Parent >= 0 || nodes[root].IsLake) continue;
                var b = PlanOnStem(nodes, h, root, riversMaxSize, o, slope, clearance, forbidden, exclude, salt => rnd(10 + 100 * result.Count + salt), stats, ref best);
                if (b != null) result.Add(b);
            }
            if (stats != null) stats.RiverStage[(int)best]++;
            return result;
        }

        static BraidReach PlanOnStem(IReadOnlyList<NetNode> nodes, Hierarchy h, int root, float riversMaxSize, BraidOptions o,
            Func<IReadOnlyList<P2>, double, double> slope, Func<List<P2>, float, double> clearance, List<P2> forbidden, bool[] exclude,
            Func<int, double> rnd, BraidStats stats, ref BraidStats.Stage best)
        {
            // The main stem from the mouth up: points (mouth first), the node of each segment, arc length at each point.
            var stemNodes = new List<int>();
            var seen = new HashSet<int>();
            for (int j = root; j >= 0 && j < nodes.Count && !nodes[j].IsLake && seen.Add(j); j = h.MainChild[j]) stemNodes.Add(j);
            if (stemNodes.Count == 0) return null;
            var pts = new List<P2> { nodes[stemNodes[0]].Start };
            var arc = new List<double> { 0 };
            foreach (int j in stemNodes) { pts.Add(nodes[j].End); arc.Add(arc[^1] + nodes[j].Length); }
            double total = arc[^1];
            double reachLen = o.MinReach * (1 + 0.5 * rnd(1));
            double first = o.KeepClear, last = total - o.KeepClear - reachLen;
            if (stats != null)
            {
                stats.MaxStemLength = BraidStats.Max(stats.MaxStemLength, total);
                stats.NeededLength = BraidStats.Max(stats.NeededLength, 2 * o.KeepClear + reachLen);
            }
            if (!(reachLen > 0) || last < first) { Furthest(ref best, BraidStats.Stage.StemTooShort); return null; }

            // Candidate starts every 40 blocks, beginning at a rolled offset (deterministic); the first that passes is kept.
            int candidates = (int)Math.Floor((last - first) / 40) + 1;
            int offset = (int)Math.Floor(rnd(2) * candidates);
            int count = Math.Clamp(o.MinCount + (int)Math.Floor(rnd(3) * (o.MaxCount - o.MinCount + 1)), Math.Max(2, o.MinCount), Math.Max(2, o.MaxCount));
            for (int c = 0; c < candidates; c++)
            {
                double s0 = first + 40 * ((c + offset) % candidates);
                var b = TryReach(nodes, stemNodes, pts, arc, s0, s0 + reachLen, count, riversMaxSize, o, slope, clearance, forbidden, exclude, rnd, out var stage, stats);
                Furthest(ref best, stage);
                if (stats != null) stats.Rejected[(int)stage]++;
                if (b != null) return b with { Root = root };
            }
            return null;
        }

        static BraidReach TryReach(IReadOnlyList<NetNode> nodes, List<int> stemNodes, List<P2> pts, List<double> arc, double s0, double s1,
            int count, float riversMaxSize, BraidOptions o, Func<IReadOnlyList<P2>, double, double> slope, Func<List<P2>, float, double> clearance,
            List<P2> forbidden, bool[] exclude, Func<int, double> rnd, out BraidStats.Stage stage, BraidStats stats = null)
        {
            // The reach polyline and its nodes. stage = the rule that rejects (Placed when accepted).
            stage = BraidStats.Stage.Dry;
            var reach = new List<P2> { At(pts, arc, s0) };
            var reachNodes = new List<int>();
            float stemSize = float.MaxValue;
            for (int k = 0; k + 1 < pts.Count; k++)
            {
                if (arc[k + 1] <= s0 || arc[k] >= s1) continue;
                int j = stemNodes[k];
                if (exclude != null && j < exclude.Length && exclude[j]) return null;
                reachNodes.Add(j);
                stemSize = Math.Min(stemSize, Math.Min(nodes[j].StartSize, nodes[j].EndSize));
                if (arc[k + 1] < s1) reach.Add(pts[k + 1]);
            }
            reach.Add(At(pts, arc, s1));
            stage = BraidStats.Stage.Narrow;
            if (stats != null && reachNodes.Count > 0)
            {
                stats.MaxStemSize = BraidStats.Max(stats.MaxStemSize, stemSize);
                stats.NeededSize = BraidStats.Max(stats.NeededSize, o.MinWidthShare * riversMaxSize);
            }
            if (reachNodes.Count == 0 || stemSize < o.MinWidthShare * riversMaxSize) return null;

            // Clear of the mouth, sources, confluences, lakes and earlier features.
            stage = BraidStats.Stage.NearFeature;
            foreach (var f in forbidden)
                if (DistToPolyline(f, reach) < o.KeepClear) return null;

            // A flat valley floor: the stem's centre line and both valley lines.
            double s = slope(reach, 0);
            stage = BraidStats.Stage.SlopeUnknown;
            if (double.IsNaN(s)) return null;
            if (stats != null) stats.MinCentreSlope = BraidStats.Min(stats.MinCentreSlope, s);
            stage = BraidStats.Stage.CentreSlope;
            if (s > o.MaxSlope) return null;
            double valley = o.ValleyFlatWidth * 2 * stemSize;
            foreach (int side in new[] { 1, -1 })
            {
                var line = Offset(reach, side * valley);
                double sv = slope(line, Math.Max(0, valley - stemSize));
                stage = BraidStats.Stage.SlopeUnknown;
                if (double.IsNaN(sv)) return null;
                if (stats != null) stats.MinValleySlope = BraidStats.Min(stats.MinValleySlope, sv);
                stage = BraidStats.Stage.ValleySlope;
                if (sv > o.MaxSlope) return null;
            }

            // Sub-channels: alternate sides (first side rolled), stacked outward; each bar o.LateralMin..Max x the stem width.
            float sub = stemSize / count * 1.1f;
            double minGap = MinGap(sub, o);
            double ramp = Math.Max(1, o.EndZone * 2 * stemSize);
            int firstSide = rnd(5) < 0.5 ? 1 : -1;
            var channels = SubChannels(pts, arc, s0, s1, count, stemSize, sub, minGap, o.LateralMin, o.LateralMax, ramp, o.MeanderFrac,
                j => j % 2 == 0 ? firstSide : -firstSide, rnd);

            // Self-crossing guard: land between every sub-channel and the stem (whole stem: the river continues past the
            // reach), every other sub-channel, and the rest of the tree.
            var a0 = reach[0]; var a1 = reach[^1];
            for (int j = 0; j < channels.Count; j++)
            {
                foreach (var p in Dense(channels[j], 4))
                {
                    bool atEnd = (p - a0).Length < ramp || (p - a1).Length < ramp;
                    for (int n = 0; n < nodes.Count; n++)
                    {
                        var nd = nodes[n];
                        double edge = RiverNet.DistToSegment(p, nd.Start, nd.End) - Math.Max(nd.StartSize, nd.EndSize) - sub;
                        bool stem = stemNodes.Contains(n);
                        if (stem) { if (!atEnd && edge < minGap) { stage = BraidStats.Stage.StemGap; return null; } }
                        else if (edge < o.TreeClearance) { stage = BraidStats.Stage.TreeGap; return null; }
                    }
                    if (atEnd) continue;
                    for (int k = 0; k < channels.Count; k++)
                        if (k != j && DistToPolyline(p, channels[k]) - 2 * sub < minGap) { stage = BraidStats.Stage.ChannelGap; return null; }
                }
                if (clearance != null && clearance(channels[j], sub) < o.TreeClearance) { stage = BraidStats.Stage.Clearance; return null; }
            }

            stage = BraidStats.Stage.Placed;

            return new BraidReach(reach, channels, stemSize, sub, count, At(pts, arc, (s0 + s1) * 0.5), reachNodes, -1);
        }

        static void Furthest(ref BraidStats.Stage best, BraidStats.Stage s) { if (s > best) best = s; }

        /// <summary>
        /// The side channels of one braid along the polyline <paramref name="pts"/> (arc lengths <paramref name="arc"/>) from
        /// s0 to s1: channel j lies on side <paramref name="sideOf"/>(j) (+1 left of travel, -1 right), stacked outward from
        /// the stem's edge with a bar of latMin..latMax x the stem width (at least minGap + 1) before it, eased in and out over
        /// <paramref name="ramp"/> blocks at both ends and wobbled gently (Meander, maxFrac). Both ends lie exactly on the
        /// polyline. rnd salts: 20 + j (bar), 40 + 10 j + salt (wobble). Pure.
        /// </summary>
        internal static List<List<P2>> SubChannels(List<P2> pts, List<double> arc, double s0, double s1, int count, float stemSize, float sub,
            double minGap, double latMin, double latMax, double ramp, double meanderFrac, Func<int, int> sideOf, Func<int, double> rnd)
        {
            double len = s1 - s0;
            var a0 = At(pts, arc, s0); var a1 = At(pts, arc, s1);
            var outer = new Dictionary<int, double> { [1] = stemSize, [-1] = stemSize };   // outer edge offset per side
            var channels = new List<List<P2>>();
            for (int j = 0; j < count - 1; j++)
            {
                int side = sideOf(j) >= 0 ? 1 : -1;
                double bar = (latMin + (latMax - latMin) * rnd(20 + j)) * 2 * stemSize;
                bar = Math.Max(bar, minGap + 1);
                double centre = outer[side] + bar + sub;
                outer[side] = centre + sub;
                int jj = j;
                var wobble = RiverNet.Meander(new P2(0, 0), new P2(len, 0), salt => rnd(40 + 10 * jj + salt), meanderFrac);
                var ch = new List<P2>();
                int steps = Math.Max(2, (int)Math.Ceiling(len / 24));
                for (int q = 0; q <= steps; q++)
                {
                    double t = q / (double)steps, a = len * t;
                    var (p, dir) = AtDir(pts, arc, s0 + a);
                    var normal = new P2(-dir.Z, dir.X);
                    double fromEnd = Math.Min(a, len - a);
                    double u = Math.Clamp(fromEnd / ramp, 0, 1), taper = u * u * (3 - 2 * u);
                    double off = q == 0 || q == steps ? 0 : side * centre * taper + WobbleAt(wobble, a);
                    ch.Add(p + normal * off);
                }
                ch[0] = a0; ch[^1] = a1;   // exactly on the stem at both ends
                channels.Add(ch);
            }
            return channels;
        }

        /// <summary>Arc length at every point of a polyline (0 at the first).</summary>
        internal static List<double> ArcOf(List<P2> pts)
        {
            var arc = new List<double>(pts.Count) { 0 };
            for (int k = 1; k < pts.Count; k++) arc.Add(arc[^1] + (pts[k] - pts[k - 1]).Length);
            return arc;
        }

        /// <summary>
        /// 1.1.0-dev.11 delta braids: one braid on a delta reach, the carved centre line of a delta arm or of the main stem
        /// between the mouth and the apex (<paramref name="line"/>, SEA END FIRST, as Rivers' carve reads it:
        /// RiversAdapter.Polyline), half-width <paramref name="size"/>. The reach keeps <paramref name="seaKeep"/> blocks
        /// from the sea end (past the coast and the channel's fade-out) and <paramref name="apexKeep"/> from the apex end. The side channels split off and rejoin the line itself; each keeps sub +
        /// GapMargin of land from its own line and from the other side channels (except where it eases in and out at the
        /// ends), <see cref="DeltaBraidOptions.Clearance"/> of land from every channel in <paramref name="others"/> (other
        /// arms, the river tree, side channels placed before) except where it still lies inside its own channel, stays on
        /// low land (<paramref name="groundOk"/>) and clear of other rivers and lakes (<paramref name="clearance"/>). Layouts
        /// tried per candidate: alternating sides from a rolled side, from the other side, then all on one side (outer arms
        /// have room only away from their neighbours). Null when no candidate fits; <paramref name="reason"/> is the furthest
        /// check reached. rnd salts: 0 chance, 1 reach length, 2 offset, 3 count, 5 first side, 20.. / 40.. SubChannels. Pure.
        /// </summary>
        public static BraidReach PlanOnDeltaLine(List<P2> line, float size, double seaKeep, double apexKeep, DeltaBraidOptions o,
            IReadOnlyList<(P2 a, P2 b, float size)> others, Func<List<P2>, bool> groundOk, Func<List<P2>, float, double> clearance,
            Func<int, double> rnd, out DeltaBraidStats.Reason reason, Func<IReadOnlyList<P2>, double, double> slope = null)
        {
            reason = DeltaBraidStats.Reason.Chance;
            if (line == null || line.Count < 2 || o == null || rnd == null || !(size > 0)) return null;
            if (rnd(0) >= o.Chance) return null;

            var arc = ArcOf(line);
            double total = arc[^1];
            double ramp = Math.Max(1, o.EndZone * 2 * size);
            double minLen = Math.Max(o.MinReach, 2 * ramp + 32);
            double first = Math.Max(0, seaKeep), last = total - Math.Max(0, apexKeep);
            double usable = last - first;
            reason = DeltaBraidStats.Reason.Short;
            if (!(usable >= minLen)) return null;

            reason = DeltaBraidStats.Reason.Narrow;
            int count = Math.Clamp(o.MinCount + (int)Math.Floor(rnd(3) * (Math.Max(o.MinCount, o.MaxCount) - o.MinCount + 1)), 2, Math.Max(2, o.MaxCount));
            float sub = size / count * 1.1f;
            while (sub < o.MinSubSize && count > 2) { count--; sub = size / count * 1.1f; }
            if (sub < o.MinSubSize) return null;
            double minGap = sub + o.GapMargin;

            double reachLen = Math.Clamp(usable * (o.ReachMin + (o.ReachMax - o.ReachMin) * rnd(1)), minLen, usable);
            int candidates = Math.Min(12, (int)Math.Floor((usable - reachLen) / 16) + 1);
            double step = candidates > 1 ? (usable - reachLen) / (candidates - 1) : 0;
            int offset = (int)Math.Floor(rnd(2) * candidates);
            int firstSide = rnd(5) < 0.5 ? 1 : -1;
            var layouts = new List<Func<int, int>> { j => j % 2 == 0 ? firstSide : -firstSide, j => j % 2 == 0 ? -firstSide : firstSide };
            if (count > 2) { layouts.Add(j => firstSide); layouts.Add(j => -firstSide); }

            var best = DeltaBraidStats.Reason.Narrow;
            for (int c = 0; c < candidates; c++)
            {
                double s0 = first + step * ((c + offset) % candidates), s1 = s0 + reachLen;
                var a0 = At(line, arc, s0); var a1 = At(line, arc, s1);
                // Only the channels near this reach matter.
                double reachR = reachLen + 2 * (size + 2 * sub + o.LateralMax * 2 * size * (count - 1)) + o.Clearance + 64;
                var mid = At(line, arc, (s0 + s1) * 0.5);
                var near = new List<(P2 a, P2 b, float size)>();
                if (others != null)
                    foreach (var ob in others)
                        if (RiverNet.DistToSegment(mid, ob.a, ob.b) < reachR) near.Add(ob);
                var reach = new List<P2> { a0 };
                for (int k = 1; k + 1 < line.Count; k++) if (arc[k] > s0 && arc[k] < s1) reach.Add(line[k]);
                reach.Add(a1);

                // Flat delta only: a gentle centre line, and flat ground out to the far edge of a side channel on every side
                // that gets one (lateral room). A layout that needs a steep side is skipped.
                bool flatPlus = true, flatMinus = true;
                if (slope != null)
                {
                    double sc = slope(reach, 0);
                    if (double.IsNaN(sc) || sc > o.MaxSlope) { if (DeltaBraidStats.Reason.Slope > best) best = DeltaBraidStats.Reason.Slope; continue; }
                    double room = size + o.LateralMax * 2 * size + 2 * sub;
                    double sp = slope(Offset(reach, room), room - size), sm = slope(Offset(reach, -room), room - size);
                    flatPlus = !double.IsNaN(sp) && sp <= o.MaxSlope;
                    flatMinus = !double.IsNaN(sm) && sm <= o.MaxSlope;
                    if (!flatPlus && !flatMinus) { if (DeltaBraidStats.Reason.Room > best) best = DeltaBraidStats.Reason.Room; continue; }
                }
                bool anyLayout = false;
                foreach (var layout in layouts)
                {
                    bool ok = true;
                    for (int j = 0; j < count - 1 && ok; j++) ok = layout(j) >= 0 ? flatPlus : flatMinus;
                    if (!ok) continue;
                    anyLayout = true;
                    var channels = SubChannels(line, arc, s0, s1, count, size, sub, minGap, o.LateralMin, o.LateralMax, ramp, o.MeanderFrac, layout, rnd);
                    var r = CheckDelta(channels, line, size, sub, minGap, ramp, a0, a1, near, o, groundOk, clearance);
                    if (r > best) best = r;
                    if (r != DeltaBraidStats.Reason.Placed) continue;
                    reason = DeltaBraidStats.Reason.Placed;
                    return new BraidReach(reach, channels, size, sub, count, mid, new List<int>(), -1);
                }
                if (!anyLayout && DeltaBraidStats.Reason.Room > best) best = DeltaBraidStats.Reason.Room;
            }
            reason = best;
            return null;
        }

        static DeltaBraidStats.Reason CheckDelta(List<List<P2>> channels, List<P2> line, float size, float sub, double minGap, double ramp,
            P2 a0, P2 a1, List<(P2 a, P2 b, float size)> near, DeltaBraidOptions o, Func<List<P2>, bool> groundOk, Func<List<P2>, float, double> clearance)
        {
            for (int j = 0; j < channels.Count; j++)
            {
                foreach (var p in Dense(channels[j], 4))
                {
                    double own = DistToPolyline(p, line);
                    bool atEnd = (p - a0).Length < ramp || (p - a1).Length < ramp;
                    if (!atEnd && own - size - sub < minGap) return DeltaBraidStats.Reason.OwnGap;
                    if (!atEnd)
                        for (int k = 0; k < channels.Count; k++)
                            if (k != j && DistToPolyline(p, channels[k]) - 2 * sub < minGap) return DeltaBraidStats.Reason.ChannelGap;
                    if (own <= size) continue;   // still inside its own channel: adds nothing next to the others
                    foreach (var ob in near)
                        if (RiverNet.DistToSegment(p, ob.a, ob.b) - ob.size - sub < o.Clearance) return DeltaBraidStats.Reason.OtherGap;
                }
            }
            foreach (var ch in channels)
                if (groundOk != null && !groundOk(ch)) return DeltaBraidStats.Reason.Ground;
            foreach (var ch in channels)
                if (clearance != null && clearance(ch, sub) < o.Clearance) return DeltaBraidStats.Reason.Clearance;
            return DeltaBraidStats.Reason.Placed;
        }

        /// <summary>Lateral wobble at distance x along a Meander path built from (0,0) to (len,0): its Z, linearly interpolated.</summary>
        static double WobbleAt(List<P2> w, double x)
        {
            for (int k = 0; k + 1 < w.Count; k++)
            {
                if (x > w[k + 1].X && k + 2 < w.Count) continue;
                double dx = w[k + 1].X - w[k].X;
                double t = dx > 1e-9 ? Math.Clamp((x - w[k].X) / dx, 0, 1) : 0;
                return w[k].Z + (w[k + 1].Z - w[k].Z) * t;
            }
            return 0;
        }

        static P2 At(List<P2> pts, List<double> arc, double s) => AtDir(pts, arc, s).p;

        static (P2 p, P2 dir) AtDir(List<P2> pts, List<double> arc, double s)
        {
            for (int k = 0; k + 1 < pts.Count; k++)
            {
                if (s > arc[k + 1] && k + 2 < pts.Count) continue;
                double l = arc[k + 1] - arc[k];
                double t = l > 1e-9 ? Math.Clamp((s - arc[k]) / l, 0, 1) : 0;
                return (pts[k] + (pts[k + 1] - pts[k]) * t, (pts[k + 1] - pts[k]).Normalized());
            }
            return (pts[^1], new P2(1, 0));
        }

        /// <summary>The polyline shifted sideways by <paramref name="d"/> (left of the direction of travel for d &gt; 0), per point.</summary>
        public static List<P2> Offset(List<P2> line, double d)
        {
            var r = new List<P2>(line.Count);
            for (int k = 0; k < line.Count; k++)
            {
                var a = line[Math.Max(0, k - 1)]; var b = line[Math.Min(line.Count - 1, k + 1)];
                var dir = (b - a).Normalized();
                r.Add(line[k] + new P2(-dir.Z, dir.X) * d);
            }
            return r;
        }

        /// <summary>Points along a polyline at most <paramref name="step"/> blocks apart (every vertex included).</summary>
        public static IEnumerable<P2> Dense(List<P2> line, double step)
        {
            if (line.Count == 0) yield break;
            yield return line[0];
            for (int k = 0; k + 1 < line.Count; k++)
            {
                int n = Math.Max(1, (int)Math.Ceiling((line[k + 1] - line[k]).Length / step));
                for (int s = 1; s <= n; s++) yield return line[k] + (line[k + 1] - line[k]) * (s / (double)n);
            }
        }

        public static double DistToPolyline(P2 p, List<P2> line)
        {
            if (line.Count == 1) return (p - line[0]).Length;
            double best = double.PositiveInfinity;
            for (int k = 0; k + 1 < line.Count; k++) best = Math.Min(best, RiverNet.DistToSegment(p, line[k], line[k + 1]));
            return best;
        }
    }
}
