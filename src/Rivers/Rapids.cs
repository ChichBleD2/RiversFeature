using System;
using System.Collections.Generic;

namespace RiverFeatures.Rivers
{
    /// <summary>Options for rapids (1.1, behind HierarchyConfig.RapidsEnabled).</summary>
    public sealed class RapidOptions
    {
        /// <summary>Chance per eligible river node (steep enough, wide enough, clear of everything) of a rapid band.</summary>
        public double Chance = 0.35;
        /// <summary>
        /// Least ground slope along the node for a rapid, in blocks of estimated ground height per block (TerrainRules.SlopeAlong
        /// max, hi estimate, sampled every 10 blocks on the banks, BankMargin out): 0.08 = 0.8 blocks over 10 blocks.
        /// </summary>
        public double MinSlope = 0.08;
        /// <summary>Steepest ground slope still used (steeper ground is left to Rivers as it is).</summary>
        public double MaxSlope = 1.0;
        /// <summary>Blocks beyond the channel edge where the bank slope is sampled.</summary>
        public double BankMargin = 10;
        /// <summary>No rapids on narrower channels (Rivers' size, half-width).</summary>
        public float MinRiverSize = 6;
        public int MaxPerRiver = 3;
        /// <summary>Length of the shallow band itself (blocks along the river).</summary>
        public double BandMin = 24, BandMax = 64;
        /// <summary>Ramp into and out of the band (blocks): the bed rises over it, so no step is taller than one block.</summary>
        public double RampMin = 8, RampMax = 16;
        /// <summary>Least distance (blocks) from a rapid to mouths, confluences, lakes, the caller's features and other rapids.</summary>
        public double KeepClear = 150;
        /// <summary>Water depth over the band (blocks below the water surface).</summary>
        public int BedDepth = 1;
        /// <summary>
        /// Least distance (blocks) from the rapid to each end of its node: past the ramps the cap keeps rising (MaxRise blocks per
        /// block) until it reaches Rivers' own depth, which must happen inside the node so the bed meets the river upstream and
        /// downstream without a step at the node boundary.
        /// </summary>
        public double EndMargin = 40;
        /// <summary>Extra depth (blocks) of a narrow groove along the channel centre through the band, so a deeper lane always stays open.</summary>
        public int ThalwegDepth = 2;
    }

    /// <summary>
    /// One rapid: on node <see cref="Node"/>, along its axis (Rivers-local), the shallow band runs from <see cref="BandFrom"/>
    /// to <see cref="BandTo"/> blocks past the node's Start (downstream end), with ramps of <see cref="RampIn"/> (downstream
    /// side) and <see cref="RampOut"/> (upstream side) around it. <see cref="Corridor"/>: where the main flow runs across it (lateral
    /// flow, in the rapid's own frame from A).
    /// </summary>
    public readonly record struct Rapid(int Node, double BandFrom, double BandTo, double RampIn, double RampOut, float Size, P2 A, P2 B, P2 Mid, RapidCorridor Corridor = null);

    /// <summary>
    /// Rapids (1.1). Rivers keeps every river's water at sea level (its terrain fills carved air below seaLevel only, the top
    /// block at seaLevel - 1), so a rapid cannot be a drop in the water surface. It is a stretch where the BED rises to just
    /// under the water (a shallow, stony riffle), on river nodes whose banks show steep ground (the river cuts through a
    /// slope). The caller shallows the bed by capping Rivers' bank factor (DryChannels, band profile) and lays cracked rock and
    /// boulders in the terrain pass. Pure and deterministic.
    /// </summary>
    public static class Rapids
    {
        /// <param name="slopeOf">node -&gt; steepest bank ground slope along it (NaN = unknown).</param>
        /// <param name="keepClear">Points rapids keep KeepClear from (features already placed: deltas, oxbows, traces, braids).</param>
        /// <param name="exclude">node -&gt; true when it may not get a rapid (dry, already depth-capped); may be null.</param>
        /// <param name="rnd">(node, salt) -&gt; deterministic [0, 1).</param>
        public static List<Rapid> Plan(IReadOnlyList<NetNode> nodes, Hierarchy h, RapidOptions o, Func<int, double> slopeOf,
            IReadOnlyList<P2> keepClear, Func<int, bool> exclude, Func<int, int, double> rnd)
        {
            var result = new List<Rapid>();
            if (nodes == null || h == null || o == null || slopeOf == null || rnd == null || o.MaxPerRiver <= 0 || o.Chance <= 0) return result;

            var forbidden = new List<P2>();
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (n.IsLake) { forbidden.Add(n.Start); forbidden.Add(n.End); continue; }
                if (n.Parent < 0) forbidden.Add(n.Start);                  // mouth
                if (h.Children[i].Count >= 2) forbidden.Add(n.End);         // confluence
            }
            if (keepClear != null) forbidden.AddRange(keepClear);

            for (int i = 0; i < nodes.Count && result.Count < o.MaxPerRiver; i++)
            {
                var n = nodes[i];
                if (n.IsLake || Math.Min(n.StartSize, n.EndSize) < o.MinRiverSize) continue;
                if (exclude != null && exclude(i)) continue;
                if (rnd(i, 1) >= o.Chance) continue;
                double band = o.BandMin + (o.BandMax - o.BandMin) * rnd(i, 2);
                double rin = o.RampMin + (o.RampMax - o.RampMin) * rnd(i, 3);
                double rout = o.RampMin + (o.RampMax - o.RampMin) * rnd(i, 4);
                double total = rin + band + rout, len = n.Length;
                if (len < total + 2 * o.EndMargin) continue;
                double s0 = o.EndMargin + (len - total - 2 * o.EndMargin) * rnd(i, 5);              // where the downstream ramp starts
                var dir = n.UpDir;
                var a = n.Start + dir * s0; var b = n.Start + dir * (s0 + total);
                bool clear = true;
                foreach (var f in forbidden)
                    if (RiverNet.DistToSegment(f, a, b) < o.KeepClear) { clear = false; break; }
                if (!clear) continue;
                double s = slopeOf(i);
                if (double.IsNaN(s) || s < o.MinSlope || s > o.MaxSlope) continue;
                var mid = n.Start + dir * (s0 + rin + band * 0.5);
                float size = Math.Min(n.StartSize, n.EndSize);
                var corridor = RapidCorridor.Make(size, rin, rin + band, o.ThalwegDepth, rnd(i, 6), rnd(i, 7), rnd(i, 8));
                result.Add(new Rapid(i, s0 + rin, s0 + rin + band, rin, rout, size, a, b, mid, corridor));
                forbidden.Add(a); forbidden.Add(b); forbidden.Add(mid);
            }
            return result;
        }

        /// <summary>
        /// The band's depth cap (bank-factor units) at <paramref name="along"/> blocks past the node's Start: <paramref name="bandCap"/>
        /// inside the band, rising per block of distance outside it (<paramref name="rateIn"/> downstream of the band,
        /// <paramref name="rateOut"/> upstream) over the ramps and beyond, where it soon exceeds Rivers' own depth and stops
        /// mattering. With each rate at most one block's worth of bank factor, no two neighbouring columns differ by more than
        /// one block. Pure.
        /// </summary>
        public static double BandCap(double along, double bandFrom, double bandTo, double bandCap, double rateIn, double rateOut)
        {
            if (along < bandFrom) return bandCap + (bandFrom - along) * rateIn;
            if (along > bandTo) return bandCap + (along - bandTo) * rateOut;
            return bandCap;
        }

        /// <summary>
        /// Bank-factor cap that leaves <paramref name="waterDepth"/> blocks of water over the bed. Rivers (IL, NewGenTerra /
        /// RiversApi.ShouldBeCarved) keeps a column solid up to and including baseline - (int)(bankFactor x aboveSea), with
        /// baseline = sea + heightBoost, and fills carved air below sea with water (top block sea - 1). So the bed top is sea - 1 - waterDepth when
        /// (int)(cap x aboveSea) = heightBoost + 1 + waterDepth; the + 0.5 keeps the int truncation from losing a block.
        /// (Before 1.1.0 the rapid cap was (heightBoost + depth) / aboveSea: bed top at sea - 1, the water block itself, a dam.)
        /// </summary>
        public static double BedCap(int heightBoost, int aboveSea, int waterDepth)
            => (heightBoost + 1 + Math.Max(1, waterDepth) + 0.5) / (double)Math.Max(1, aboveSea);

        /// <summary>Top solid block of the bed under Rivers' carve for a bank factor (same arithmetic as Rivers, int truncation included).</summary>
        public static int BedTop(double bankFactor, int sea, int heightBoost, int aboveSea) => sea + heightBoost - (int)(bankFactor * aboveSea);

        /// <summary>Per-block rise of the cap over a ramp of <paramref name="ramp"/> blocks: MaxRise blocks per block up to 16, gentler for longer ramps.</summary>
        public static double RisePerBlock(double ramp, int aboveSea) => MaxRise / Math.Max(1, aboveSea) / Math.Max(1, ramp / 16.0);

        /// <summary>
        /// Steepest rise of the bed cap along the river, blocks per block (channel first: half a block, so the ramp plus the
        /// groove's sideways slope, at most ~0.48, never makes a step of two blocks between neighbouring columns).
        /// </summary>
        public const double MaxRise = 0.5;
    }
}
