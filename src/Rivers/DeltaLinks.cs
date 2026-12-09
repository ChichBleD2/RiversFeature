using System;
using System.Collections.Generic;

namespace RiverFeatures.Rivers
{
    /// <summary>
    /// 1.1.0-dev.18: cross-links of a Braided delta (Layer A, pure). Neighbouring arms of a Braided delta are joined by
    /// narrower channels that leave one arm and run diagonally downstream into the next, so the delta reads as an
    /// anastomosing net of channels with bars between them instead of a few arms around one big island. A link never heads
    /// more than <see cref="MaxHeadingDegrees"/> off the sea direction (no transverse cuts across the delta), bends gently
    /// (a quadratic curve), keeps land between itself and every other arm and link, and stays on low ground.
    /// </summary>
    public static class DeltaLinks
    {
        public const double MaxHeadingDegrees = 55, Step = 8, EndKeep = 12;

        /// <summary>One link: its points from its downstream end (on arm <paramref name="To"/>) to its upstream end (on arm
        /// <paramref name="From"/>), as chains are built, and its half-width.</summary>
        public sealed record Link(List<P2> Points, float Size, int From, int To);

        /// <summary>
        /// Links between neighbouring arms. <paramref name="arms"/>: each arm's path from the apex to the sea;
        /// <paramref name="sizes"/>: their half-widths; <paramref name="wet"/>: arms that carry water (dry arms get none);
        /// <paramref name="perPair"/>: links tried per pair of neighbouring arms (directions alternate). Pure.
        /// </summary>
        public static List<Link> Plan(IReadOnlyList<List<P2>> arms, IReadOnlyList<float> sizes, IReadOnlyList<bool> wet, P2 apex, P2 seaDir,
            double gap, int perPair, float minSize, Func<int, double> rnd, Func<List<P2>, bool> tooHigh)
        {
            var result = new List<Link>();
            if (arms == null || arms.Count < 2 || seaDir.Length < 0.5) return result;
            seaDir = seaDir.Normalized();
            // Arms ordered by their angle about the apex (from the sea direction), so neighbours are found.
            var order = new List<(double ang, int i)>();
            for (int i = 0; i < arms.Count; i++)
            {
                if (arms[i] == null || arms[i].Count < 2 || !wet[i]) continue;
                var d = (arms[i][^1] - apex).Normalized();
                order.Add((Math.Atan2(P2.Cross(seaDir, d), P2.Dot(seaDir, d)), i));
            }
            order.Sort((a, b) => a.ang.CompareTo(b.ang));
            double cosMax = Math.Cos(MaxHeadingDegrees * Math.PI / 180);
            int salt = 0;
            for (int n = 0; n + 1 < order.Count; n++)
            {
                for (int t = 0; t < perPair; t++)
                {
                    bool flip = (n + t) % 2 == 1;
                    int a = flip ? order[n + 1].i : order[n].i, b = flip ? order[n].i : order[n + 1].i;
                    var link = TryLink(arms, sizes, a, b, seaDir, gap, minSize, cosMax, result, t, rnd(salt++), rnd(salt++), rnd(salt++), tooHigh);
                    if (link != null) result.Add(link);
                }
            }
            return result;
        }

        static Link TryLink(IReadOnlyList<List<P2>> arms, IReadOnlyList<float> sizes, int a, int b, P2 seaDir, double gap, float minSize,
            double cosMax, List<Link> placed, int t, double r0, double r1, double r2, Func<List<P2>, bool> tooHigh)
        {
            var A = arms[a]; var B = arms[b];
            double la = RiverNet.PathLength(A), lb = RiverNet.PathLength(B);
            if (la < 48 || lb < 48) return null;
            float size = Math.Max(minSize, Math.Min(sizes[a], sizes[b]) * (float)(0.45 + 0.25 * r2));
            // Upstream end on A: a quarter to two thirds down the arm (later tries further down).
            double fa = Math.Clamp(0.22 + 0.2 * t + 0.25 * r0, 0.15, 0.7);
            var pa = RiverNet.PointAlong(A, fa * la);
            // Downstream end on B: past the point level with pa by 1.0..1.6 x the distance across, so the link heads seaward.
            double across = BraidNet.DistToPolyline(pa, B);
            double sb = NearestArc(B, pa) + across * (1.0 + 0.6 * r1);
            if (sb > lb - EndKeep - size) return null;
            var pb = RiverNet.PointAlong(B, sb);
            var chord = pb - pa; double len = chord.Length;
            if (len < 32) return null;
            // A gentle bend: a quadratic curve whose control point sits 0..15% of the chord off its middle.
            var mid = (pa + pb) * 0.5 + new P2(-chord.Z, chord.X).Normalized() * (len * 0.15 * (r2 * 2 - 1));
            var pts = new List<P2>();
            int steps = Math.Max(3, (int)Math.Ceiling(len / Step));
            for (int k = steps; k >= 0; k--)   // downstream end (pb) first
            {
                double u = k / (double)steps;
                pts.Add(pa * ((1 - u) * (1 - u)) + mid * (2 * u * (1 - u)) + pb * (u * u));
            }
            for (int k = 0; k + 1 < pts.Count; k++)
            {
                var d = (pts[k] - pts[k + 1]).Normalized();   // the flow runs from the upstream end to the downstream end
                if (P2.Dot(d, seaDir) < cosMax) return null;
            }
            if (BraidNet.MaxTurn(pts) > 30) return null;
            // Land between the link and every channel it does not join, and away from its own arms except at its two ends.
            for (int k = 1; k + 1 < pts.Count; k++)
            {
                var p = pts[k];
                // Its own two arms: checked over the middle third only (it leaves and joins them at a low angle).
                bool middle = k >= pts.Count * 0.33 && k <= pts.Count * 0.67;
                bool nearA = !middle, nearB = !middle;
                for (int j = 0; j < arms.Count; j++)
                {
                    if (arms[j] == null || arms[j].Count < 2) continue;
                    if ((j == a && nearA) || (j == b && nearB)) continue;
                    double keep = (j == a || j == b ? 4 : gap) + sizes[j] + size;
                    if (BraidNet.DistToPolyline(p, arms[j]) < keep) return null;
                }
                foreach (var o in placed)
                    if (BraidNet.DistToPolyline(p, o.Points) < gap + o.Size + size) return null;
            }
            if (tooHigh != null && tooHigh(pts)) return null;
            return new Link(pts, size, a, b);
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
    }
}
