using System;
using System.Collections.Generic;

namespace RiverFeatures.Rivers
{
    /// <summary>Small polyline helpers shared by the planners (pure).</summary>
    public static class Polylines
    {
        /// <summary>The polyline shifted sideways by <paramref name="d"/> (left of the direction of travel for d &gt; 0), per point.</summary>
        public static List<P2> Offset(IReadOnlyList<P2> line, double d)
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
    }
}
