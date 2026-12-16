using System;
using System.Collections.Generic;
using System.Linq;

namespace RiverFeatures.Rivers
{
    /// <summary>
    /// Options for braided channels (1.1.0-dev.16, behind HierarchyConfig.BraidsEnabled). Sizes follow Rivers: size = half-width.
    /// </summary>
    public sealed class BraidNetOptions
    {
        /// <summary>Chance per slot along a reach (a slot is one braid's length plus Spacing).</summary>
        public double Chance = 0.5;
        /// <summary>1.3.0-dev.2: open-sea guard per side channel (points, widest half-width); null = no sea test (CoastGuard).</summary>
        public Func<List<P2>, float, bool> CoastOk;
        /// <summary>Blocks of parent channel kept free between two braids on the same line (no count cap: long reaches get more).</summary>
        public double Spacing = 160;
        /// <summary>Side channels per braid (the parent channel is not counted; it keeps its own width).</summary>
        public int MinChannels = 1, MaxChannels = 3;
        /// <summary>Share of the parent's flow that the side channels take together (rolled between the two).</summary>
        public double SideFlowMin = 0.3, SideFlowMax = 0.6;
        /// <summary>Narrowest side channel (half-width); a split that would make one narrower drops a channel.</summary>
        public float MinSubSize = 2.5f;
        /// <summary>Braid length: max(ReachMin, ReachWidths x the parent width) x ReachMultiplier (1.1.0-dev.23: no random stretch).</summary>
        public double ReachMin = 120, ReachWidths = 16; public double ReachMultiplier = 1;
        /// <summary>Bar width (land between neighbouring channels) as a share of the parent width (2 x size).</summary>
        public double LateralMin = 0.35, LateralMax = 0.8;
        /// <summary>Least land between a side channel and its parent or another side channel: its half-width plus this.</summary>
        public double GapMargin = 4;
        /// <summary>Least land (blocks) between a side channel and any other channel (other arms, the tree, other rivers, lakes).</summary>
        public double Clearance = 16;
        /// <summary>Steepest estimated ground (blocks per block) on the reach and across the room of each side that gets channels.</summary>
        public double MaxSlope = 0.03;

        // Meander geometry (after the ideas of Watersheds' braided streams: a sine-generated curve with a meander belt that
        // keeps a set ratio to the channel width, smoothed between passes, faded out at both ends).
        /// <summary>Sinuosity of a side channel's meander (1 = straight); sets the sine-generated curve's angle.</summary>
        public double Sinuosity = 1.15;
        /// <summary>Meander belt width over channel width (2 x half-width); sets the wavelength.</summary>
        public double BeltRatio = 3.0;
        /// <summary>The meander fades out over this share of the braid at each end (at least the split ramp).</summary>
        public double FadeShare = 0.18;
        /// <summary>A side channel eases away from (and back into) its parent over this many parent widths.</summary>
        public double SplitRamp = 1.5;
        /// <summary>Steepest angle (degrees) at which a side channel leaves or rejoins its parent; sets each channel's split ramp from how far out it runs.</summary>
        public double SplitDegrees = 30;
        /// <summary>Smoothing between passes: window radius (points), strength (0..1), passes.</summary>
        public int SmoothRadius = 3, SmoothPasses = 3; public double SmoothStrength = 0.8;
        /// <summary>Point spacing (blocks) of a side channel.</summary>
        public double Step = 6;
        /// <summary>Sharpest turn allowed between neighbouring pieces (degrees); sharper corners are smoothed, then rejected.</summary>
        public double MaxTurnDegrees = 24;
        /// <summary>No piece may head further than this off its parent's local direction (no cuts across the delta or valley).</summary>
        public double HeadingDegrees = 50;
        /// <summary>1.1.0-dev.24: cross-links between neighbouring channels of one braid: tries per pair, and the chance each is kept.</summary>
        public int LinksPerPair = 2; public double LinkChance = 0;
    }

    /// <summary>Why reaches got no braid (shutdown log). Thread-safe counters.</summary>
    public sealed class BraidNetStats
    {
        /// <summary>Ordered: a later reason means the attempt got further through the checks.</summary>
        public enum Reason { Chance, Dry, Short, Narrow, Slope, Room, Bend, Heading, OwnGap, ChannelGap, OtherGap, Ground, Coast, Clearance, Outside, Placed }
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

    /// <summary>One side channel: its points (from the braid's downstream end to its upstream end, both on the parent), the
    /// half-width at every point, its share of the parent's flow and its side (+1 left of travel upstream, -1 right).</summary>
    public sealed record BraidChannel(List<P2> Points, List<float> HalfWidths, double FlowShare, int Side);

    /// <summary>One braid: the parent's stretch it spans (downstream end first), the parent's half-width there, its side channels.</summary>
    public sealed record BraidSet(List<P2> Reach, float ParentSize, List<BraidChannel> Channels, P2 Mid)
    {
        /// <summary>1.1.0-dev.24: cross-links between neighbouring channels (BraidNet.CrossLinks), carved as side channels.</summary>
        public List<BraidChannel> Links { get; init; } = new List<BraidChannel>();
    }

    /// <summary>
    /// Braided channels (1.1.0-dev.16), Layer A: where a channel crosses flat, low ground, it splits into side channels that
    /// leave it, wander beside it and rejoin it, with bars of land between them. The parent can be any channel line: a
    /// river's main stem, a delta's stem or a delta arm, always the centre line Rivers carves for it (sea or downstream end
    /// first). Each side channel takes a share of the parent's flow (widths from hydraulic geometry: width ~ sqrt(flow), so
    /// shares give different widths), narrows toward its split and join points, and meanders on a sine-generated curve
    /// (bend angle = omega x sin(2 pi s / lambda), omega from the sinuosity, lambda from a set belt-to-width ratio) that is
    /// smoothed and faded out at both ends, so it leaves and rejoins its parent at a low angle without sharp corners.
    /// Nothing here moves the parent. Pure and deterministic (no game or Rivers types).
    /// </summary>
    public static class BraidNet
    {
        // ---------- curve geometry ----------

        /// <summary>Bessel J0 by its series (accurate to 1e-9 for |x| &lt;= 3).</summary>
        public static double J0(double x)
        {
            double q = x * x / 4, term = 1, sum = 1;
            for (int k = 1; k < 30; k++) { term *= -q / (k * (double)k); sum += term; if (Math.Abs(term) < 1e-12) break; }
            return sum;
        }

        /// <summary>
        /// The sine-generated curve's largest bend angle omega (radians) for a sinuosity k (path length over straight
        /// length): k = 1 / J0(omega). 0 for k &lt;= 1; at most 2.2 (a near-closed loop). Pure.
        /// </summary>
        public static double OmegaForSinuosity(double k)
        {
            if (!(k > 1)) return 0;
            double lo = 0, hi = 2.2;
            if (1 / J0(hi) <= k) return hi;
            for (int it = 0; it < 60; it++)
            {
                double mid = (lo + hi) / 2;
                if (1 / J0(mid) < k) lo = mid; else hi = mid;
            }
            return (lo + hi) / 2;
        }

        /// <summary>
        /// Sideways offsets of a sine-generated meander every <paramref name="step"/> blocks along a straight run of
        /// <paramref name="length"/> blocks (index i at i x step; the last at length). The meander belt (largest minus least
        /// offset over a full wave) is <paramref name="belt"/> blocks; the wavelength follows from it and the sinuosity. Not
        /// faded or smoothed. All zero for sinuosity &lt;= 1 or belt &lt;= 0. Pure.
        /// </summary>
        public static double[] SineMeander(double length, double step, double sinuosity, double belt, double phase)
        {
            int n = Math.Max(2, (int)Math.Ceiling(length / step) + 1);
            var y = new double[n];
            double omega = OmegaForSinuosity(sinuosity);
            if (omega < 1e-6 || !(belt > 0) || !(length > 0)) return y;
            // One wave at lambda = 1: its belt b1 and its advance along x (J0(omega)).
            const int Sub = 400;
            double x = 0, yy = 0, ymin = 0, ymax = 0;
            for (int k = 0; k < Sub; k++)
            {
                double th = omega * Math.Sin(2 * Math.PI * (k + 0.5) / Sub + phase);
                x += Math.Cos(th) / Sub; yy += Math.Sin(th) / Sub;
                ymin = Math.Min(ymin, yy); ymax = Math.Max(ymax, yy);
            }
            double b1 = ymax - ymin;
            if (!(b1 > 1e-9)) return y;
            double lambda = belt / b1;
            // Walk the curve at lambda until it has advanced length along x, recording y at every step of x.
            double ds = lambda / Sub, s = 0; x = 0; yy = 0;
            int idx = 1; double px = 0, py = 0;
            y[0] = 0;
            while (idx < n && s < 50 * length + lambda)
            {
                double th = omega * Math.Sin(2 * Math.PI * (s + ds / 2) / lambda + phase);
                double nx = x + Math.Cos(th) * ds, ny = yy + Math.Sin(th) * ds;
                while (idx < n && Math.Min(length, idx * step) <= nx)
                {
                    double tx = Math.Min(length, idx * step);
                    double t = nx - x > 1e-12 ? (tx - x) / (nx - x) : 0;
                    y[idx++] = yy + (ny - yy) * t;
                }
                px = x; py = yy; x = nx; yy = ny; s += ds;
            }
            // Centre the wiggle on the run: remove the straight line from its start to its end, then the mean.
            double y0 = y[0], y1 = y[n - 1], mean = 0;
            for (int i = 0; i < n; i++) { y[i] -= y0 + (y1 - y0) * i / (n - 1.0); mean += y[i]; }
            mean /= n;
            for (int i = 0; i < n; i++) y[i] -= mean;
            return y;
        }

        /// <summary>Smoothstep of u clamped to 0..1.</summary>
        public static double Smooth(double u) { u = Math.Clamp(u, 0, 1); return u * u * (3 - 2 * u); }

        /// <summary>
        /// Moving-window smoothing between passes (as Watersheds' curve-point smoothing): each value moves toward the mean of
        /// its window (radius r) by <paramref name="strength"/>; both ends stay where they are. Pure.
        /// </summary>
        public static double[] SmoothValues(double[] v, int r, double strength, int passes)
        {
            var a = (double[])v.Clone();
            if (a.Length < 3 || r <= 0 || strength <= 0) return a;
            for (int p = 0; p < passes; p++)
            {
                var b = (double[])a.Clone();
                for (int i = 1; i + 1 < a.Length; i++)
                {
                    double sum = 0; int c = 0;
                    for (int k = Math.Max(0, i - r); k <= Math.Min(a.Length - 1, i + r); k++) { sum += a[k]; c++; }
                    b[i] = a[i] + Math.Min(1, strength) * (sum / c - a[i]);
                }
                a = b;
            }
            return a;
        }

        /// <summary>Points smoothed the same way (ends fixed), for corners left by a jittered parent line. Pure.</summary>
        public static List<P2> SmoothPoints(List<P2> pts, int r, double strength, int passes)
        {
            var xs = new double[pts.Count]; var zs = new double[pts.Count];
            for (int i = 0; i < pts.Count; i++) { xs[i] = pts[i].X; zs[i] = pts[i].Z; }
            xs = SmoothValues(xs, r, strength, passes); zs = SmoothValues(zs, r, strength, passes);
            var o = new List<P2>(pts.Count);
            for (int i = 0; i < pts.Count; i++) o.Add(new P2(xs[i], zs[i]));
            return o;
        }

        /// <summary>Sharpest turn (degrees) between neighbouring pieces of a polyline. Pure.</summary>
        public static double MaxTurn(List<P2> pts)
        {
            double best = 0;
            for (int i = 1; i + 1 < pts.Count; i++)
            {
                var a = (pts[i] - pts[i - 1]).Normalized(); var b = (pts[i + 1] - pts[i]).Normalized();
                if (a.Length < 0.5 || b.Length < 0.5) continue;
                double c = Math.Clamp(P2.Dot(a, b), -1, 1);
                best = Math.Max(best, Math.Acos(c) * 180 / Math.PI);
            }
            return best;
        }

        // ---------- flow split ----------

        /// <summary>
        /// Flow shares of <paramref name="n"/> side channels taking <paramref name="total"/> of the parent's flow between them,
        /// unequal (weights 0.4..1.4 by rnd). Pure.
        /// </summary>
        public static double[] Shares(int n, double total, Func<int, double> rnd)
        {
            var w = new double[Math.Max(0, n)];
            double sum = 0;
            for (int j = 0; j < w.Length; j++) { w[j] = 0.4 + rnd(j); sum += w[j]; }
            for (int j = 0; j < w.Length; j++) w[j] = total * w[j] / sum;
            return w;
        }

        /// <summary>Half-width of a channel carrying <paramref name="share"/> of a parent of half-width <paramref name="parent"/> (width ~ sqrt(flow)). Pure.</summary>
        public static float WidthFor(float parent, double share) => (float)(parent * Math.Sqrt(Math.Clamp(share, 0, 1)));

        // ---------- planning ----------

        /// <summary>
        /// Braids along one parent line (<paramref name="line"/>, downstream end first, the centre line Rivers carves;
        /// <paramref name="sizes"/>: the parent's half-width at each point). From <paramref name="downKeep"/> blocks to
        /// <paramref name="upKeep"/> blocks before the upstream end, slot by slot: each slot rolls Chance; a braid that fits is
        /// kept and the next slot starts Spacing past it; a slot whose braid does not fit moves on by half a braid. There is no
        /// cap on the count: a long flat reach gets as many braids as fit. Checks per braid: flat centre line and flat room on
        /// every side that gets channels (<paramref name="slope"/>, null = flat), smooth turns, headings close to the
        /// parent's, land between the channels and to the parent, Clearance to every channel in <paramref name="others"/>
        /// (placed braids join it), low ground (<paramref name="groundOk"/>) and clear of other rivers and lakes
        /// (<paramref name="clearance"/>). <paramref name="count"/> receives every slot's outcome. Pure.
        /// </summary>
        public static List<BraidSet> PlanLine(List<P2> line, IReadOnlyList<float> sizes, double downKeep, double upKeep, BraidNetOptions o,
            IReadOnlyList<(P2 a, P2 b, float size)> others, Func<List<P2>, bool> groundOk, Func<List<P2>, float, double> clearance,
            Func<IReadOnlyList<P2>, double, double> slope, Func<int, double> rnd, Action<BraidNetStats.Reason> count = null)
        {
            var result = new List<BraidSet>();
            if (line == null || line.Count < 2 || sizes == null || sizes.Count != line.Count || o == null || rnd == null) return result;
            var arc = ArcOf(line);
            double total = arc[^1], end = total - Math.Max(0, upKeep);
            var placed = new List<(P2 a, P2 b, float size)>();
            double pos = Math.Max(0, downKeep);
            for (int slot = 0; slot < 400; slot++)
            {
                int sl = slot;
                Func<int, double> r = salt => rnd(1000 * sl + salt);
                float w0 = MinSize(sizes, arc, pos, pos + o.ReachMin);
                double len = Math.Max(o.ReachMin, o.ReachWidths * 2 * w0) * Multiplier(o);
                if (pos + o.ReachMin > end) { if (slot == 0) count?.Invoke(BraidNetStats.Reason.Short); break; }
                len = Math.Min(len, end - pos);
                if (r(0) >= o.Chance) { count?.Invoke(BraidNetStats.Reason.Chance); pos += len + o.Spacing; continue; }
                var all = new List<(P2 a, P2 b, float size)>();
                if (others != null) all.AddRange(others);
                all.AddRange(placed);
                var b = TryBraid(line, arc, sizes, pos, pos + len, o, all, groundOk, clearance, slope, r, out var reason);
                // Too short for its side channels to leave and rejoin at a low angle: the same braid, longer (up to twice).
                for (int t = 0; t < 2 && b == null && reason == BraidNetStats.Reason.Short && pos + len < end - 1; t++)
                {
                    len = Math.Min(end - pos, len * 1.8);
                    b = TryBraid(line, arc, sizes, pos, pos + len, o, all, groundOk, clearance, slope, r, out reason);
                }
                count?.Invoke(reason);
                if (b == null) { pos += Math.Max(o.Step * 4, len * 0.5); continue; }
                b = b with { Links = CrossLinks(b, o, salt => r(300 + salt)) };   // 1.1.0-dev.24
                result.Add(b);
                foreach (var ch in b.Channels.Concat(b.Links))
                    for (int k = 0; k + 1 < ch.Points.Count; k++) placed.Add((ch.Points[k], ch.Points[k + 1], Math.Max(ch.HalfWidths[k], ch.HalfWidths[k + 1])));
                pos += len + o.Spacing;
            }
            return result;
        }

        static double Multiplier(BraidNetOptions o) => Math.Clamp(o.ReachMultiplier, 0.25, 3);

        static float MinSize(IReadOnlyList<float> sizes, List<double> arc, double s0, double s1)
        {
            float m = float.MaxValue;
            for (int k = 0; k < sizes.Count; k++)
                if (arc[k] >= s0 - 1e-9 && arc[k] <= s1 + 1e-9) m = Math.Min(m, sizes[k]);
            if (m == float.MaxValue)
            {
                // No vertex inside: the size of the piece holding s0.
                for (int k = 0; k + 1 < sizes.Count; k++) if (arc[k + 1] >= s0) return Math.Min(sizes[k], sizes[k + 1]);
                return sizes[^1];
            }
            return m;
        }

        /// <summary>One braid on the parent from s0 to s1 (arc lengths), or null with the reason. Pure.</summary>
        public static BraidSet TryBraid(List<P2> line, List<double> arc, IReadOnlyList<float> sizes, double s0, double s1, BraidNetOptions o,
            IReadOnlyList<(P2 a, P2 b, float size)> others, Func<List<P2>, bool> groundOk, Func<List<P2>, float, double> clearance,
            Func<IReadOnlyList<P2>, double, double> slope, Func<int, double> rnd, out BraidNetStats.Reason reason)
        {
            reason = BraidNetStats.Reason.Short;
            double len = s1 - s0;
            float W = MinSize(sizes, arc, s0, s1);
            double ramp = Math.Max(o.Step * 2, o.SplitRamp * 2 * W);
            if (!(len >= Math.Max(o.ReachMin * 0.5, 2 * ramp + 24))) return null;

            // Flow split: n side channels, together SideFlowMin..Max of the parent's flow; drop channels until all are wide enough.
            reason = BraidNetStats.Reason.Narrow;
            int n = Math.Clamp(o.MinChannels + (int)Math.Floor(rnd(3) * (Math.Max(o.MinChannels, o.MaxChannels) - o.MinChannels + 1)), 1, Math.Max(1, o.MaxChannels));
            double totalShare = o.SideFlowMin + (o.SideFlowMax - o.SideFlowMin) * rnd(4);
            double[] shares;
            while (true)
            {
                shares = Shares(n, totalShare, j => rnd(10 + j));
                bool ok = true;
                foreach (var s in shares) if (WidthFor(W, s) < o.MinSubSize) { ok = false; break; }
                if (ok) break;
                if (--n < 1) return null;
            }

            var a0 = At(line, arc, s0); var a1 = At(line, arc, s1); var mid = At(line, arc, (s0 + s1) / 2);
            var reach = new List<P2> { a0 };
            for (int k = 1; k + 1 < line.Count; k++) if (arc[k] > s0 && arc[k] < s1) reach.Add(line[k]);
            reach.Add(a1);

            // Flat ground: the centre line, and the room on each side out to the far edge of a full set of channels.
            double room = W;
            var widths = new float[n];
            var belts = new double[n];
            for (int j = 0; j < n; j++)
            {
                widths[j] = WidthFor(W, shares[j]);
                belts[j] = o.BeltRatio * 2 * widths[j] * (0.5 + 0.5 * rnd(20 + j));
                room += o.LateralMax * 2 * W + 2 * widths[j] + belts[j];
            }
            bool flatPlus = true, flatMinus = true;
            if (slope != null)
            {
                reason = BraidNetStats.Reason.Slope;
                double sc = slope(reach, 0);
                if (double.IsNaN(sc) || sc > o.MaxSlope) return null;
                reason = BraidNetStats.Reason.Room;
                double side = Math.Min(room, W + o.LateralMax * 2 * W + 2 * widths[0] + belts[0]) ;
                double sp = slope(Polylines.Offset(reach, side), side - W), sm = slope(Polylines.Offset(reach, -side), side - W);
                flatPlus = !double.IsNaN(sp) && sp <= o.MaxSlope;
                flatMinus = !double.IsNaN(sm) && sm <= o.MaxSlope;
                if (!flatPlus && !flatMinus) return null;
            }

            // Only channels that could come near this braid are checked (the room on both sides plus the clearance).
            if (others != null && others.Count > 0)
            {
                double pad = room + o.Clearance + 64;
                double x0 = double.MaxValue, z0 = double.MaxValue, x1 = double.MinValue, z1 = double.MinValue;
                foreach (var p in reach) { x0 = Math.Min(x0, p.X); z0 = Math.Min(z0, p.Z); x1 = Math.Max(x1, p.X); z1 = Math.Max(z1, p.Z); }
                var near = new List<(P2 a, P2 b, float size)>();
                foreach (var ob in others)
                    if (Math.Max(ob.a.X, ob.b.X) + ob.size >= x0 - pad && Math.Min(ob.a.X, ob.b.X) - ob.size <= x1 + pad
                        && Math.Max(ob.a.Z, ob.b.Z) + ob.size >= z0 - pad && Math.Min(ob.a.Z, ob.b.Z) - ob.size <= z1 + pad) near.Add(ob);
                others = near;
            }
            int firstSide = rnd(5) < 0.5 ? 1 : -1;
            var layouts = new List<Func<int, int>> { j => j % 2 == 0 ? firstSide : -firstSide, j => j % 2 == 0 ? -firstSide : firstSide };
            if (n > 1) { layouts.Add(j => firstSide); layouts.Add(j => -firstSide); }
            var best = BraidNetStats.Reason.Chance;
            foreach (var layout in layouts)
            {
                bool ok = true;
                for (int j = 0; j < n && ok; j++) ok = layout(j) >= 0 ? flatPlus : flatMinus;
                if (!ok) continue;
                var chans = BuildChannels(line, arc, s0, s1, W, widths, belts, shares, layout, ramp, o, rnd, out double maxRamp);
                var rr = 2.2 * maxRamp > len ? BraidNetStats.Reason.Short : Check(chans, line, arc, W, maxRamp, a0, a1, others, o, groundOk, clearance);
                if (rr > best) best = rr;
                if (rr != BraidNetStats.Reason.Placed) continue;
                reason = BraidNetStats.Reason.Placed;
                return new BraidSet(reach, W, chans, mid);
            }
            reason = best;
            return null;
        }

        /// <summary>
        /// The side channels of one braid: stacked outward from the parent's edge on their sides, each a bar plus its own
        /// width plus half its meander belt out; the sine-generated meander is faded out at both ends (over FadeShare of the
        /// braid, at least the split ramp) and smoothed; the offset itself eases in over the split ramp; corners left by the
        /// parent line are smoothed until no turn is sharper than MaxTurnDegrees (or SmoothPasses x 3 tries). Pure.
        /// </summary>
        public static List<BraidChannel> BuildChannels(List<P2> line, List<double> arc, double s0, double s1, float W, float[] widths,
            double[] belts, double[] shares, Func<int, int> sideOf, double ramp, BraidNetOptions o, Func<int, double> rnd, out double maxRamp)
        {
            double len = s1 - s0;
            var a0 = At(line, arc, s0); var a1 = At(line, arc, s1);
            var outer = new Dictionary<int, double> { [1] = W, [-1] = W };
            var result = new List<BraidChannel>();
            maxRamp = ramp;
            for (int j = 0; j < widths.Length; j++)
            {
                int side = sideOf(j) >= 0 ? 1 : -1;
                double gap = widths[j] + o.GapMargin;
                double bar = Math.Max(gap + 1, (o.LateralMin + (o.LateralMax - o.LateralMin) * rnd(30 + j)) * 2 * W);
                double centre = outer[side] + bar + widths[j] + belts[j] / 2;
                outer[side] = centre + widths[j] + belts[j] / 2;
                // This channel's split ramp: long enough that it leaves its parent at no more than SplitDegrees (smoothstep peak slope 1.5).
                double rj = Math.Max(ramp, 1.5 * centre / Math.Tan(Math.Clamp(o.SplitDegrees, 5, 60) * Math.PI / 180));
                maxRamp = Math.Max(maxRamp, rj);
                double fade = Math.Max(rj * 0.5, o.FadeShare * len);

                var y = SineMeander(len, o.Step, o.Sinuosity, belts[j], 2 * Math.PI * rnd(40 + j));
                for (int i = 0; i < y.Length; i++) { double x = Math.Min(len, i * o.Step); y[i] *= Smooth((Math.Min(x, len - x) - 0.6 * rj) / fade); }   // no meander until the channel has left its parent
                y = SmoothValues(y, o.SmoothRadius, o.SmoothStrength, o.SmoothPasses);

                double wl = Math.Max(len * 0.5, 4 * W), wph = 2 * Math.PI * rnd(50 + j);
                var pts = new List<P2>(y.Length); var hw = new List<float>(y.Length);
                for (int i = 0; i < y.Length; i++)
                {
                    double x = Math.Min(len, i * o.Step);
                    var p = At(line, arc, s0 + x);
                    // Local direction from a few blocks either side: a jittered parent line does not jerk the offsets.
                    var dir = (At(line, arc, Math.Min(arc[^1], s0 + x + 8)) - At(line, arc, Math.Max(0, s0 + x - 8))).Normalized();
                    var normal = new P2(-dir.Z, dir.X);
                    double taper = Smooth(Math.Min(x, len - x) / rj);
                    double off = i == 0 || i == y.Length - 1 ? 0 : side * centre * taper + y[i];
                    pts.Add(p + normal * off);
                    double wv = widths[j] * (0.5 + 0.5 * taper) * (1 + 0.12 * Math.Sin(2 * Math.PI * x / wl + wph));
                    hw.Add((float)Math.Max(o.MinSubSize * 0.5, wv));
                }
                pts[0] = a0; pts[^1] = a1;
                for (int pass = 0; pass < o.SmoothPasses * 3 && MaxTurn(pts) > o.MaxTurnDegrees; pass++)
                {
                    pts = SmoothPoints(pts, 2, 0.6, 1);
                    pts[0] = a0; pts[^1] = a1;
                }
                result.Add(new BraidChannel(pts, hw, shares[j], side));
            }
            return result;
        }

        static BraidNetStats.Reason Check(List<BraidChannel> chans, List<P2> line, List<double> arc, float W, double ramp, P2 a0, P2 a1,
            IReadOnlyList<(P2 a, P2 b, float size)> others, BraidNetOptions o, Func<List<P2>, bool> groundOk, Func<List<P2>, float, double> clearance)
        {
            foreach (var c in chans) if (MaxTurn(c.Points) > o.MaxTurnDegrees + 1e-6) return BraidNetStats.Reason.Bend;
            double cosMax = Math.Cos(o.HeadingDegrees * Math.PI / 180);
            foreach (var c in chans)
                for (int k = 0; k + 1 < c.Points.Count; k++)
                {
                    var d = (c.Points[k + 1] - c.Points[k]).Normalized();
                    if (d.Length < 0.5) continue;
                    var m = (c.Points[k] + c.Points[k + 1]) * 0.5;
                    var pd = ParentDir(line, arc, m);
                    if (P2.Dot(d, pd) < cosMax) return BraidNetStats.Reason.Heading;
                }
            for (int j = 0; j < chans.Count; j++)
            {
                var c = chans[j];
                float wj = 0; foreach (var w in c.HalfWidths) wj = Math.Max(wj, w);
                double gap = wj + o.GapMargin;
                foreach (var p in Dense(c.Points, 4))
                {
                    double own = DistToPolyline(p, line);
                    bool atEnd = (p - a0).Length < ramp || (p - a1).Length < ramp;
                    if (!atEnd && own - W - wj < gap) return BraidNetStats.Reason.OwnGap;
                    if (!atEnd)
                        for (int k = 0; k < chans.Count; k++)
                        {
                            if (k == j) continue;
                            float wk = 0; foreach (var w in chans[k].HalfWidths) wk = Math.Max(wk, w);
                            if (DistToPolyline(p, chans[k].Points) - wj - wk < gap) return BraidNetStats.Reason.ChannelGap;
                        }
                    if (own <= W || others == null) continue;   // still inside its parent: adds nothing next to the others
                    foreach (var ob in others)
                        if (RiverNet.DistToSegment(p, ob.a, ob.b) - ob.size - wj < o.Clearance) return BraidNetStats.Reason.OtherGap;
                }
            }
            foreach (var c in chans) if (groundOk != null && !groundOk(c.Points)) return BraidNetStats.Reason.Ground;
            if (o.CoastOk != null)
                foreach (var c in chans)
                {
                    float wc = 0; foreach (var w in c.HalfWidths) wc = Math.Max(wc, w);
                    if (!o.CoastOk(c.Points, wc)) return BraidNetStats.Reason.Coast;
                }
            foreach (var c in chans)
            {
                float wj = 0; foreach (var w in c.HalfWidths) wj = Math.Max(wj, w);
                if (clearance != null && clearance(c.Points, wj) < o.Clearance) return BraidNetStats.Reason.Clearance;
            }
            return BraidNetStats.Reason.Placed;
        }

        static P2 ParentDir(List<P2> line, List<double> arc, P2 p)
        {
            double bestD = double.MaxValue, at = 0;
            for (int k = 0; k + 1 < line.Count; k++)
            {
                double d = RiverNet.DistToSegment(p, line[k], line[k + 1]);
                if (d < bestD)
                {
                    bestD = d;
                    var ab = line[k + 1] - line[k]; double l = ab.Length;
                    double t = l > 1e-9 ? Math.Clamp(P2.Dot(p - line[k], ab) / (l * l), 0, 1) : 0;
                    at = arc[k] + l * t;
                }
            }
            return (At(line, arc, Math.Min(arc[^1], at + 12)) - At(line, arc, Math.Max(0, at - 12))).Normalized();
        }

        // ---------- 1.1.0-dev.24: cross-links between neighbouring channels of one braid ----------

        /// <summary>
        /// 1.1.0-dev.24: cross-links of one braid. Its channels are ordered across the river (outermost right side channel,
        /// ..., the parent, ..., outermost left); every neighbouring pair gets up to <see cref="BraidNetOptions.LinksPerPair"/>
        /// tries, each kept with <see cref="BraidNetOptions.LinkChance"/>. A link leaves one channel in its middle stretch
        /// and runs diagonally downstream (about 30 to 40 degrees off the parent's direction) across the bar into its
        /// neighbour; it keeps land to every channel it does not join and to the other links. Points downstream end first,
        /// as side channels. Pure.
        /// </summary>
        public static List<BraidChannel> CrossLinks(BraidSet b, BraidNetOptions o, Func<int, double> rnd)
        {
            var result = new List<BraidChannel>();
            if (b == null || b.Channels.Count == 0 || o.LinkChance <= 0 || o.LinksPerPair <= 0) return result;
            // Every channel as (points, half-widths), downstream first; the parent has its own width all along.
            var chans = new List<(List<P2> pts, List<float> hw, int side)>();
            var parentHw = Enumerable.Repeat(b.ParentSize, b.Reach.Count).ToList();
            var right = b.Channels.Where(c => c.Side < 0).ToList(); var left = b.Channels.Where(c => c.Side > 0).ToList();
            for (int k = right.Count - 1; k >= 0; k--) chans.Add((right[k].Points, right[k].HalfWidths, -1));
            chans.Add((b.Reach, parentHw, 0));
            foreach (var c in left) chans.Add((c.Points, c.HalfWidths, 1));
            int salt = 0;
            for (int n = 0; n + 1 < chans.Count; n++)
                for (int t = 0; t < o.LinksPerPair; t++)
                {
                    double r0 = rnd(salt++), r1 = rnd(salt++), r2 = rnd(salt++), r3 = rnd(salt++);
                    if (r0 >= o.LinkChance) continue;
                    // Alternate the direction: from the inner channel to the outer one, then back.
                    bool flip = (n + t) % 2 == 1;
                    var A = flip ? chans[n + 1] : chans[n]; var B = flip ? chans[n] : chans[n + 1];
                    var link = TryCrossLink(A.pts, A.hw, B.pts, B.hw, chans, result, o, t, r1, r2, r3);
                    for (int retry = 1; retry <= 3 && link == null; retry++)   // another spot along the pair, a steeper or flatter diagonal
                        link = TryCrossLink(A.pts, A.hw, B.pts, B.hw, chans, result, o, t, (r1 + 0.37 * retry) % 1, (r2 + 0.53 * retry) % 1, r3);
                    if (link != null) result.Add(new BraidChannel(link.Value.pts, link.Value.hw, 0, A.side != 0 ? A.side : B.side));
                }
            return result;
        }

        static (List<P2> pts, List<float> hw)? TryCrossLink(List<P2> A, List<float> hwA, List<P2> B, List<float> hwB,
            List<(List<P2> pts, List<float> hw, int side)> all, List<BraidChannel> placed, BraidNetOptions o, int t, double r1, double r2, double r3)
        {
            var arcA = ArcOf(A); var arcB = ArcOf(B);
            double la = arcA[^1], lb = arcB[^1];
            if (la < 48 || lb < 48) return null;
            // Upstream end on A in its middle stretch (later tries further downstream); arcs run downstream to upstream.
            double sa = la * Math.Clamp(0.62 - 0.18 * t - 0.12 * r1, 0.3, 0.72);
            var pa = At(A, arcA, sa);
            float wA = hwA[Math.Clamp((int)Math.Round(sa / Math.Max(1e-9, la) * (hwA.Count - 1)), 0, hwA.Count - 1)];
            double across = DistToPolyline(pa, B);
            double sb = NearestArc(B, pa) - across * (1.2 + 0.6 * r2);   // downstream of pa: the link runs with the flow
            if (sb < 0.15 * lb) return null;
            var pb = At(B, arcB, sb);
            float wB = hwB[Math.Clamp((int)Math.Round(sb / Math.Max(1e-9, lb) * (hwB.Count - 1)), 0, hwB.Count - 1)];
            float size = (float)Math.Max(Math.Max(1.5, o.MinSubSize * 0.6), Math.Min(wA, wB) * (0.45 + 0.25 * r3));
            var chord = pa - pb; double len = chord.Length;
            if (len < 16) return null;
            // A slight bow (up to 8% of its length), downstream end first.
            var mid = (pa + pb) * 0.5 + new P2(-chord.Z, chord.X).Normalized() * (len * 0.08 * (r3 * 2 - 1));
            var pts = new List<P2>(); var hw = new List<float>();
            int steps = Math.Max(3, (int)Math.Ceiling(len / o.Step));
            for (int k = 0; k <= steps; k++)
            {
                double u = k / (double)steps;
                pts.Add(pb * ((1 - u) * (1 - u)) + mid * (2 * u * (1 - u)) + pa * (u * u));
                hw.Add(size);
            }
            if (MaxTurn(pts) > o.MaxTurnDegrees) return null;
            // Heading: within HeadingDegrees of the downstream direction of A's own course there.
            var down = (At(A, arcA, Math.Max(0, sa - 12)) - At(A, arcA, Math.Min(la, sa + 12))).Normalized();
            double cosMax = Math.Cos(o.HeadingDegrees * Math.PI / 180);
            for (int k = 0; k + 1 < pts.Count; k++)
            {
                var d = (pts[k] - pts[k + 1]).Normalized();
                if (d.Length > 0.5 && P2.Dot(d, down) < cosMax) return null;
            }
            // Land to every channel it does not join; its own two only over its middle third (it leaves and joins them there).
            for (int k = 1; k + 1 < pts.Count; k++)
            {
                bool middle = k >= pts.Count * 0.33 && k <= pts.Count * 0.67;
                foreach (var c in all)
                {
                    bool own = ReferenceEquals(c.pts, A) || ReferenceEquals(c.pts, B);
                    if (own && !middle) continue;
                    double keep = (own ? 1 : o.GapMargin) + size + c.hw.Max();
                    if (own) keep = 1 + size + (ReferenceEquals(c.pts, A) ? wA : wB);
                    if (DistToPolyline(pts[k], c.pts) < keep) return null;
                }
                foreach (var l in placed)
                    if (DistToPolyline(pts[k], l.Points) < o.GapMargin + size + l.HalfWidths[0]) return null;
            }
            return (pts, hw);
        }

        static double NearestArc(List<P2> line, P2 p)
        {
            double best = double.MaxValue, at = 0, s = 0;
            for (int k = 0; k + 1 < line.Count; k++)
            {
                var ab = line[k + 1] - line[k]; double l = ab.Length;
                double u = l > 1e-9 ? Math.Clamp(P2.Dot(p - line[k], ab) / (l * l), 0, 1) : 0;
                double d = (line[k] + ab * u - p).Length;
                if (d < best) { best = d; at = s + u * l; }
                s += l;
            }
            return at;
        }

        // ---------- polyline helpers ----------

        /// <summary>Arc length at every point of a polyline (0 at the first).</summary>
        public static List<double> ArcOf(List<P2> pts)
        {
            var arc = new List<double>(pts.Count) { 0 };
            for (int k = 1; k < pts.Count; k++) arc.Add(arc[^1] + (pts[k] - pts[k - 1]).Length);
            return arc;
        }

        /// <summary>The point at arc length s (clamped to the line).</summary>
        public static P2 At(List<P2> pts, List<double> arc, double s)
        {
            for (int k = 0; k + 1 < pts.Count; k++)
            {
                if (s > arc[k + 1] && k + 2 < pts.Count) continue;
                double l = arc[k + 1] - arc[k];
                double t = l > 1e-9 ? Math.Clamp((s - arc[k]) / l, 0, 1) : 0;
                return pts[k] + (pts[k + 1] - pts[k]) * t;
            }
            return pts[^1];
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
