using System;
using System.Collections.Generic;

namespace RiverFeatures.Rivers
{
    /// <summary>
    /// 1.1 rapids, Layer C: where the rocks of a rapid go. A grid over the rapid (rows along the river, columns across it,
    /// the centre column on the rapid's axis) gets scattered rock features: low gravel or cobble bars on the bed (under the
    /// water) and boulders (1 to <see cref="MaxBoulder"/> columns each, apart from each other) that reach the water surface.
    /// Features cover the target share of the grid (0.25 to 0.45 is sensible), placed in clumps by value noise, never in the
    /// open lane (<see cref="LaneHalf"/> columns each side of the centre), so every cross-section keeps a lane of open water
    /// at least 2 x LaneHalf + 1 blocks wide. With lateral flow (RapidCorridor) the lane follows the corridor and the rocks
    /// gather on the side away from it. Pure and deterministic.
    /// </summary>
    public static class RapidRocks
    {
        public enum Rock : byte { None, Bar, Boulder }

        /// <summary>Columns each side of the centre kept free of rocks: the open lane is 2 x LaneHalf + 1 = 5 blocks wide.</summary>
        public const int LaneHalf = 2;
        /// <summary>Largest boulder, in columns.</summary>
        public const int MaxBoulder = 3;
        /// <summary>Share of rock features that are boulders (the rest are bars on the bed).</summary>
        public const double BoulderShare = 0.4;
        /// <summary>At most this share of the columns outside the lane gets a feature (narrow rivers stay passable at the sides too).</summary>
        public const double MaxOffLaneFill = 0.8;
        /// <summary>Lateral flow: how strongly rocks favour the side away from the corridor (added to the noise across the half-width).</summary>
        public const double SideWeight = 0.35;

        /// <summary>A column <paramref name="x"/> blocks across (signed) is in the open lane centred on <paramref name="centre"/>: at least 2 x LaneHalf + 1 columns.</summary>
        public static bool InLane(int x, double centre) => Math.Abs(x - centre) <= LaneHalf + 0.5;

        /// <summary>
        /// Rock grid [row along, column across] for a rapid <paramref name="length"/> rows long and 2 x <paramref name="half"/> + 1
        /// columns wide (column <paramref name="half"/> is the centre). <paramref name="target"/>: share of all cells with a feature.
        /// Lateral flow: <paramref name="laneCentre"/> (row -&gt; signed blocks across, column - half) moves the open lane with the
        /// corridor (null = centred), and <paramref name="bias"/> (+1 corridor on the positive side, -1 negative, 0 none) packs
        /// more rocks on the opposite side and fewer on the corridor side.
        /// </summary>
        public static Rock[,] Place(int length, int half, long seed, double target, Func<int, double> laneCentre = null, int bias = 0)
        {
            length = Math.Max(0, length); half = Math.Max(0, half);
            int width = 2 * half + 1;
            var g = new Rock[length, width];
            if (length == 0) return g;

            var cells = new List<(double v, int a, int s)>();
            for (int a = 0; a < length; a++)
            {
                double c = laneCentre == null ? 0 : laneCentre(a);
                for (int s = 0; s < width; s++)
                {
                    if (InLane(s - half, c)) continue;
                    double v = Noise(seed, a, s, 4.0, 3.0, 11) * 0.8 + RiverNet.Hash01(seed, a, s, 13) * 0.2;
                    if (bias != 0 && half > 0) v -= SideWeight * Math.Sign(bias) * (s - half) / (double)half;
                    cells.Add((v, a, s));
                }
            }
            int k = (int)Math.Round(Math.Clamp(target, 0, 1) * length * width);
            k = Math.Min(k, (int)(cells.Count * MaxOffLaneFill));
            if (k <= 0) return g;
            cells.Sort((x, y) => y.v != x.v ? y.v.CompareTo(x.v) : x.a != y.a ? x.a.CompareTo(y.a) : x.s.CompareTo(y.s));
            for (int i = 0; i < k; i++)
            {
                var c = cells[i];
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
