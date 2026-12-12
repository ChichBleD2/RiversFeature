using System;
using System.Collections.Generic;

namespace RiverFeatures.Rivers
{
    /// <summary>
    /// 1.1 rapids, Layer C: where the rocks of a rapid go, AFTER the flow channel is fixed. A grid over the band (rows along
    /// the river from the band's downstream end, columns across it, column <c>half</c> on the carved centre line, RapidPath)
    /// gets scattered rock features: low gravel or cracked-rock bars on the bed (under the water) and boulders (1 to
    /// <see cref="MaxBoulder"/> columns each, apart from each other) that reach the water surface.
    /// <para>
    /// Channel first: the open lane (half-width <c>laneHalf</c> around the corridor centre of each row, RapidCorridor) and one
    /// more column on each side are never candidates, whatever the density; rocks only fill what is left, at most
    /// <see cref="MaxFill"/> of it (excess is skipped, the lane never shrinks). A river too narrow for lane, margin and two
    /// rock columns gets no rocks. Rock probability fades in from 0 at both band ends over <c>fadeIn</c> / <c>fadeOut</c> rows
    /// (smoothstep), so the rapid starts and ends cleanly. Clumps come from value noise, ranked so the probability is exact;
    /// <c>bias</c> packs more rocks on the side away from the corridor. Pure and deterministic.
    /// </para>
    /// </summary>
    public static class RapidRocks
    {
        public enum Rock : byte { None, Bar, Boulder }

        /// <summary>Least lane half-width: the open lane is at least 2 x 2.5 = 5 columns.</summary>
        public const double MinLaneHalf = 2.5;
        /// <summary>Largest boulder, in columns.</summary>
        public const int MaxBoulder = 3;
        /// <summary>Share of rock features that are boulders (the rest are bars on the bed).</summary>
        public const double BoulderShare = 0.4;
        /// <summary>At most this share of the rock-candidate columns (outside the lane and its margin) gets a feature.</summary>
        public const double MaxFill = 0.6;
        /// <summary>Lateral flow: how strongly rocks favour the side away from the corridor (added to the noise across the half-width).</summary>
        public const double SideWeight = 0.35;

        /// <summary>A column <paramref name="x"/> blocks across (signed) is in the open lane centred on <paramref name="centre"/>.</summary>
        public static bool InLane(int x, double centre, double laneHalf = MinLaneHalf) => Math.Abs(x - centre) <= Math.Max(MinLaneHalf, laneHalf);

        /// <summary>No rock in the lane or within one column of its edge.</summary>
        public static bool RockFree(int x, double centre, double laneHalf = MinLaneHalf) => Math.Abs(x - centre) <= Math.Max(MinLaneHalf, laneHalf) + 1;

        /// <summary>Rock probability factor at <paramref name="row"/> of <paramref name="length"/>: 0 at both end rows, smoothstep up over fadeIn / fadeOut rows, 1 in between.</summary>
        public static double Fade(int row, int length, double fadeIn, double fadeOut)
        {
            double a = fadeIn > 0 ? row / fadeIn : 1, b = fadeOut > 0 ? (length - 1 - row) / fadeOut : 1;
            double t = Math.Clamp(Math.Min(a, b), 0, 1);
            return t * t * (3 - 2 * t);
        }

        /// <summary>
        /// Rock grid [row along, column across] for a band <paramref name="length"/> rows long and 2 x <paramref name="half"/> + 1
        /// columns wide (column <paramref name="half"/> is the centre line). <paramref name="target"/>: wanted share of all cells
        /// with a feature (reached only where the area outside the corridor allows it). <paramref name="laneCentre"/>: row -&gt;
        /// corridor centre, signed blocks across (null = centred).
        /// </summary>
        public static Rock[,] Place(int length, int half, long seed, double target, Func<int, double> laneCentre = null, int bias = 0,
            double laneHalf = MinLaneHalf, double fadeIn = 0, double fadeOut = 0)
        {
            length = Math.Max(0, length); half = Math.Max(0, half);
            int width = 2 * half + 1;
            var g = new Rock[length, width];
            if (length == 0 || target <= 0) return g;
            laneHalf = Math.Max(MinLaneHalf, laneHalf);
            if (half < laneHalf + 3) return g;               // no room for rocks beside lane and margin: keep the channel

            var cells = new List<(double v, double fade, int a, int s)>();
            double fadeSum = 0;
            for (int a = 0; a < length; a++)
            {
                double f = Fade(a, length, fadeIn, fadeOut);
                if (f <= 0) continue;
                double c = laneCentre == null ? 0 : laneCentre(a);
                for (int s = 0; s < width; s++)
                {
                    if (RockFree(s - half, c, laneHalf)) continue;
                    double v = Noise(seed, a, s, 4.0, 3.0, 11) * 0.8 + RiverNet.Hash01(seed, a, s, 13) * 0.2;
                    if (bias != 0 && half > 0) v -= SideWeight * Math.Sign(bias) * (s - half) / (double)half;
                    cells.Add((v, f, a, s));
                    fadeSum += f;
                }
            }
            if (cells.Count == 0 || fadeSum <= 0) return g;
            double p = Math.Min(MaxFill, Math.Clamp(target, 0, 1) * length * width / fadeSum);
            cells.Sort((x, y) => x.v != y.v ? x.v.CompareTo(y.v) : x.a != y.a ? x.a.CompareTo(y.a) : x.s.CompareTo(y.s));
            for (int i = 0; i < cells.Count; i++)
            {
                var c = cells[i];
                double u = (i + 0.5) / cells.Count;                 // rank: uniform, clumps kept (rank follows the noise)
                if (u < 1 - p * c.fade) continue;
                g[c.a, c.s] = Noise(seed, c.a, c.s, 3.0, 3.0, 17) < BoulderShare ? Rock.Boulder : Rock.Bar;
            }
            SplitBoulders(g);
            return g;
        }

        /// <summary>Boulder clumps (8-connected) larger than MaxBoulder keep their first MaxBoulder columns; the rest become bars, and a boulder never touches another.</summary>
        static void SplitBoulders(Rock[,] g)
        {
            int L = g.GetLength(0), W = g.GetLength(1);
            var seen = new bool[L, W];
            var queue = new Queue<(int, int)>();
            for (int a = 0; a < L; a++)
                for (int s = 0; s < W; s++)
                {
                    if (g[a, s] != Rock.Boulder || seen[a, s]) continue;
                    int kept = 0;
                    queue.Enqueue((a, s)); seen[a, s] = true;
                    while (queue.Count > 0)
                    {
                        var (ca, cs) = queue.Dequeue();
                        if (kept < MaxBoulder) kept++; else g[ca, cs] = Rock.Bar;
                        for (int da = -1; da <= 1; da++)
                            for (int ds = -1; ds <= 1; ds++)
                            {
                                int na = ca + da, ns = cs + ds;
                                if (na < 0 || ns < 0 || na >= L || ns >= W || seen[na, ns] || g[na, ns] != Rock.Boulder) continue;
                                seen[na, ns] = true; queue.Enqueue((na, ns));
                            }
                    }
                }
        }

        /// <summary>Smooth value noise in [0, 1): hashed lattice every <paramref name="stepA"/> rows and <paramref name="stepS"/> columns, smoothstep-blended.</summary>
        static double Noise(long seed, int a, int s, double stepA, double stepS, int salt)
        {
            double fa = a / stepA, fs = s / stepS;
            int ia = (int)Math.Floor(fa), isd = (int)Math.Floor(fs);
            double ta = fa - ia, ts = fs - isd;
            ta = ta * ta * (3 - 2 * ta); ts = ts * ts * (3 - 2 * ts);
            double h00 = RiverNet.Hash01(seed, ia, isd, salt), h10 = RiverNet.Hash01(seed, ia + 1, isd, salt);
            double h01 = RiverNet.Hash01(seed, ia, isd + 1, salt), h11 = RiverNet.Hash01(seed, ia + 1, isd + 1, salt);
            return (h00 * (1 - ta) + h10 * ta) * (1 - ts) + (h01 * (1 - ta) + h11 * ta) * ts;
        }
    }
}
