using System;
using System.Collections.Generic;
using System.Linq;

namespace RiverFeatures.Rivers
{
    /// <summary>Options for headwater lakes (1.3.0-dev.1, HierarchyConfig.HeadwaterLake*). Sizes follow Rivers: size = half-width.</summary>
    public sealed class HeadwaterLakeOptions
    {
        /// <summary>Chance per eligible source tip (a river node with no upstream child, not a lake, not dry).</summary>
        public double Chance = 0.3;
        /// <summary>Lake half-width range at its widest (Rivers' own source lakes: 50..75).</summary>
        public float MinSize = 24, MaxSize = 48;
        /// <summary>Highest estimated bank ground above the water (blocks) around the lake.</summary>
        public double MaxRise = 12;
        /// <summary>Steepest estimated ground along the rim ring (blocks per block).</summary>
        public double MaxRimSlope = 0.35;
        /// <summary>The rim ring lies this many blocks of land outside the lake's edge.</summary>
        public double RimMargin = 12;
        /// <summary>The rim must stand at least this many blocks above the water everywhere (a closed basin, no leak).</summary>
        public double RimMinAboveWater = 1;
        /// <summary>Water depth (blocks) at which a rim point counts as sea (DeltaShoreDepth).</summary>
        public double ShoreDepth = 2;
        /// <summary>Least land (blocks) between the lake and any other channel or lake (LakeRiverClearance).</summary>
        public double Clearance = 32;
        /// <summary>Hard cap on headwater lakes per river (bounds the work per river).</summary>
        public int MaxPerRiver = 6;

        /// <summary>Chance that a placed headwater lake gets a second outlet arm.</summary>
        public double DualChance = 0.15;
        /// <summary>Angle between the two outlets where they leave the lake (degrees): at least / at most.</summary>
        public double MinSpread = 30, MaxSpread = 90;
        /// <summary>The second arm rejoins its river this far (blocks along the river, from the lake) at the least / most.</summary>
        public double ArmMinLength = 160, ArmMaxLength = 640;
        /// <summary>Along its first this-many blocks the second arm keeps the full gap from the first outlet (no re-merge).</summary>
        public double SeparationBlocks = 120;
        /// <summary>Least land (blocks) between the second arm and the first outlet, other channels and the lake itself.</summary>
        public double ArmGap = 16;
        /// <summary>Arm half-width as a share of the outlet's half-width at the lake (at least MinArmSize).</summary>
        public double ArmWidthShare = 0.7;
        public float MinArmSize = 2.5f;
        /// <summary>Steepest angle (degrees) at which the arm meets its river again.</summary>
        public double JoinMaxDegrees = 40;
        /// <summary>Sharpest turn between neighbouring arm pieces (degrees).</summary>
        public double MaxTurnDegrees = 30;
        /// <summary>Arm point spacing (blocks) and hard caps: points per arm, tries per lake.</summary>
        public double Step = 8;
        public int MaxArmPoints = 160;
        public int MaxAttempts = 6;
    }

    /// <summary>Why a source tip got no headwater lake, or no second outlet (shutdown log). Ordered: later = got further.</summary>
    public enum HeadwaterLakeOutcome { Chance, Capped, NoRoom, Unknown, Sea, Coast, OpenRim, TooHigh, Steep, Outside, Placed }

    /// <summary>Why a second outlet was not added (per lake that rolled one; the last attempt's reason).</summary>
    public enum ArmOutcome { Short, Outside, Spread, Turn, Join, Long, Separation, LakeGap, Crosses, Ground, Coast, Placed }

    /// <summary>A planned second outlet: points downstream first (the rejoin point on the river, then up to the lake).</summary>
    public sealed record OutletArm(List<P2> Points, float Size, double Spread, double JoinDegrees, double RejoinAlong);

    /// <summary>
    /// Headwater lakes (1.3.0-dev.1), Layer A: at a river's source tip a lake is planned in memory before Rivers carves
    /// anything, following the carved centre line of the tip (RiversAdapter.Polyline: the lake leaves in the direction of
    /// the LAST sub-segment, not the node's straight chord), checked against the terrain estimate (closed rim above the
    /// water, banks not too high, rim not too steep, no sea), and optionally given a second outlet arm.
    /// Rivers' network is a tree rooted at the mouth (every node has one parent), so a true bifurcation that drains to a
    /// different river cannot be expressed. The second outlet is therefore an anabranch, built the way braids are: an extra
    /// chain of nodes that leaves the lake on its flank, swings away from the first outlet and rejoins the same river
    /// further down, guarded against re-merging early, crossing other channels and runaway geometry. Pure and deterministic.
    /// </summary>
    public static class HeadwaterLakes
    {
        // ---------- tips ----------

        /// <summary>
        /// Source tips eligible for a headwater lake: not the mouth (Parent &gt;= 0), not a lake, not dry, no upstream child
        /// (also tips left by headwater trimming). In node order. Pure.
        /// </summary>
        public static List<int> Tips(IReadOnlyList<NetNode> nodes, IReadOnlyList<bool> dry)
        {
            var ch = RiverNet.Children(nodes);
            var r = new List<int>();
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].IsLake || nodes[i].Parent < 0 || ch[i].Count > 0) continue;
                if (dry != null && i < dry.Count && dry[i]) continue;
                r.Add(i);
            }
            return r;
        }

        /// <summary>Node indices from <paramref name="tip"/> down to the mouth (tip first), at most <paramref name="max"/>. Pure.</summary>
        public static List<int> DownstreamChain(IReadOnlyList<NetNode> nodes, int tip, int max = 64)
        {
            var r = new List<int>();
            var seen = new HashSet<int>();
            for (int i = tip; i >= 0 && i < nodes.Count && r.Count < max && seen.Add(i); i = nodes[i].Parent) r.Add(i);
            return r;
        }

        /// <summary>
        /// The carved line downstream from the source (lake end first): each node's polyline (Start -&gt; End, downstream
        /// first) reversed and joined, with the half-width at every point. Pure.
        /// </summary>
        public static (List<P2> line, List<float> sizes) MainPath(IReadOnlyList<List<P2>> polylines, IReadOnlyList<(float start, float end)> sizes)
        {
            var line = new List<P2>(); var sz = new List<float>();
            for (int k = 0; k < polylines.Count; k++)
            {
                var pl = polylines[k];
                if (pl == null || pl.Count < 2) break;
                var arc = BraidNet.ArcOf(pl);
                double total = arc[^1];
                for (int q = pl.Count - 1; q >= 0; q--)
                {
                    var p = pl[q];
                    if (line.Count > 0 && (p - line[^1]).Length <= 1e-6) continue;
                    double t = total > 1e-9 ? arc[q] / total : 0;
                    line.Add(p);
                    sz.Add((float)(sizes[k].start + (sizes[k].end - sizes[k].start) * t));
                }
            }
            return (line, sz);
        }

        /// <summary>Unit direction the river runs at its source (the last carved piece, upstream), or the chord when degenerate. Pure.</summary>
        public static P2 SourceDir(IReadOnlyList<P2> polyline)
        {
            for (int k = polyline.Count - 1; k > 0; k--)
            {
                var d = polyline[k] - polyline[k - 1];
                if (d.Length > 1e-6) return d.Normalized();
            }
            return new P2(1, 0);
        }

        /// <summary>
        /// Half-width of the source tip where it meets its lake: Rivers' AddLake sets minSize / 2 (Rivers' sources taper to
        /// 1, which is what leaves the narrow finger without a lake), never wider than the tip's downstream end. Pure.
        /// </summary>
        public static float TipSizeAtLake(float tipStart, float tipEnd, float riversMinSize)
            => Math.Max(tipEnd, Math.Min(Math.Max(tipStart, 1f), Math.Max(1f, riversMinSize / 2f)));

        // ---------- site ----------

        /// <summary>Terrain at a point: known, lowest and highest estimated ground (block Y), water depth there (sea test).</summary>
        public readonly record struct Ground(bool Known, double Lo, double Hi, double SeaDepth);

        /// <summary>
        /// The rim ring: points <paramref name="margin"/> blocks of land outside every lake piece (both sides every
        /// <paramref name="step"/> blocks, and round the far end of each piece), leaving out points inside the lake itself
        /// and those within <paramref name="joinRadius"/> of the join with the river (the outlet is meant to be open).
        /// Returned as one ring per side of each piece, in order (for slopes along the rim). Pure.
        /// </summary>
        public static List<List<P2>> Rim(IReadOnlyList<LakeShapes.Piece> lake, double margin, P2 join, double joinRadius, double step = 8)
        {
            var rings = new List<List<P2>>();
            bool Inside(P2 q)
            {
                foreach (var p in lake)
                    if (LakeShapes.DistToCapsule(q, new LakeShapes.Obstacle(p.A, p.B, p.SizeA, p.SizeB)) < margin * 0.5) return true;
                return false;
            }
            foreach (var p in lake)
            {
                var ab = p.B - p.A; double len = ab.Length;
                var dir = len > 1e-9 ? ab * (1 / len) : new P2(1, 0);
                var side = new P2(-dir.Z, dir.X);
                int n = Math.Max(2, (int)Math.Ceiling(len / step));
                foreach (int s in new[] { 1, -1 })
                {
                    var ring = new List<P2>();
                    for (int k = 0; k <= n; k++)
                    {
                        double t = k / (double)n;
                        double w = p.SizeA + (p.SizeB - p.SizeA) * t + margin;
                        var q = p.A + ab * t + side * (s * w);
                        if ((q - join).Length < joinRadius || Inside(q)) continue;
                        ring.Add(q);
                    }
                    if (ring.Count > 0) rings.Add(ring);
                }
                // Round the far end (B), where a lake would otherwise leak past its last piece.
                var cap = new List<P2>();
                for (int a = -60; a <= 60; a += 30)
                {
                    var q = p.B + dir.Rotated(a) * (p.SizeB + margin);
                    if ((q - join).Length < joinRadius || Inside(q)) continue;
                    cap.Add(q);
                }
                if (cap.Count > 0) rings.Add(cap);
            }
            return rings;
        }

        /// <summary>
        /// Whether the lake site is valid (Rivers' water is always at sea level, so a lake is a basin carved down to the
        /// sea): every rim point known (Unknown), out of the sea (Sea), standing at least RimMinAboveWater above the water
        /// (OpenRim: a dip would join the lake to a lower valley or the sea), no bank higher than MaxRise (TooHigh: a pit
        /// in the hills) and no rim stretch steeper than MaxRimSlope (Steep). Placed = valid. Pure.
        /// </summary>
        public static HeadwaterLakeOutcome CheckSite(List<List<P2>> rim, Func<P2, Ground> ground, double seaLevel, HeadwaterLakeOptions o)
        {
            if (rim == null || rim.Count == 0) return HeadwaterLakeOutcome.Unknown;
            var worst = HeadwaterLakeOutcome.Placed;
            void Worse(HeadwaterLakeOutcome w) { if (w < worst) worst = w; }
            foreach (var ring in rim)
            {
                double prevH = double.NaN; P2 prev = default;
                foreach (var q in ring)
                {
                    var g = ground(q);
                    if (!g.Known) return HeadwaterLakeOutcome.Unknown;
                    if (g.SeaDepth >= o.ShoreDepth) Worse(HeadwaterLakeOutcome.Sea);
                    if (g.Lo - seaLevel < o.RimMinAboveWater) Worse(HeadwaterLakeOutcome.OpenRim);
                    if (g.Hi - seaLevel > o.MaxRise) Worse(HeadwaterLakeOutcome.TooHigh);
                    if (!double.IsNaN(prevH))
                    {
                        double ds = (q - prev).Length;
                        if (ds > 1e-6 && Math.Abs(g.Hi - prevH) / ds > o.MaxRimSlope) Worse(HeadwaterLakeOutcome.Steep);
                    }
                    prevH = g.Hi; prev = q;
                }
            }
            return worst;
        }

        // ---------- second outlet ----------

        /// <summary>Angle in degrees (0..180) between two directions. Pure.</summary>
        public static double AngleBetween(P2 a, P2 b)
        {
            var u = a.Normalized(); var v = b.Normalized();
            return Math.Acos(Math.Clamp(P2.Dot(u, v), -1, 1)) * 180 / Math.PI;
        }

        /// <summary>Unit direction of a polyline at arc length s (the piece holding s). Pure.</summary>
        public static P2 DirAt(List<P2> line, List<double> arc, double s)
        {
            for (int k = 0; k + 1 < line.Count; k++)
            {
                if (s > arc[k + 1] && k + 2 < line.Count) continue;
                var d = line[k + 1] - line[k];
                if (d.Length > 1e-9) return d.Normalized();
            }
            return line.Count >= 2 ? (line[^1] - line[^2]).Normalized() : new P2(1, 0);
        }

        /// <summary>
        /// The side (+1 = left of <paramref name="dir"/>, -1 = right) to which the line swings out less within
        /// <paramref name="reach"/> blocks (along it) of <paramref name="from"/>; +1 on a tie. Pure.
        /// </summary>
        public static double QuietSide(List<P2> line, List<double> arc, P2 from, P2 dir, double reach)
        {
            var n = new P2(-dir.Z, dir.X);
            double left = 0, right = 0;
            for (int k = 0; k < line.Count && arc[k] <= reach; k++)
            {
                double lat = P2.Dot(line[k] - from, n);
                if (lat > left) left = lat;
                if (-lat > right) right = -lat;
            }
            return right < left ? -1 : 1;
        }

        /// <summary>Points every <paramref name="step"/> blocks along a polyline from arc 0 to <paramref name="to"/> (both ends included). Pure.</summary>
        public static List<P2> Resample(List<P2> line, List<double> arc, double to, double step)
        {
            to = Math.Clamp(to, 0, arc[^1]);
            int n = Math.Max(1, (int)Math.Ceiling(to / Math.Max(1, step)));
            var r = new List<P2>(n + 1);
            for (int k = 0; k <= n; k++) r.Add(BraidNet.At(line, arc, to * k / n));
            return r;
        }

        /// <summary>Left normal (unit) of a polyline at point k (from its neighbours). Pure.</summary>
        static P2 NormalAt(List<P2> line, int k)
        {
            var d = (line[Math.Min(line.Count - 1, k + 1)] - line[Math.Max(0, k - 1)]).Normalized();
            return new P2(-d.Z, d.X);
        }

        /// <summary>
        /// The arm's centre line, lake end first: from <paramref name="exit"/> (just inside the lake) along
        /// <paramref name="heading"/> for a short lead, then <paramref name="offset"/> blocks to one side
        /// (<paramref name="side"/>) of the river's smoothed valley line <paramref name="valley"/> (from the lake down to the
        /// rejoin point), easing in over the last <paramref name="rampOut"/> blocks to <paramref name="endOffset"/> (the rejoin
        /// point's own offset from the valley line) and ending exactly on <paramref name="end"/>, the rejoin point on the river.
        /// Following the valley keeps the arm beside a sinuous river instead of cutting across its bends. Densified to
        /// <paramref name="step"/> and smoothed (ends fixed). Pure.
        /// </summary>
        public static List<P2> OffsetArm(P2 exit, P2 heading, List<P2> valley, double side, double offset, double rampOut, double step, P2 end, double endOffset)
        {
            var arc = BraidNet.ArcOf(valley);
            double total = arc[^1];
            double lead = Math.Clamp(offset, 2 * step, Math.Max(2 * step, total * 0.25));
            var ctrl = new List<P2> { exit, exit + heading.Normalized() * (lead * 0.6) };
            for (int k = 0; k + 1 < valley.Count; k++)
            {
                if (arc[k] < lead) continue;
                double env = BraidNet.Smooth((total - arc[k]) / Math.Max(1e-9, rampOut));
                ctrl.Add(valley[k] + NormalAt(valley, k) * (side * (endOffset + (offset - endOffset) * env)));
            }
            ctrl.Add(end);
            var dense = BraidNet.Dense(ctrl, step).ToList();
            var r = new List<P2> { dense[0] };
            foreach (var p in dense) if ((p - r[^1]).Length >= step * 0.5) r.Add(p);
            if ((dense[^1] - r[^1]).Length > 1e-9) { if (r.Count > 1 && (dense[^1] - r[^1]).Length < step * 0.5) r[^1] = dense[^1]; else r.Add(dense[^1]); }
            return BraidNet.SmoothPoints(r, 3, 0.7, 3);
        }

        /// <summary>
        /// Whether the arm (lake end first) keeps clear of the first outlet's line <paramref name="main"/>: along its first
        /// <paramref name="firstBlocks"/> blocks it keeps the full gap (armSize + mainSize + gap) everywhere (no collision or
        /// re-merge right after the lake); beyond, the need eases only toward the rejoin point (0.75 x distance to it x
        /// sin(join angle)), so the two channels may meet there and nowhere before. Checks points and piece middles. Pure.
        /// </summary>
        public static bool Separated(List<P2> arm, float armSize, List<P2> main, float mainSize, double gap, double firstBlocks, P2 rejoin, double sinJoin)
        {
            if (arm == null || main == null || main.Count < 2) return true;
            double full = armSize + mainSize + Math.Max(0, gap);
            var arc = BraidNet.ArcOf(arm);
            bool Ok(P2 p, double s)
            {
                double need = s <= firstBlocks ? full : Math.Min(full, 0.75 * (p - rejoin).Length * Math.Max(0, sinJoin));
                if (need <= 0) return true;
                return BraidNet.DistToPolyline(p, main) >= need - 1e-6;
            }
            for (int k = 0; k < arm.Count; k++)
            {
                if (!Ok(arm[k], arc[k])) return false;
                if (k + 1 < arm.Count && !Ok((arm[k] + arm[k + 1]) * 0.5, (arc[k] + arc[k + 1]) * 0.5)) return false;
            }
            return true;
        }

        /// <summary>
        /// Whether the arm (lake end first) stays out of its own lake once it has left it: after the exit, at arc s, at least
        /// min(armSize + gap / 2, s / 2) of land to every lake piece (it may not loop back into the lake). Pure.
        /// </summary>
        public static bool ClearOfLake(List<P2> arm, float armSize, IReadOnlyList<LakeShapes.Piece> lake, double gap)
        {
            var arc = BraidNet.ArcOf(arm);
            bool left = false;
            double leftAt = 0;
            for (int k = 0; k < arm.Count; k++)
            {
                double d = double.PositiveInfinity;
                foreach (var p in lake) d = Math.Min(d, LakeShapes.DistToCapsule(arm[k], new LakeShapes.Obstacle(p.A, p.B, p.SizeA, p.SizeB)));
                if (!left) { if (d > 0) { left = true; leftAt = arc[k]; } continue; }
                double need = Math.Min(armSize + gap * 0.5, (arc[k] - leftAt) * 0.5);
                if (d - armSize < need - 1e-6) return false;
            }
            return true;
        }

        /// <summary>Where a ray from <paramref name="from"/> along <paramref name="dir"/> leaves the lake (first point outside every piece), or null. Pure.</summary>
        public static P2? ExitPoint(IReadOnlyList<LakeShapes.Piece> lake, P2 from, P2 dir, double maxReach = LakeShapes.MaxReach + 120)
        {
            dir = dir.Normalized();
            for (double t = 0; t <= maxReach; t += 2)
            {
                var q = from + dir * t;
                bool inside = false;
                foreach (var p in lake)
                    if (LakeShapes.DistToCapsule(q, new LakeShapes.Obstacle(p.A, p.B, p.SizeA, p.SizeB)) < 0) { inside = true; break; }
                if (!inside) return t == 0 ? (P2?)null : q;
            }
            return null;
        }

        /// <summary>The lake's centre (mean of its piece ends). Pure.</summary>
        public static P2 Centre(IReadOnlyList<LakeShapes.Piece> lake)
        {
            double x = 0, z = 0;
            foreach (var p in lake) { x += p.A.X + p.B.X; z += p.A.Z + p.B.Z; }
            int n = Math.Max(1, 2 * lake.Count);
            return new P2(x / n, z / n);
        }

        /// <summary>
        /// Plans a second outlet arm for a headwater lake, or null (with <paramref name="why"/> the last attempt's reason).
        /// <paramref name="main"/> is the carved line of the first outlet and the river below it, lake end first, with
        /// half-widths <paramref name="mainSizes"/>; <paramref name="outletSize"/> the first outlet's half-width at the lake.
        /// Each of at most MaxAttempts tries picks a side (mostly the river's quiet, inner side), a spread and a rejoin point
        /// (one of the outward corners of the main line in ArmMinLength..ArmMaxLength). The arm leaves the lake on that flank,
        /// ramps out (at most 35 degrees) to a smoothed copy of the river's own valley line offset sideways, so it follows the
        /// river's bends instead of cutting chords, and ramps back in to meet the river along its downstream direction. Checks: rejoin within the river and
        /// inside the region (<paramref name="inside"/>), spread within MinSpread..MaxSpread, turns, join angle, length and
        /// point caps, separation from the first outlet (<see cref="Separated"/>), clear of its own lake
        /// (<see cref="ClearOfLake"/>), clear of other channels (<paramref name="crosses"/>) and on valid ground
        /// (<paramref name="groundOk"/>). Pure.
        /// </summary>
        public static OutletArm PlanArm(IReadOnlyList<LakeShapes.Piece> lake, P2 lakeStart, List<P2> main, List<float> mainSizes, float outletSize,
            HeadwaterLakeOptions o, Func<int, double> rnd, Func<List<P2>, float, bool> crosses, Func<List<P2>, bool> groundOk, Func<P2, bool> inside,
            out ArmOutcome why, Action<ArmOutcome> count = null, Func<List<P2>, float, bool> coastOk = null, double rejoinLimit = double.PositiveInfinity)
        {
            why = ArmOutcome.Short;
            if (lake == null || lake.Count == 0 || main == null || main.Count < 2) { count?.Invoke(why); return null; }
            var arc = BraidNet.ArcOf(main);
            double mainLen = arc[^1];
            float armSize = (float)Math.Max(o.MinArmSize, outletSize * o.ArmWidthShare);
            armSize = Math.Min(armSize, Math.Max(o.MinArmSize, outletSize));
            var outDir = DirAt(main, arc, 0);   // downstream, away from the lake
            var centre = Centre(lake);
            double lo = Math.Max(o.ArmMinLength, 2 * (armSize + o.ArmGap)), hi = Math.Min(o.ArmMaxLength, mainLen - 2 * o.Step);
            // 1.3.0-dev.2: the arm rejoins its river above the point where the river comes within CoastClearance of the open sea.
            bool coastCut = rejoinLimit - 2 * o.Step < hi;
            hi = Math.Min(hi, rejoinLimit - 2 * o.Step);
            int attempts = Math.Clamp(o.MaxAttempts, 1, 32);
            var best = ArmOutcome.Short;
            void Fail(ArmOutcome w) { count?.Invoke(w); if (w > best) best = w; }
            double preferred = QuietSide(main, arc, lakeStart, outDir, o.SeparationBlocks + 4 * o.Step);
            for (int a = 0; a < attempts; a++)
            {
                if (hi < lo) { Fail(coastCut ? ArmOutcome.Coast : ArmOutcome.Short); break; }
                // The side the river swings away from right below the lake (Rivers' jittered pieces can swing up to
                // segmentOffset blocks to either side), mostly; the other side now and then.
                double side = rnd(10 + 7 * a) < 0.8 ? preferred : -preferred;
                double spread = o.MinSpread + (o.MaxSpread - o.MinSpread) * rnd(11 + 7 * a);
                var heading = outDir.Rotated(side * spread);
                var exit = ExitPoint(lake, centre, heading);
                if (exit == null) { Fail(ArmOutcome.Spread); continue; }
                var e = exit.Value - heading * 2;   // just inside the lake, so the channels join
                // The river's valley line from the lake down: Rivers' jittered pieces smoothed out (a window of about 128
                // blocks), so the arm runs beside the river's sinuous course instead of cutting across its bends.
                var raw = Resample(main, arc, hi, o.Step);
                double rawStep = hi / Math.Max(1, raw.Count - 1);
                int win = Math.Max(2, (int)Math.Ceiling(64 / Math.Max(1, rawStep)));
                var valleyAll = BraidNet.SmoothPoints(raw, win, 0.9, 6);
                double Lat(P2 p, double s)
                {
                    int q = Math.Clamp((int)Math.Round(s / rawStep), 0, valleyAll.Count - 1);
                    return side * P2.Dot(p - valleyAll[q], NormalAt(valleyAll, q));
                }
                // Rejoin at a corner of the carved line that sticks out furthest toward the arm's side (one of the three
                // furthest, by roll): the river elsewhere near the join then lies further from the arm than the join itself.
                var cands = new List<(int k, double lat)>();
                for (int k = 1; k < main.Count; k++)
                    if (arc[k] >= lo && arc[k] <= hi) cands.Add((k, Lat(main[k], arc[k])));
                if (cands.Count == 0) { Fail(ArmOutcome.Short); continue; }
                cands.Sort((x, y) => y.lat.CompareTo(x.lat));
                var pick = cands[Math.Min(cands.Count - 1, (int)(rnd(12 + 7 * a) * Math.Min(3, cands.Count)))];
                double sJ = arc[pick.k];
                var j = main[pick.k];
                if (inside != null && !inside(j)) { Fail(ArmOutcome.Outside); continue; }
                var joinDir = (BraidNet.At(main, arc, sJ + 2 * o.Step) - BraidNet.At(main, arc, Math.Max(0, sJ - 2 * o.Step))).Normalized();
                float mainSize = 0;
                for (int k = 0; k < mainSizes.Count && k < main.Count && arc[k] <= sJ + 1; k++) mainSize = Math.Max(mainSize, mainSizes[k]);
                double full = armSize + mainSize + o.ArmGap;
                // Offset: the full gap (and a roll more) beyond the furthest the river swings toward the arm's side.
                double wiggle = 0;
                for (int q = 0; q < raw.Count && q * rawStep <= sJ; q++) wiggle = Math.Max(wiggle, Lat(raw[q], q * rawStep));
                double offset = full * (1.2 + 0.8 * rnd(13 + 7 * a)) + Math.Max(0, wiggle);
                double endOffset = Math.Max(0, pick.lat);
                double rampOut = Math.Max(4 * o.Step, (offset - endOffset) / Math.Tan(35 * Math.PI / 180));
                int qJ = Math.Clamp((int)Math.Round(sJ / rawStep), 1, valleyAll.Count - 1);
                var valley = valleyAll.GetRange(0, qJ + 1);
                if (rampOut + Math.Max(2 * o.Step, offset) > sJ) { Fail(ArmOutcome.Short); continue; }
                var pts = OffsetArm(e, heading, valley, side, offset, rampOut, o.Step, j, endOffset);
                if (pts.Count > o.MaxArmPoints) { Fail(ArmOutcome.Long); continue; }
                double len = BraidNet.ArcOf(pts)[^1];
                if (len > o.ArmMaxLength * 1.6 + 2 * LakeShapes.MaxReach) { Fail(ArmOutcome.Long); continue; }
                if (inside != null && !pts.TrueForAll(p => inside(p))) { Fail(ArmOutcome.Outside); continue; }
                double realSpread = AngleBetween(pts.Count > 2 ? pts[2] - pts[0] : pts[1] - pts[0], outDir);
                if (realSpread < o.MinSpread - 10 || realSpread > o.MaxSpread + 10) { Fail(ArmOutcome.Spread); continue; }
                if (BraidNet.MaxTurn(pts) > o.MaxTurnDegrees) { Fail(ArmOutcome.Turn); continue; }
                double joinDeg = AngleBetween(pts[^1] - pts[Math.Max(0, pts.Count - 4)], joinDir);
                if (joinDeg > o.JoinMaxDegrees) { Fail(ArmOutcome.Join); continue; }
                if (!Separated(pts, armSize, main, mainSize, o.ArmGap, o.SeparationBlocks, j, Math.Sin(o.JoinMaxDegrees * Math.PI / 180))) { Fail(ArmOutcome.Separation); continue; }
                if (!ClearOfLake(pts, armSize, lake, o.ArmGap)) { Fail(ArmOutcome.LakeGap); continue; }
                if (crosses != null && crosses(pts, armSize)) { Fail(ArmOutcome.Crosses); continue; }
                if (groundOk != null && !groundOk(pts)) { Fail(ArmOutcome.Ground); continue; }
                if (coastOk != null && !coastOk(pts, armSize)) { Fail(ArmOutcome.Coast); continue; }
                pts.Reverse();   // downstream first (Rivers' order: flow runs toward a node's start)
                why = ArmOutcome.Placed;
                count?.Invoke(why);
                return new OutletArm(pts, armSize, realSpread, joinDeg, sJ);
            }
            why = best;
            return null;
        }
    }
}
