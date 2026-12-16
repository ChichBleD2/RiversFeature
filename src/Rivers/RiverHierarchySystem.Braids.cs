using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace RiverFeatures.Rivers
{
    /// <summary>
    /// 1.1.0-dev.16: braided channels (BraidNet, Layer A) placed on the river: on main stems and large tributaries over flat,
    /// low ground, and over deltas (the stem below the apex and every wet arm; a Braided delta on all of them, and on the
    /// stem further up past its apex). Layer B: each side channel is one linked chain whose nodes carry their own widths, its
    /// bed capped 1 or 2 blocks under the water (Rapids.BedCap) by the dry-channel hook. Layer C: BraidZones (bars with low
    /// plants between the channels). Nothing here moves or resizes a Rivers node of the parent.
    /// </summary>
    public partial class RiverHierarchySystem
    {
        static long statBraidCrossLinks, statBraids, statBraidChannels, statBraidNoTerrain, statBraidOutside, statDeltaBraids, statDeltaBraidChannels;
        static readonly BraidNetStats braidStats = new BraidNetStats(), deltaBraidStats = new BraidNetStats();
        static volatile bool braidsOff;

        /// <summary>The carved centre line of consecutive nodes (RiversAdapter.Polyline of each, joined; shared joints once).</summary>
        static List<P2> CarvedLine(IList nodes, IEnumerable<int> idx)
        {
            var (line, _) = CarvedLineSized(nodes, null, idx);
            return line;
        }

        /// <summary>The carved centre line of consecutive nodes with the half-width at each point (each node's start to end size
        /// along its own points; sizes 0 when <paramref name="net"/> is null).</summary>
        static (List<P2> line, List<float> sizes) CarvedLineSized(IList nodes, List<NetNode> net, IEnumerable<int> idx)
        {
            var line = new List<P2>(); var sizes = new List<float>();
            foreach (int k in idx)
            {
                var pl = rv.Polyline(nodes[k]);
                var arc = BraidNet.ArcOf(pl);
                float s0 = net != null && k < net.Count ? net[k].StartSize : 0, s1 = net != null && k < net.Count ? net[k].EndSize : 0;
                for (int q = 0; q < pl.Count; q++)
                {
                    var p = pl[q];
                    if (line.Count > 0 && (p - line[^1]).Length <= 1e-6) continue;
                    double t = arc[^1] > 1e-9 ? arc[q] / arc[^1] : 0;
                    line.Add(p); sizes.Add((float)(s0 + (s1 - s0) * t));
                }
            }
            return (line, sizes);
        }

        /// <summary>Arc length along <paramref name="line"/> of the point on it nearest to <paramref name="p"/>.</summary>
        static double ArcNear(List<P2> line, P2 p)
        {
            var arc = BraidNet.ArcOf(line);
            double best = double.MaxValue, at = 0;
            for (int k = 0; k + 1 < line.Count; k++)
            {
                double d = RiverNet.DistToSegment(p, line[k], line[k + 1]);
                if (d >= best) continue;
                best = d;
                var ab = line[k + 1] - line[k]; double l = ab.Length;
                at = arc[k] + (l > 1e-9 ? Math.Clamp(P2.Dot(p - line[k], ab) / (l * l), 0, 1) * l : 0);
            }
            return at;
        }

        /// <summary>Least land from a channel to other rivers' channels and to lakes in the region (Rivers' own index).</summary>
        static double BraidClearance(object river, List<P2> pts, float size, float riversMax)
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

        /// <summary>Ground check for side channels: every point on land (the shoreline test deltas use) and no bank higher than
        /// <paramref name="maxRise"/> above the sea (0 = no height limit).</summary>
        static Func<List<P2>, bool> BraidGround(Func<P2, double> shore, TerrainModel model, P2 origin, double maxRise)
            => pts => (shore == null || BraidNet.Dense(pts, 8).All(q => shore(q) < cfg.DeltaShoreDepth))
                && !(model != null && maxRise > 0 && TooHigh(pts, model, origin, maxRise));

        static Func<IReadOnlyList<P2>, double, double> BraidSlope(TerrainModel model, P2 origin)
            => (pts, edge) => TerrainRules.SlopeAlong(pts, model, origin, edge, out _, out double mean) ? mean : double.NaN;   // 1.1.0-dev.18: mean, not the single steepest step (in dev.17 every slot failed Slope or Room)

        /// <summary>
        /// Adds planned braids to the river: each side channel one linked chain (downstream end first, as Rivers' nodes), every
        /// node with its own start and end width, the given bed cap and speed; its pieces join <paramref name="pieces"/> (delta
        /// banks and depth clamp; null outside deltas) and <paramref name="placed"/>. Registers the bars for the chunk pass.
        /// Returns the side channels added.
        /// </summary>
        static int AddBraidSets(object river, IList nodes, List<BraidSet> sets, float speed, DryChannels.Info info, P2 origin,
            List<(P2 a, P2 b, float size)> pieces, List<(P2 a, P2 b, float size)> placed)
        {
            int added = 0;
            var o0 = origin;
            List<(double, double)> World(List<P2> pts) => pts.Select(p => (o0.X + p.X, o0.Z + p.Z)).ToList();
            foreach (var b in sets)
            {
                var zone = new BraidZone();
                zone.AddChannel(World(b.Reach), b.ParentSize);
                foreach (var ch in b.Channels.Concat(b.Links))
                {
                    int before = nodes.Count;
                    rv.AddChain(river, ch.Points, ch.HalfWidths[0], seed, speed);
                    for (int k = before, q = 0; k < nodes.Count; k++, q++)
                    {
                        rv.NodeStartSize.SetValue(nodes[k], ch.HalfWidths[Math.Min(q, ch.HalfWidths.Count - 1)]);
                        rv.NodeEndSize.SetValue(nodes[k], ch.HalfWidths[Math.Min(q + 1, ch.HalfWidths.Count - 1)]);
                        if (info != null) DryChannels.Register(nodes[k], info);
                    }
                    for (int k = 0; k + 1 < ch.Points.Count; k++)
                    {
                        float s = Math.Max(ch.HalfWidths[k], ch.HalfWidths[k + 1]);
                        pieces?.Add((ch.Points[k], ch.Points[k + 1], s));
                        placed?.Add((ch.Points[k], ch.Points[k + 1], s));
                    }
                    zone.AddChannel(World(ch.Points), ch.HalfWidths.Select(w => (double)w).ToList());
                    if (ch.FlowShare == 0) CountOnce(ref statBraidCrossLinks); else added++;   // 1.1.0-dev.24: cross-links counted apart
                }
                BraidZones.Add(origin.X + b.Mid.X, origin.Z + b.Mid.Z, zone);
                LogOnce(origin.X + b.Mid.X, origin.Z + b.Mid.Z, "braid");
            }
            return added;
        }

        /// <summary>Every carved piece of the river tree near a box (Rivers-local), with its node, for obstacle lists.</summary>
        static List<(P2 a, P2 b, float size, int node)> TreePieces(IList nodes, List<NetNode> net, P2 lo, P2 hi, double pad)
        {
            var list = new List<(P2, P2, float, int)>();
            for (int j = 0; j < net.Count && j < nodes.Count; j++)
            {
                var n = net[j];
                if (Math.Max(n.Start.X, n.End.X) < lo.X - pad || Math.Min(n.Start.X, n.End.X) > hi.X + pad
                    || Math.Max(n.Start.Z, n.End.Z) < lo.Z - pad || Math.Min(n.Start.Z, n.End.Z) > hi.Z + pad) continue;
                var pl = rv.Polyline(nodes[j]);
                float s = Math.Max(n.StartSize, n.EndSize);
                for (int k = 0; k + 1 < pl.Count; k++) list.Add((pl[k], pl[k + 1], s, j));
            }
            return list;
        }

        static (P2 lo, P2 hi) Box(IEnumerable<P2> pts)
        {
            double x0 = double.MaxValue, z0 = double.MaxValue, x1 = double.MinValue, z1 = double.MinValue;
            foreach (var p in pts) { x0 = Math.Min(x0, p.X); z0 = Math.Min(z0, p.Z); x1 = Math.Max(x1, p.X); z1 = Math.Max(z1, p.Z); }
            return (new P2(x0, z0), new P2(x1, z1));
        }

        /// <summary>
        /// Braids over one delta (1.1.0-dev.16): its wet arms and its stem from the coast (past the mouth fade) up to the apex;
        /// a Braided delta braids every one of them (chance 1) and its stem on past the apex by BraidedApexReach x the
        /// coast-to-apex distance, so its braided zone starts further up the river; the other kinds braid with
        /// BraidDeltaChance per slot. Shallow and Braided deltas give their side channels 1 block of water, carving deltas 1
        /// or 2. Side channels join the delta's pieces (banks, depth clamp, obstacles). Returns the point on the stem past which
        /// main-stem braids may start (Rivers-local), or null when the stem could not be read.
        /// </summary>
        static P2? AddDeltaBraids(object river, IList nodes, List<NetNode> net, Hierarchy h, int mouth, List<DeltaArm> arms, DeltaKind kind,
            bool stemOk, P2 apex, P2? coast, TerrainModel model, GameTerrain gt, P2 origin, float riversMax, object loaded,
            Func<P2, bool> inside, List<(P2 a, P2 b, float size)> pieces, long mx, long mz, List<(P2 a, P2 b, float size)> links = null)
        {
            P2? stemFrom = null;
            try
            {
                if (model == null) return null;   // no terrain estimate: the flat-ground check cannot run
                bool braided = kind == DeltaKind.Braided;
                var o = cfg.BraidNet(braided ? 1.0 : cfg.BraidDeltaChance, delta: true);
                var o0 = origin;
                var ground = BraidGround(ShoreDepth(gt, model, o0), model, o0, cfg.DeltaMaxRise);
                // 1.3.0-dev.2: a delta braid's side channel keeps its carved width on land (it rejoins its arm above the mouth).
                o.CoastOk = InlandGuard(gt != null && gt.HasOcean ? ShoreDepth(gt, model, o0) : null, 0, CoastStat.DeltaBraid);
                var slope = braided ? null : BraidSlope(model, o0);   // 1.1.0-dev.18: a Braided delta is flat by design (DeltaMaxRise checks its ground)
                Func<List<P2>, float, double> clear = (pts, s) => BraidClearance(river, pts, s, riversMax);

                // The stem (mouth upward, as carved).
                var stemNodes = new List<int>();
                for (int j = mouth, k = 0; j >= 0 && k < 32 && !net[j].IsLake; j = h.MainChild[j], k++) stemNodes.Add(j);
                var (stem, stemSizes) = CarvedLineSized(nodes, net, stemNodes);
                double apexArc = stem.Count >= 2 ? ArcNear(stem, apex) : 0;
                double coastArc = stem.Count >= 2 && coast != null ? ArcNear(stem, coast.Value) : double.NaN;
                double ext = braided && !double.IsNaN(coastArc) ? cfg.BraidedApexReach * Math.Max(0, apexArc - coastArc) : 0;
                double stemEnd = apexArc + ext;
                if (stem.Count >= 2) stemFrom = BraidNet.At(stem, BraidNet.ArcOf(stem), stemEnd + 64);

                var reaches = new List<(List<P2> line, List<float> sizes, float speed, bool shallow, double downKeep, double upKeep, int arm)>();
                for (int a = 0; a < arms.Count; a++)
                {
                    var arm = arms[a];
                    if (arm.End <= arm.First) continue;
                    if (arm.Dry) { if (!repeatBuild) deltaBraidStats.Add(BraidNetStats.Reason.Dry); continue; }
                    var line = CarvedLine(nodes, Enumerable.Range(arm.First, arm.End - arm.First));
                    reaches.Add((line, line.Select(_ => arm.Size).ToList(), arm.Speed, arm.Shallow || braided, 24, 32, a));
                }
                if (stemOk && stem.Count >= 2 && !double.IsNaN(coastArc))
                {
                    float speed = 1f;
                    try { speed = Convert.ToSingle(rv.NodeSpeed.GetValue(nodes[mouth])); } catch (Exception) { }
                    double total = BraidNet.ArcOf(stem)[^1];
                    reaches.Add((stem, stemSizes, speed, kind == DeltaKind.Shallow || braided,
                        coastArc + 0.67 * Math.Max(8, cfg.MouthFadeBlocks) + 16, Math.Max(0, total - stemEnd), -1));
                }
                if (reaches.Count == 0) return stemFrom;

                var (lo, hi) = Box(reaches.SelectMany(r => r.line));
                var tree = TreePieces(nodes, net, lo, hi, 300);
                var stemSet = new HashSet<int>(stemNodes);
                var armPieces = new List<(P2 a, P2 b, float size, int arm)>();
                for (int a = 0; a < arms.Count; a++)
                    if (arms[a].End > arms[a].First)
                    {
                        var dl = CarvedLine(nodes, Enumerable.Range(arms[a].First, arms[a].End - arms[a].First));
                        for (int k = 0; k + 1 < dl.Count; k++) armPieces.Add((dl[k], dl[k + 1], arms[a].Size, a));
                    }
                var placed = new List<(P2 a, P2 b, float size)>();
                for (int ri = 0; ri < reaches.Count; ri++)
                {
                    var r = reaches[ri];
                    var others = new List<(P2 a, P2 b, float size)>(placed);
                    foreach (var t in tree) if (r.arm >= 0 || !stemSet.Contains(t.node)) others.Add((t.a, t.b, t.size));
                    foreach (var ap in armPieces) if (ap.arm != r.arm) others.Add((ap.a, ap.b, ap.size));
                    if (links != null) others.AddRange(links);   // 1.1.0-dev.20: no side channel across a Braided cross-link
                    int salt0 = 1800 + 50 * (r.arm >= 0 ? r.arm : 9);
                    var sets = BraidNet.PlanLine(r.line, r.sizes, r.downKeep, r.upKeep, o, others, ground, clear, slope,
                        salt => RiverNet.Hash01(seed, mx, mz, salt0 + salt), reason => { if (!repeatBuild) deltaBraidStats.Add(reason); });
                    var keep = new List<BraidSet>();
                    foreach (var b in sets)
                        if (b.Channels.Concat(b.Links).All(ch => ch.Points.All(inside))) keep.Add(b);
                        else if (!repeatBuild) deltaBraidStats.Add(BraidNetStats.Reason.Outside);
                    if (keep.Count == 0) continue;
                    int depth = r.shallow ? 1 : RiverNet.Hash01(seed, mx, mz, salt0 + 49) < 0.5 ? 1 : 2;
                    var info = dryOn ? new DryChannels.Info { Cap = BedBankCap(loaded, depth) } : null;
                    int n = AddBraidSets(river, nodes, keep, r.speed, info, origin, pieces, placed);
                    CountOnce(ref statDeltaBraids, keep.Count); CountOnce(ref statDeltaBraidChannels, n);
                }
            }
            catch (Exception e)
            {
                braidsOff = true;
                sapi?.Logger.Warning("[RiverFeatures] {0}", "braided channels failed and are off for the rest of the session (everything else keeps working): " + e);
            }
            return stemFrom;
        }

        /// <summary>
        /// Braids on this river's main stem and on every tributary line at least BraidMinRiverSize wide (BraidOnRivers): each
        /// line follows the main child from its first node up while wet, not a lake and wide enough. Over a delta the stem
        /// starts past <paramref name="stemFrom"/> (the delta braids its own reach); otherwise past the coast. Every other channel
        /// of the tree, the features already added and braids placed before are obstacles. Low, flat ground only
        /// (BraidMaxRise, BraidFlatSlope).
        /// </summary>
        static void AddRiverBraids(object river, IList nodes, List<NetNode> net, Hierarchy h, bool[] dry, int firstAdded, TerrainModel model,
            GameTerrain gt, P2 origin, float riversMax, object loaded, Func<P2, bool> inside, Dictionary<int, P2> stemFrom)
        {
            try
            {
                var o = cfg.BraidNet(cfg.BraidRiverChance);
                var o0 = origin;
                var shore = gt != null && gt.HasOcean ? ShoreDepth(gt, model, o0) : null;
                var ground = BraidGround(shore, model, o0, cfg.BraidMaxRise);
                o.CoastOk = InlandGuard(shore, cfg.CoastClearance, CoastStat.RiverBraid);   // 1.3.0-dev.2: CoastClearance off the open sea
                var slope = BraidSlope(model, o0);
                Func<List<P2>, float, double> clear = (pts, s) => BraidClearance(river, pts, s, riversMax);
                var all = rv.Read(nodes);
                var added = new List<(P2 a, P2 b, float size)>();
                for (int k = firstAdded; k < all.Count; k++) added.Add((all[k].Start, all[k].End, Math.Max(all[k].StartSize, all[k].EndSize)));
                var placed = new List<(P2 a, P2 b, float size)>();
                int n0 = Math.Min(firstAdded, Math.Min(net.Count, nodes.Count));
                for (int head = 0; head < n0; head++)
                {
                    var hn = net[head];
                    if (hn.IsLake || (head < dry.Length && dry[head])) continue;
                    if (hn.Parent >= 0 && h.MainChild[hn.Parent] == head) continue;   // not the first node of a line
                    var idx = new List<int>();
                    for (int j = head, k = 0; j >= 0 && j < n0 && k < 400; j = h.MainChild[j], k++)
                    {
                        if (net[j].IsLake || (j < dry.Length && dry[j]) || Math.Min(net[j].StartSize, net[j].EndSize) < cfg.BraidMinRiverSize) break;
                        idx.Add(j);
                    }
                    if (idx.Count == 0) continue;
                    var (line, sizes) = CarvedLineSized(nodes, net, idx);
                    if (line.Count < 2) continue;
                    double downKeep = 64;
                    if (hn.Parent < 0)
                    {
                        if (stemFrom.TryGetValue(head, out var sf)) downKeep = ArcNear(line, sf);
                        else if (shore != null)
                        {
                            var cst = RiverNet.FindCoast(net, h, head, shore, cfg.DeltaShoreDepth);
                            if (cst != null) downKeep = ArcNear(line, cst.Value.Coast) + 64;
                        }
                    }
                    var own = new HashSet<int>(idx);
                    var (lo, hi) = Box(line);
                    var others = new List<(P2 a, P2 b, float size)>(placed);
                    foreach (var t in TreePieces(nodes, net, lo, hi, 300)) if (!own.Contains(t.node) && t.node < n0) others.Add((t.a, t.b, t.size));
                    others.AddRange(added);
                    long rx = (long)line[0].X, rz = (long)line[0].Z;
                    var sets = BraidNet.PlanLine(line, sizes, downKeep, 64, o, others, ground, clear, slope,
                        salt => RiverNet.Hash01(seed, rx, rz, 1000 + salt), reason => { if (!repeatBuild) braidStats.Add(reason); });
                    var keep = new List<BraidSet>();
                    foreach (var b in sets)
                        if (b.Channels.Concat(b.Links).All(ch => ch.Points.All(inside))) keep.Add(b);
                        else { CountOnce(ref statBraidOutside); if (!repeatBuild) braidStats.Add(BraidNetStats.Reason.Outside); }
                    if (keep.Count == 0) continue;
                    int depth = RiverNet.Hash01(seed, rx, rz, 1090) < 0.5 ? 1 : 2;
                    var info = dryOn ? new DryChannels.Info { Cap = BedBankCap(loaded, depth) } : null;
                    float speed = 1f;
                    try { speed = Convert.ToSingle(rv.NodeSpeed.GetValue(nodes[idx[0]])); } catch (Exception) { }
                    int n = AddBraidSets(river, nodes, keep, speed, info, origin, null, placed);
                    CountOnce(ref statBraids, keep.Count); CountOnce(ref statBraidChannels, n);
                }
            }
            catch (Exception e)
            {
                braidsOff = true;
                sapi?.Logger.Warning("[RiverFeatures] {0}", "braided channels failed and are off for the rest of the session (everything else keeps working): " + e);
            }
        }
    }
}
