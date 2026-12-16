using System;
using System.Collections.Generic;

namespace RiverFeatures.Rivers
{
    /// <summary>
    /// 1.3.0-dev.2: open-sea protection for every channel and lake River Features adds (headwater lakes and their second
    /// outlets, braid side channels, oxbows, traces, delta arms). The sea test is the shoreline measure deltas already use
    /// (RiverHierarchySystem.ShoreDepth): the ocean map's blocks of submerged land less the ground's estimated rise above
    /// the sea, compared with DeltaShoreDepth. The ocean map only marks the open sea (Rivers' ocean layer, or the copy
    /// Watersheds writes into the game's maps), so inland rivers, oxbows and headwater lakes never count as sea.
    /// All functions are pure; <c>shore</c> takes Rivers-local points and returns the water depth (negative on land).
    /// </summary>
    public static class CoastGuard
    {
        /// <summary>Blocks between samples along a line.</summary>
        public const double Step = 8;

        /// <summary>Directions sampled around every point of a line (on the full radius and on half of it).</summary>
        const int Directions = 8;

        static bool IsSea(Func<P2, double> shore, P2 q, double shoreDepth)
        {
            double d = shore(q);
            return !double.IsNaN(d) && d >= shoreDepth;
        }

        /// <summary>
        /// Arc length along <paramref name="pts"/> of the first point whose disc of <paramref name="radius"/> holds open sea
        /// (the point itself, 8 directions on the full radius and 8 on half of it), or +infinity when the whole band is land.
        /// No sea test (null <paramref name="shore"/>) or no points: +infinity.
        /// </summary>
        public static double FirstSea(IReadOnlyList<P2> pts, double radius, Func<P2, double> shore, double shoreDepth, double step = Step)
        {
            if (shore == null || pts == null || pts.Count == 0) return double.PositiveInfinity;
            radius = Math.Max(0, radius);
            double arc = 0;
            if (DiscHasSea(pts[0], radius, shore, shoreDepth)) return 0;
            for (int k = 0; k + 1 < pts.Count; k++)
            {
                var a = pts[k]; var b = pts[k + 1];
                double len = (b - a).Length;
                int n = Math.Max(1, (int)Math.Ceiling(len / Math.Max(1, step)));
                for (int s = 1; s <= n; s++)
                {
                    var q = a + (b - a) * (s / (double)n);
                    if (DiscHasSea(q, radius, shore, shoreDepth)) return arc + len * s / n;
                }
                arc += len;
            }
            return double.PositiveInfinity;
        }

        static bool DiscHasSea(P2 q, double radius, Func<P2, double> shore, double shoreDepth)
        {
            if (IsSea(shore, q, shoreDepth)) return true;
            if (radius <= 0) return false;
            for (int d = 0; d < Directions; d++)
            {
                double ang = 2 * Math.PI * d / Directions;
                var u = new P2(Math.Cos(ang), Math.Sin(ang));
                if (IsSea(shore, q + u * radius, shoreDepth)) return true;
                if (IsSea(shore, q + u * (radius * 0.5), shoreDepth)) return true;
            }
            return false;
        }

        /// <summary>True when the band of <paramref name="radius"/> around the whole line is land (no open sea in it).</summary>
        public static bool OnLand(IReadOnlyList<P2> pts, double radius, Func<P2, double> shore, double shoreDepth, double step = Step)
            => double.IsPositiveInfinity(FirstSea(pts, radius, shore, shoreDepth, step));

        /// <summary>Arc length of the first point of the centre line itself in the open sea, or +infinity.</summary>
        public static double FirstSeaOnLine(IReadOnlyList<P2> pts, Func<P2, double> shore, double shoreDepth, double step = Step)
            => FirstSea(pts, 0, shore, shoreDepth, step);

        /// <summary>
        /// The longest unbroken run (blocks) of clearly dry land on the straight line from <paramref name="a"/> to
        /// <paramref name="b"/>: ground at least <paramref name="barrierRise"/> blocks above the sea (water depth at or
        /// below -barrierRise). A low, flat shore between two points of one coast gives a short run; a promontory or
        /// peninsula between two water bodies a long one.
        /// </summary>
        public static double LandRun(P2 a, P2 b, Func<P2, double> shore, double barrierRise, double step = Step)
        {
            if (shore == null) return 0;
            double len = (b - a).Length;
            int n = Math.Max(1, (int)Math.Ceiling(len / Math.Max(1, step)));
            double run = 0, best = 0, piece = len / n;
            for (int s = 0; s <= n; s++)
            {
                double d = shore(a + (b - a) * (s / (double)n));
                if (!double.IsNaN(d) && d <= -barrierRise) { run += s == 0 ? 0 : piece; best = Math.Max(best, run); }
                else run = 0;
            }
            return best;
        }

        /// <summary>Why a channel was refused by the coast guard.</summary>
        public enum Refusal { None, Early, OtherSea }

        /// <summary>
        /// The coast guard for a channel that must stay inland and rejoin a river (a headwater lake's second outlet, a braid
        /// side channel, an oxbow, a trace): its carved half-width plus <paramref name="clearance"/> blocks of land must
        /// separate it from the open sea along its whole length, so it can neither start in the sea, run out into it, nor
        /// cut through a coastal strip narrower than that.
        /// </summary>
        public static bool InlandOk(IReadOnlyList<P2> pts, double halfWidth, double clearance, Func<P2, double> shore, double shoreDepth)
            => OnLand(pts, Math.Max(0, halfWidth) + Math.Max(0, clearance), shore, shoreDepth);

        /// <summary>
        /// The coast guard for a delta arm (<paramref name="pts"/> from the apex to its end out at sea): the arm may reach the
        /// sea only at its own end, at its own river's mouth.
        /// <list type="bullet">
        /// <item>Early: its band (half-width + <paramref name="clearance"/>) touches the sea more than 4 x that radius before
        /// the arm's centre line does, i.e. it runs beside open water before its mouth (along a narrow coastal strip or a
        /// peninsula).</item>
        /// <item>OtherSea: the straight line from the river's own coast point <paramref name="riverCoast"/> to where the arm
        /// meets the sea crosses more than <paramref name="maxLandRun"/> blocks of clearly dry land (at least
        /// <paramref name="barrierRise"/> above the sea): the arm reaches a different water body behind a promontory.</item>
        /// </list>
        /// An arm that never reaches the sea is left to the delta planner (ArmNoSea). No sea test: always fine.
        /// </summary>
        public static Refusal DeltaArm(IReadOnlyList<P2> pts, double halfWidth, double clearance, Func<P2, double> shore, double shoreDepth,
            P2 riverCoast, double barrierRise, double maxLandRun)
        {
            if (shore == null || pts == null || pts.Count < 2) return Refusal.None;
            double seaAt = FirstSeaOnLine(pts, shore, shoreDepth);
            if (double.IsPositiveInfinity(seaAt)) return Refusal.None;
            double r = Math.Max(0, halfWidth) + Math.Max(0, clearance);
            double bandAt = FirstSea(pts, r, shore, shoreDepth);
            if (bandAt < seaAt - 4 * r - Step) return Refusal.Early;
            var seaPoint = PointAt(pts, seaAt);
            if (LandRun(riverCoast, seaPoint, shore, barrierRise) > maxLandRun) return Refusal.OtherSea;
            return Refusal.None;
        }

        /// <summary>The point at arc length <paramref name="s"/> along the line (clamped to its ends).</summary>
        public static P2 PointAt(IReadOnlyList<P2> pts, double s)
        {
            if (pts.Count == 0) return default;
            if (s <= 0) return pts[0];
            double arc = 0;
            for (int k = 0; k + 1 < pts.Count; k++)
            {
                double l = (pts[k + 1] - pts[k]).Length;
                if (arc + l >= s) return pts[k] + (pts[k + 1] - pts[k]) * (l > 1e-9 ? (s - arc) / l : 0);
                arc += l;
            }
            return pts[^1];
        }

        /// <summary>
        /// The arc length along a river line (lake or source end first) at which its band of half-width
        /// <paramref name="sizes"/>[k] + <paramref name="clearance"/> first reaches the sea; +infinity when never. A second
        /// outlet must rejoin the river above this point.
        /// </summary>
        public static double RiverReachesSea(IReadOnlyList<P2> line, IReadOnlyList<float> sizes, double clearance, Func<P2, double> shore, double shoreDepth)
        {
            if (shore == null || line == null || line.Count == 0) return double.PositiveInfinity;
            double arc = 0;
            for (int k = 0; k < line.Count; k++)
            {
                if (k > 0) arc += (line[k] - line[k - 1]).Length;
                double r = (sizes != null && k < sizes.Count ? sizes[k] : 0) + Math.Max(0, clearance);
                // Between vertices too: a long piece can pass the coast between two inland vertices.
                if (k > 0)
                {
                    var a = line[k - 1]; var b = line[k];
                    double len = (b - a).Length;
                    int n = Math.Max(1, (int)Math.Ceiling(len / Step));
                    for (int s = 1; s < n; s++)
                        if (DiscHasSea(a + (b - a) * (s / (double)n), r, shore, shoreDepth)) return arc - len + len * s / n;
                }
                if (DiscHasSea(line[k], r, shore, shoreDepth)) return arc;
            }
            return double.PositiveInfinity;
        }
    }
}
