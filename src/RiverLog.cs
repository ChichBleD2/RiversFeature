using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace RiverFeatures
{
    /// <summary>
    /// Every river whose network River Features finished this session, with its main-stem length, for /rffind river
    /// (checking the River length setting in the world). Recorded when Rivers sizes a river (after headwater trims and
    /// branch spacing, before deltas and oxbows are added), once per river: the first build of a region only (region-rebuild
    /// deduplication) and keyed by the mouth position as a second guard. Bounded (20000 rivers).
    /// </summary>
    public static class RiverLog
    {
        /// <summary>World block coordinates; Length along the main stem's nodes in blocks. 1.3.0-dev.3: Area = the whole tree's
        /// carved channel area in blocks² (RiverNet.MeasureTree; 0 = not measured), MaxWidth = widest channel in blocks,
        /// Tributaries = branches, Stem = main-stem points from the mouth up (x, z pairs, world blocks; null = not recorded).</summary>
        public readonly record struct River(int MouthX, int MouthZ, int SourceX, int SourceZ, int Length, int StemNodes, int TotalNodes,
            long Area = 0, int MaxWidth = 0, int Tributaries = 0, int[] Stem = null);

        static readonly ConcurrentDictionary<(int, int), River> rivers = new ConcurrentDictionary<(int, int), River>();
        public const int MaxRivers = 20000;

        /// <summary>Records a river unless one with the same mouth is already recorded. Returns whether it was added.</summary>
        public static bool Add(River r)
        {
            if (rivers.Count >= MaxRivers) return false;
            return rivers.TryAdd((r.MouthX, r.MouthZ), r);
        }

        public static void Clear() => rivers.Clear();
        public static int Count => rivers.Count;
        public static List<River> All() => rivers.Values.ToList();

        /// <summary>Rivers with min &lt;= Length &lt;= max (either bound may be null). Pure.</summary>
        public static List<River> Filter(IEnumerable<River> all, int? min, int? max) =>
            all.Where(r => (min == null || r.Length >= min) && (max == null || r.Length <= max)).ToList();

        /// <summary>"N rivers, main stem min / avg / max X / Y / Z blocks" (or "no rivers"). Pure.</summary>
        public static string Summary(IReadOnlyCollection<River> list)
        {
            if (list.Count == 0) return "no rivers";
            return list.Count + (list.Count == 1 ? " river" : " rivers") + ", main stem min / avg / max "
                + list.Min(r => r.Length) + " / " + (int)Math.Round(list.Average(r => r.Length)) + " / " + list.Max(r => r.Length) + " blocks";
        }

        /// <summary>
        /// Parses the optional bounds of /rffind river: none, a minimum, or a range (in either order). Accepts "8000",
        /// "8k", "8.5k". Returns false with an error message for anything else. Pure.
        /// </summary>
        public static bool TryParseRange(string a, string b, out int? min, out int? max, out string error)
        {
            min = max = null; error = null;
            if (string.IsNullOrWhiteSpace(a)) return true;
            if (!TryBlocks(a, out int x)) { error = "'" + a + "' is not a length in blocks (e.g. 8000 or 8k)"; return false; }
            if (string.IsNullOrWhiteSpace(b)) { min = x; return true; }
            if (!TryBlocks(b, out int y)) { error = "'" + b + "' is not a length in blocks (e.g. 9000 or 9k)"; return false; }
            min = Math.Min(x, y); max = Math.Max(x, y);
            return true;
        }

        static bool TryBlocks(string s, out int v)
        {
            v = 0; s = s.Trim().ToLowerInvariant();
            double k = 1;
            if (s.EndsWith("k")) { k = 1000; s = s.Substring(0, s.Length - 1); }
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) || d < 0 || d * k > 1e7) return false;
            v = (int)Math.Round(d * k);
            return true;
        }

        // ---------------------------------------------------------------- 1.3.0-dev.3: rivers by size

        /// <summary>What /rffind river searches by size: area or width in a range, or the largest / smallest by area.</summary>
        public enum SizeQuery { Area, Width, Largest, Smallest }

        /// <summary>The size query for a word (area, width, largest/biggest, smallest), or null for anything else. Pure.</summary>
        public static SizeQuery? ParseSizeQuery(string word)
        {
            switch (word?.Trim().ToLowerInvariant())
            {
                case "area": case "areas": return SizeQuery.Area;
                case "width": case "wide": case "widths": return SizeQuery.Width;
                case "largest": case "biggest": case "large": case "big": return SizeQuery.Largest;
                case "smallest": case "small": return SizeQuery.Smallest;
                default: return null;
            }
        }

        /// <summary>
        /// Parses the bounds of a size query: a minimum, or a range in either order. Numbers may end in k (thousand) or m
        /// (million), e.g. 250k or 1.5m blocks². Returns false with an error message for anything else. Pure.
        /// </summary>
        public static bool TryParseSizeRange(string a, string b, out long? min, out long? max, out string error)
        {
            min = max = null; error = null;
            if (string.IsNullOrWhiteSpace(a)) { error = "give a minimum, or a minimum and a maximum"; return false; }
            if (!TryAmount(a, out long x)) { error = "'" + a + "' is not a number (e.g. 250000, 250k or 1.5m)"; return false; }
            if (string.IsNullOrWhiteSpace(b)) { min = x; return true; }
            if (!TryAmount(b, out long y)) { error = "'" + b + "' is not a number (e.g. 500000, 500k or 2m)"; return false; }
            min = Math.Min(x, y); max = Math.Max(x, y);
            return true;
        }

        static bool TryAmount(string s, out long v)
        {
            v = 0; s = s.Trim().ToLowerInvariant().Replace("_", "");
            double k = 1;
            if (s.EndsWith("k")) { k = 1e3; s = s.Substring(0, s.Length - 1); }
            else if (s.EndsWith("m")) { k = 1e6; s = s.Substring(0, s.Length - 1); }
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) || double.IsNaN(d) || d < 0 || d * k > 1e13) return false;
            v = (long)Math.Round(d * k);
            return true;
        }

        /// <summary>The value a size query compares: area (blocks²) or widest channel (blocks). Pure.</summary>
        public static long SizeOf(River r, SizeQuery q) => q == SizeQuery.Width ? r.MaxWidth : r.Area;

        /// <summary>Rivers whose area (or width) is in min..max (either bound may be null); unmeasured rivers (area 0) never match. Pure.</summary>
        public static List<River> FilterSize(IEnumerable<River> all, SizeQuery q, long? min, long? max) =>
            all.Where(r => r.Area > 0 && (min == null || SizeOf(r, q) >= min) && (max == null || SizeOf(r, q) <= max)).ToList();

        /// <summary>
        /// The point of the river nearest (px, pz): on its main stem when recorded (between the stem points too), else its
        /// mouth or source. Returns the distance. Pure.
        /// </summary>
        public static double Nearest(River r, int px, int pz, out int x, out int z)
        {
            x = r.MouthX; z = r.MouthZ;
            double best = Dist2(r.MouthX, r.MouthZ, px, pz);
            double ds = Dist2(r.SourceX, r.SourceZ, px, pz);
            if (ds < best) { best = ds; x = r.SourceX; z = r.SourceZ; }
            var s = r.Stem;
            if (s != null)
                for (int k = 0; k + 3 < s.Length; k += 2)
                {
                    double ax = s[k], az = s[k + 1], bx = s[k + 2], bz = s[k + 3];
                    double dx = bx - ax, dz = bz - az, l2 = dx * dx + dz * dz;
                    double t = l2 < 1e-9 ? 0 : Math.Clamp(((px - ax) * dx + (pz - az) * dz) / l2, 0, 1);
                    double qx = ax + dx * t, qz = az + dz * t;
                    double d = Dist2(qx, qz, px, pz);
                    if (d < best) { best = d; x = (int)Math.Round(qx); z = (int)Math.Round(qz); }
                }
            return Math.Sqrt(best);
        }

        static double Dist2(double ax, double az, double bx, double bz) => (ax - bx) * (ax - bx) + (az - bz) * (az - bz);

        /// <summary>Compass direction from (px, pz) to (x, z), as the game shows it (north = -Z, east = +X). Pure.</summary>
        public static string Direction(int px, int pz, int x, int z)
        {
            double dx = x - px, dz = z - pz;
            if (Math.Abs(dx) < 1 && Math.Abs(dz) < 1) return "here";
            double deg = Math.Atan2(dx, -dz) * 180 / Math.PI;   // 0 = north, 90 = east
            if (deg < 0) deg += 360;
            string[] names = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            return names[(int)Math.Round(deg / 45) % 8];
        }

        /// <summary>"412,300 blocks² (0.41 km²)". Pure.</summary>
        public static string AreaText(long area) =>
            area.ToString("N0", CultureInfo.InvariantCulture) + " blocks² (" + (area / 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " km²)";

        /// <summary>
        /// The /rffind river reply for a size query (pure), relative to the player at (px, pz). Scope as <see cref="Reply"/>:
        /// rivers whose nearest point is within <see cref="NearRadius"/> blocks, or the whole session with
        /// <paramref name="everywhere"/>. Area / Width: the matching rivers nearest the player; Largest / Smallest: by area.
        /// Each line: area, main-stem length, widest channel, tributaries, distance and direction to the nearest main-stem
        /// point, that point and the mouth (absolute X,Z and map X,Z).
        /// </summary>
        public static string SizeReply(IReadOnlyCollection<River> all, SizeQuery q, long? min, long? max, int px, int pz, int mapCentreX, int mapCentreZ,
            bool everywhere = false, int take = 8)
        {
            if (all.Count == 0)
                return "No rivers recorded this session yet. Rivers are recorded when Rivers builds a region (when its first chunks generate): explore, then ask again.";
            var measured = all.Where(r => r.Area > 0).ToList();
            double Near(River r) => Nearest(r, px, pz, out _, out _);
            var scope = everywhere ? measured : measured.Where(r => Near(r) <= NearRadius).ToList();
            var sb = new StringBuilder();
            string where = everywhere ? "this session (everywhere)" : "within " + NearRadius + " blocks of you (" + px + "," + pz + ", map " + (px - mapCentreX) + ", " + (pz - mapCentreZ) + ")";
            if (scope.Count == 0)
                return sb.Append("No measured river ").Append(where).Append(". Rivers are measured when Rivers builds their region (1.3.0-dev.3 and later); explore here and ask again, or use '/rffind river all ...'.").ToString();
            List<River> hits;
            string unit = q == SizeQuery.Width ? " blocks wide" : " blocks²";
            if (q == SizeQuery.Area || q == SizeQuery.Width)
            {
                hits = FilterSize(scope, q, min, max);
                sb.Append(hits.Count).Append(hits.Count == 1 ? " river " : " rivers ").Append(where).Append(" with ")
                  .Append(q == SizeQuery.Width ? "widest channel " : "area ").Append(min?.ToString("N0", CultureInfo.InvariantCulture) ?? "0")
                  .Append(max != null ? ".." + max.Value.ToString("N0", CultureInfo.InvariantCulture) : "+").Append(unit)
                  .Append(" (of ").Append(scope.Count).Append(" measured)");
                if (hits.Count == 0) return sb.Append('.').ToString();
                hits = hits.OrderBy(Near).Take(take).ToList();
                sb.Append("; nearest:");
            }
            else
            {
                bool largest = q == SizeQuery.Largest;
                hits = (largest ? scope.OrderByDescending(r => r.Area) : scope.OrderBy(r => r.Area)).ThenBy(Near).Take(take).ToList();
                sb.Append(largest ? "Largest" : "Smallest").Append(" rivers by area ").Append(where).Append(" (of ").Append(scope.Count).Append(" measured):");
            }
            foreach (var r in hits)
            {
                double d = Nearest(r, px, pz, out int nx, out int nz);
                sb.Append('\n').Append(AreaText(r.Area)).Append(", main stem ").Append(r.Length).Append(" blocks, up to ").Append(r.MaxWidth)
                  .Append(" wide, ").Append(r.Tributaries).Append(r.Tributaries == 1 ? " tributary" : " tributaries")
                  .Append("; ").Append((int)d).Append(" blocks ").Append(Direction(px, pz, nx, nz))
                  .Append(" at ").Append(nx).Append(',').Append(nz).Append(" (map ").Append(nx - mapCentreX).Append(", ").Append(nz - mapCentreZ).Append(')')
                  .Append("; mouth ").Append(r.MouthX).Append(',').Append(r.MouthZ).Append(" (map ").Append(r.MouthX - mapCentreX).Append(", ").Append(r.MouthZ - mapCentreZ).Append(')');
            }
            return sb.ToString();
        }

        /// <summary>The /rffind river usage text (units included).</summary>
        public const string Usage =
            "/rffind river [all] [min] [max] - rivers by main-stem length in blocks (8000, 5k 9k)\n"
            + "/rffind river [all] area <min> [max] - rivers whose whole carved channel area (main stem + tributaries, lakes not counted) is in range, in blocks² (1 block = 1 m; 250k, 1.5m)\n"
            + "/rffind river [all] width <min> [max] - rivers whose widest channel is in range, in blocks\n"
            + "/rffind river [all] largest | smallest - rivers by area\n"
            + "Without 'all': rivers within 24000 blocks of you; each line gives distance and direction to the nearest main-stem point.";

        /// <summary>
        /// Rivers whose mouth or source lies within this many blocks of the player count as "near you" for /rffind river.
        /// Rivers builds a whole region's network (32768 blocks wide) when its first chunks generate, so after a long
        /// teleport the rivers around the new spot appear as soon as chunks load there.
        /// </summary>
        public const int NearRadius = 24000;

        /// <summary>Distance (blocks) from (px, pz) to the river's mouth or source, whichever is nearer. Pure.</summary>
        public static double Distance(River r, int px, int pz)
        {
            double dm = Math.Sqrt((double)(r.MouthX - px) * (r.MouthX - px) + (double)(r.MouthZ - pz) * (r.MouthZ - pz));
            double ds = Math.Sqrt((double)(r.SourceX - px) * (r.SourceX - px) + (double)(r.SourceZ - pz) * (r.SourceZ - pz));
            return Math.Min(dm, ds);
        }

        /// <summary>
        /// The /rffind river reply (pure). Everything is relative to the player at (px, pz): only rivers within
        /// <see cref="NearRadius"/> of the player (mouth or source) are listed, unless <paramref name="everywhere"/>
        /// ('/rffind river all'). No bounds: the longest of those; bounds: the matching ones nearest the player. At most
        /// <paramref name="take"/> lines. Positions as the other /rffind lines: absolute X,Z and map X,Z (relative to the map
        /// centre, as the HUD shows); distances from the player. When nothing is recorded near the player yet (a far teleport
        /// into ungenerated land), the reply says so instead of listing far-off rivers.
        /// </summary>
        public static string Reply(IReadOnlyCollection<River> all, int? min, int? max, int px, int pz, int mapCentreX, int mapCentreZ,
            bool everywhere = false, int take = 8)
        {
            var sb = new StringBuilder();
            double Dist(River r) => Distance(r, px, pz);
            if (all.Count == 0)
                return "No rivers recorded this session yet. Rivers are recorded when Rivers builds a region (when its first chunks generate): explore, then ask again.";
            var scope = everywhere ? all.ToList() : all.Where(r => Dist(r) <= NearRadius).ToList();
            string where = everywhere ? "this session (everywhere)" : "within " + NearRadius + " blocks of you (" + px + "," + pz + ", map " + (px - mapCentreX) + ", " + (pz - mapCentreZ) + ")";
            sb.Append("Rivers ").Append(where).Append(": ").Append(Summary(scope)).Append('.');
            if (!everywhere) sb.Append(" Whole session: ").Append(Summary(all)).Append('.');
            if (scope.Count == 0)
            {
                var nearest = all.OrderBy(Dist).First();
                return sb.Append("\nNo river has been generated near you yet: Rivers builds a region's rivers when its first chunks generate, so look around here (let chunks load) and ask again.")
                    .Append(" The nearest recorded river is ").Append((int)Dist(nearest)).Append(" blocks away; '/rffind river all' lists the whole session.").ToString();
            }
            bool ranged = min != null || max != null;
            var hits = ranged ? Filter(scope, min, max) : scope;
            if (ranged)
            {
                sb.Append("\nMain stem ").Append(min != null ? min.ToString() : "0").Append(max != null ? ".." + max : "+").Append(" blocks")
                  .Append(everywhere ? "" : " near you").Append(": ").Append(Summary(hits)).Append('.');
                if (hits.Count == 0) return sb.ToString();
                hits = hits.OrderBy(Dist).Take(take).ToList();
                sb.Append(" Nearest:");
            }
            else
            {
                hits = hits.OrderByDescending(r => r.Length).ThenBy(Dist).Take(take).ToList();
                sb.Append(" Longest:");
            }
            foreach (var r in hits)
            {
                double dm = Math.Sqrt((double)(r.MouthX - px) * (r.MouthX - px) + (double)(r.MouthZ - pz) * (r.MouthZ - pz));
                double ds = Math.Sqrt((double)(r.SourceX - px) * (r.SourceX - px) + (double)(r.SourceZ - pz) * (r.SourceZ - pz));
                sb.Append('\n').Append(r.Length).Append(" blocks (").Append(r.StemNodes).Append(" stem nodes, ").Append(r.TotalNodes).Append(" total)")
                  .Append(" mouth ").Append(r.MouthX).Append(',').Append(r.MouthZ)
                  .Append(" (map ").Append(r.MouthX - mapCentreX).Append(", ").Append(r.MouthZ - mapCentreZ).Append("), ").Append((int)dm).Append(" blocks away")
                  .Append("; source ").Append(r.SourceX).Append(',').Append(r.SourceZ)
                  .Append(" (map ").Append(r.SourceX - mapCentreX).Append(", ").Append(r.SourceZ - mapCentreZ).Append("), ").Append((int)ds).Append(" blocks away");
            }
            return sb.ToString();
        }
    }
}
