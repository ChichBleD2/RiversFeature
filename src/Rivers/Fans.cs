using System;
using System.Collections.Generic;

namespace RiverFeatures.Rivers
{
    /// <summary>Options for alluvial fans (1.1, behind HierarchyConfig.FansEnabled).</summary>
    public sealed class FanOptions
    {
        /// <summary>Master switch (HierarchyConfig.FansEnabled): false = Plan returns nothing and looks at nothing.</summary>
        public bool Enabled = true;
        /// <summary>Whether dry rivers are apex sources (HierarchyConfig.FanFromDryRivers; off = only small tributary tips that carry water).</summary>
        public bool FromDryRivers = false;
        /// <summary>Chance per candidate node with a slope break of a fan.</summary>
        public double Chance = 0.5;
        /// <summary>
        /// Least mean slope of the ground upstream of the apex (blocks per block over <see cref="Window"/>), measured on the
        /// landform away from Rivers' flattened valley (TerrainModel.At with edgeDistance = MaxValleyWidth).
        /// </summary>
        public double MinUpSlope = 0.06;
        /// <summary>Steepest mean slope of the ground downstream of the apex (the plain the fan spreads on).</summary>
        public double MaxDownSlope = 0.025;
        /// <summary>Blocks sampled upstream and downstream of a candidate apex.</summary>
        public double Window = 80;
        /// <summary>Sample spacing along the node (blocks).</summary>
        public double Step = 10;
        /// <summary>Only streams up to this half-width (Rivers' size) get fans: dry rivers and small tributary tips.</summary>
        public float MaxStreamSize = 14;
        /// <summary>Least distance (blocks) from the apex to mouths, confluences, lakes and features already placed.</summary>
        public double KeepClear = 150;
        /// <summary>Least land (blocks) between a distributary and any channel or lake it does not start from.</summary>
        public double Clearance = 16;
        public int MinChannels = 2, MaxChannels = 4;
        /// <summary>Distributaries spread to +-[MinAngle..MaxAngle] degrees around the flow direction (never along it: that is the stream itself).</summary>
        public double MinAngle = 20, MaxSpread = 50, MinSpread = 35;
        /// <summary>Distributary length (blocks): MinLength + 8 per block of stream half-width, at most MaxLength.</summary>
        public double MinLength = 60, MaxLength = 200;
        public int MaxPerRiver = 2;
    }

    /// <summary>
    /// One alluvial fan: at <see cref="Apex"/> on node <see cref="Node"/> (Rivers-local), <see cref="Channels"/> dry
    /// distributaries (each a point chain starting at the apex) spread around <see cref="Flow"/> (unit, downstream).
    /// <see cref="Radius"/>: the longest distributary; <see cref="Spread"/>: the widest angle (degrees).
    /// </summary>
    public readonly record struct Fan(int Node, P2 Apex, P2 Flow, List<List<P2>> Channels, float Size, double Radius, double Spread);

    /// <summary>Why candidates did not become fans (per-reason counts for the shutdown line).</summary>
    public sealed class FanStats
    {
        public long Nodes, NotCandidate, NoTerrain, NoSlopeBreak, UpTooFlat, DownTooSteep, NearFeature, Chance, Clearance, Planned;

        public void Add(FanStats o)
        {
            if (o == null) return;
            System.Threading.Interlocked.Add(ref Nodes, o.Nodes); System.Threading.Interlocked.Add(ref NotCandidate, o.NotCandidate);
            System.Threading.Interlocked.Add(ref NoTerrain, o.NoTerrain); System.Threading.Interlocked.Add(ref NoSlopeBreak, o.NoSlopeBreak);
            System.Threading.Interlocked.Add(ref UpTooFlat, o.UpTooFlat); System.Threading.Interlocked.Add(ref DownTooSteep, o.DownTooSteep);
            System.Threading.Interlocked.Add(ref NearFeature, o.NearFeature); System.Threading.Interlocked.Add(ref Chance, o.Chance);
            System.Threading.Interlocked.Add(ref Clearance, o.Clearance); System.Threading.Interlocked.Add(ref Planned, o.Planned);
        }

        public void Reset()
        {
            Nodes = NotCandidate = NoTerrain = NoSlopeBreak = UpTooFlat = DownTooSteep = NearFeature = Chance = Clearance = Planned = 0;
        }

        public string Report() =>
            $"nodes looked at {Nodes}: not a dry river or small tributary tip {NotCandidate}, no terrain estimate {NoTerrain}, too short for the slope windows {NoSlopeBreak}, "
            + $"upstream ground too flat {UpTooFlat}, downstream ground too steep {DownTooSteep}, too near a mouth/confluence/lake/feature {NearFeature}, "
            + $"chance roll {Chance}, distributaries not clear of other channels {Clearance}, planned {Planned}";
    }

    /// <summary>
    /// Alluvial fans (1.1). Where a small stream leaves steep ground for a flat plain, it drops its load and spreads: a cone of
    /// gravel and sand crossed by a few dry, shallow distributaries. Rivers flattens the ground next to its channels (the
    /// valley), so the slope break is measured on the landform AWAY from the valley (the caller's groundAt, TerrainModel.At
    /// with edgeDistance = MaxValleyWidth): the apex is the sample along the node where the ground upstream falls by at least
    /// MinUpSlope and the ground downstream by at most MaxDownSlope, with the largest difference. Pure and deterministic.
    /// </summary>
    public static class Fans
    {
        /// <summary>
        /// The apex on a node: walks its carved path (<paramref name="path"/>, downstream end first) every Step blocks and
        /// compares the ground Window blocks upstream and downstream. Returns false (with the reason in <paramref name="why"/>)
        /// when there is no slope break.
        /// </summary>
        public static bool FindApex(IReadOnlyList<P2> path, FanOptions o, Func<P2, double> groundAt, out P2 apex, out P2 flow, out double up, out double down, out string why)
        {
            apex = default; flow = default; up = down = double.NaN; why = "short";
            if (path == null || path.Count < 2 || groundAt == null) return false;
            var cum = new double[path.Count];
            for (int i = 1; i < path.Count; i++) cum[i] = cum[i - 1] + (path[i] - path[i - 1]).Length;
            double total = cum[^1];
            if (total < 2 * o.Window + o.Step) return false;
            P2 At(double s)
            {
                s = Math.Clamp(s, 0, total);
                for (int i = 0; i < path.Count - 1; i++)
                    if (s <= cum[i + 1] || i == path.Count - 2)
                    {
                        double len = cum[i + 1] - cum[i];
                        return len < 1e-9 ? path[i] : path[i] + (path[i + 1] - path[i]) * ((s - cum[i]) / len);
                    }
                return path[^1];
            }
            double bestScore = double.NegativeInfinity, bestUp = double.NaN, bestDown = double.NaN;
            bool anyUp = false, anyTerrain = false;
            for (double s = o.Window; s <= total - o.Window + 1e-9; s += o.Step)
            {
                double g = groundAt(At(s)), gUp = groundAt(At(s + o.Window)), gDown = groundAt(At(s - o.Window));
                if (double.IsNaN(g) || double.IsNaN(gUp) || double.IsNaN(gDown)) continue;
                anyTerrain = true;
                double su = (gUp - g) / o.Window, sd = Math.Abs(g - gDown) / o.Window;
                if (su < o.MinUpSlope) continue;
                anyUp = true;
                if (sd > o.MaxDownSlope) continue;
                double score = su - sd;
                if (score > bestScore) { bestScore = score; apex = At(s); bestUp = su; bestDown = sd; flow = (At(s - o.Step) - At(s)).Normalized(); }
            }
            up = bestUp; down = bestDown;
            if (!anyTerrain) { why = "terrain"; return false; }
            if (!anyUp) { why = "up"; return false; }
            if (double.IsNaN(bestUp)) { why = "down"; return false; }
            if (flow.Length < 1e-9) { why = "short"; return false; }
            why = null;
            return true;
        }

        /// <summary>
        /// Distributaries from <paramref name="apex"/> around <paramref name="flow"/>: <paramref name="count"/> chains at
        /// angles alternating left and right between MinAngle and <paramref name="spread"/> degrees, gently meandered.
        /// </summary>
        public static List<List<P2>> Distributaries(P2 apex, P2 flow, int count, double spread, double length, FanOptions o, Func<int, double> rnd)
        {
            var list = new List<List<P2>>();
            count = Math.Clamp(count, 1, 8);
            int left = (count + 1) / 2, right = count / 2;
            for (int k = 0; k < count; k++)
            {
                int side = k % 2 == 0 ? 1 : -1;
                int idx = k / 2, onSide = side > 0 ? left : right;
                double mag = onSide <= 1 ? spread : spread - (spread - o.MinAngle) * idx / (onSide - 1);
                double deg = side * mag;
                double a = deg * Math.PI / 180;
                double cos = Math.Cos(a), sin = Math.Sin(a);
                var dir = new P2(flow.X * cos - flow.Z * sin, flow.X * sin + flow.Z * cos);
                double len = length * (0.8 + 0.2 * rnd(30 + k));
                var end = apex + dir * len;
                var chain = RiverNet.Meander(apex, end, salt => rnd(100 + 10 * k + salt), 0.08);
                list.Add(chain);
            }
            return list;
        }

        /// <param name="pathOf">node -&gt; its carved path (downstream end first); null = Start -&gt; End.</param>
        /// <param name="groundAt">Rivers-local point -&gt; landform ground height away from the valley (NaN = unknown).</param>
        /// <param name="keepClear">Points the apex keeps KeepClear from (features already placed).</param>
        /// <param name="clear">(distributary chain beyond the apex, half-width, apex) -&gt; least land to other channels and lakes (the stream itself is exempt at the apex).</param>
        /// <param name="rnd">(node, salt) -&gt; deterministic [0, 1).</param>
        public static List<Fan> Plan(IReadOnlyList<NetNode> nodes, Hierarchy h, bool[] dry, FanOptions o, Func<int, IReadOnlyList<P2>> pathOf,
            Func<P2, double> groundAt, IReadOnlyList<P2> keepClear, Func<List<P2>, float, P2, double> clear, Func<int, int, double> rnd, FanStats stats = null)
        {
            var result = new List<Fan>();
            stats ??= new FanStats();
            if (nodes == null || h == null || o == null || rnd == null || !o.Enabled || o.MaxPerRiver <= 0 || o.Chance <= 0) return result;
            var forbidden = new List<P2>();
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (n.IsLake) { forbidden.Add(n.Start); forbidden.Add(n.End); continue; }
                if (n.Parent < 0) forbidden.Add(n.Start);                 // mouth
                if (h.Children[i].Count >= 2) forbidden.Add(n.End);        // confluence
            }
            if (keepClear != null) forbidden.AddRange(keepClear);
            for (int i = 0; i < nodes.Count && result.Count < o.MaxPerRiver; i++)
            {
                var n = nodes[i];
                stats.Nodes++;
                bool isDry = dry != null && i < dry.Length && dry[i];
                bool tip = n.Parent >= 0 && h.Children[i].Count == 0;
                if (n.IsLake || (isDry && !o.FromDryRivers) || !(isDry || tip) || Math.Max(n.StartSize, n.EndSize) > o.MaxStreamSize) { stats.NotCandidate++; continue; }
                var path = pathOf?.Invoke(i) ?? new List<P2> { n.Start, n.End };
                if (!FindApex(path, o, groundAt, out var apex, out var flow, out _, out _, out string why))
                {
                    if (why == "terrain") stats.NoTerrain++; else if (why == "up") stats.UpTooFlat++; else if (why == "down") stats.DownTooSteep++; else stats.NoSlopeBreak++;
                    continue;
                }
                bool near = false;
                foreach (var f in forbidden) if ((f - apex).Length < o.KeepClear) { near = true; break; }
                if (near) { stats.NearFeature++; continue; }
                if (rnd(i, 1) >= o.Chance) { stats.Chance++; continue; }
                float size = Math.Clamp(Math.Min(n.StartSize, n.EndSize) * 0.5f, 2f, 6f);
                int count = o.MinChannels + (int)Math.Floor((o.MaxChannels - o.MinChannels + 1) * rnd(i, 2));
                count = Math.Clamp(count, o.MinChannels, o.MaxChannels);
                double spread = o.MinSpread + (o.MaxSpread - o.MinSpread) * rnd(i, 3);
                double length = Math.Clamp(o.MinLength + 8 * Math.Max(n.StartSize, n.EndSize), o.MinLength, o.MaxLength);
                var chans = Distributaries(apex, flow, count, spread, length, o, salt => rnd(i, 10 + salt));
                if (clear != null)
                {
                    bool ok = true;
                    double skip = Math.Max(n.StartSize, n.EndSize) + size + 12;    // leave the join with the stream itself
                    foreach (var ch in chans)
                    {
                        var beyond = Beyond(ch, apex, skip);
                        if (beyond.Count >= 2 && clear(beyond, size, apex) < o.Clearance) { ok = false; break; }
                    }
                    if (ok)
                        for (int a = 0; a < chans.Count && ok; a++)
                            for (int b = a + 1; b < chans.Count; b++)
                                if ((chans[a][^1] - chans[b][^1]).Length < 2 * size + o.Clearance) { ok = false; break; }
                    if (!ok) { stats.Clearance++; continue; }
                }
                double radius = 0;
                foreach (var ch in chans) foreach (var p in ch) radius = Math.Max(radius, (p - apex).Length);
                result.Add(new Fan(i, apex, flow, chans, size, radius, spread));
                stats.Planned++;
                forbidden.Add(apex);
            }
            return result;
        }

        /// <summary>The part of a chain more than <paramref name="skip"/> blocks from <paramref name="apex"/>.</summary>
        public static List<P2> Beyond(List<P2> chain, P2 apex, double skip)
        {
            var list = new List<P2>();
            foreach (var p in chain) if ((p - apex).Length >= skip) list.Add(p);
            return list;
        }
    }
}
