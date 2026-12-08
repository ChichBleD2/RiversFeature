using System;
using System.Collections.Generic;

namespace RiverFeatures.Rivers
{
    /// <summary>
    /// 1.1 rapids: the centre line Rivers actually carves along a river node. Rivers does not carve a node as one straight
    /// line: it splits it into segmentsInRiver segments whose inner points are pushed up to segmentOffset blocks sideways
    /// (IL, RiverNode.BuildRiverSegments; rivers.json 3 and 40 by default) and carves around each segment's straight line
    /// (SampleSelf, RiverMath.DistanceToLine), with curved connectors at the joins. A rapid laid out across the node's
    /// straight Start -&gt; End axis could therefore have its open lane up to 40 blocks off the real channel, on the bank.
    /// <para>
    /// This is the one source of truth for where a column lies in a rapid, for Layer B (the bed cap and groove, in Rivers'
    /// sampling) and Layer C (rocks, in the chunk pass), whichever chunk asks: <see cref="Project"/> gives
    /// <c>along</c> = blocks along the chord from the first to the last point (a linear, seamless coordinate, the same as the
    /// node's straight axis) and <c>side</c> = signed distance from the carved polyline (positive to the left,
    /// cross(direction, point)), which is continuous across segment joins. Pure.
    /// </para>
    /// </summary>
    public sealed class RapidPath
    {
        readonly P2[] pts;
        readonly double ux, uz, chord;

        public RapidPath(IReadOnlyList<P2> points)
        {
            if (points == null || points.Count < 2) throw new ArgumentException("a path needs at least two points");
            var list = new List<P2> { points[0] };
            for (int i = 1; i < points.Count; i++)
                if ((points[i] - list[^1]).Length > 1e-6) list.Add(points[i]);
            if (list.Count < 2) list.Add(list[0] + new P2(0, 1));
            pts = list.ToArray();
            var d = pts[^1] - pts[0];
            chord = d.Length;
            if (chord < 1e-9) { d = pts[1] - pts[0]; chord = d.Length; }
            ux = d.X / chord; uz = d.Z / chord;
        }

        public IReadOnlyList<P2> Points => pts;
        /// <summary>Length of the chord (first to last point): the range of <c>along</c> over the path.</summary>
        public double Chord => chord;

        /// <summary>The path moved by <paramref name="by"/> (Rivers-local to world).</summary>
        public RapidPath Offset(P2 by)
        {
            var q = new P2[pts.Length];
            for (int i = 0; i < q.Length; i++) q[i] = pts[i] + by;
            return new RapidPath(q);
        }

        /// <summary>
        /// (blocks along the chord from the first point, signed distance from the polyline) of a point. Before the first and
        /// past the last point the end segments carry on as straight lines.
        /// </summary>
        public (double along, double side) Project(double x, double z)
        {
            double along = (x - pts[0].X) * ux + (z - pts[0].Z) * uz;
            return (along, Side(x, z));
        }

        /// <summary>Signed distance from the polyline (left positive): Lipschitz 1, so neighbouring columns differ by at most 1.4.</summary>
        public double Side(double x, double z)
        {
            double best = double.MaxValue, side = 0;
            int last = pts.Length - 2;
            for (int i = 0; i <= last; i++)
            {
                var a = pts[i]; var b = pts[i + 1];
                double dx = b.X - a.X, dz = b.Z - a.Z, len = Math.Sqrt(dx * dx + dz * dz);
                double sx = dx / len, sz = dz / len, px = x - a.X, pz = z - a.Z;
                double t = px * sx + pz * sz, tc = t;
                if (i > 0 && tc < 0) tc = 0;
                if (i < last && tc > len) tc = len;
                double cx = px - sx * tc, cz = pz - sz * tc;
                double dist = Math.Sqrt(cx * cx + cz * cz);
                if (dist < best - 1e-9)
                {
                    best = dist;
                    double cross = sx * pz - sz * px;
                    side = tc == t ? cross : (cross >= 0 ? dist : -dist);
                }
            }
            return side;
        }

        /// <summary>The point of the polyline whose <c>along</c> is <paramref name="along"/> (clamped to the path; the first such point).</summary>
        public P2 PointAtAlong(double along)
        {
            along = Math.Clamp(along, 0, chord);
            for (int i = 0; i < pts.Length - 1; i++)
            {
                double a0 = (pts[i].X - pts[0].X) * ux + (pts[i].Z - pts[0].Z) * uz;
                double a1 = (pts[i + 1].X - pts[0].X) * ux + (pts[i + 1].Z - pts[0].Z) * uz;
                if ((along - a0) * (along - a1) <= 0 && Math.Abs(a1 - a0) > 1e-9)
                    return pts[i] + (pts[i + 1] - pts[i]) * ((along - a0) / (a1 - a0));
            }
            return pts[0] + new P2(ux, uz) * along;
        }
    }
}
