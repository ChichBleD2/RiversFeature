using System;

namespace RiverFeatures
{
    /// <summary>
    /// Organic swamp outlines (pure, world-coordinate noise, so every chunk agrees on every column). Two parts, both scaled
    /// by SwampEdgeNoise (0 = the old shapes):
    ///  - Warp: the swamp mask is sampled at a point pushed up to WarpBlocks x strength away by smooth noise (two
    ///    wavelengths), which turns the round blobs of the low-frequency mask into lobed, irregular patches.
    ///  - Inset: the edge fade (distance to locked ground: rivers, coast, slopes, structures) loses up to InsetShare x
    ///    strength of its weight where a second noise is high, so the edge along a straight river band or coast wanders
    ///    in and out instead of running parallel to it.
    /// Both only move a swamp edge inward or sideways inside the same allowed ground: no new ground becomes swamp, and the
    /// soil, height, slope, rain, water-pocket and seam rules apply unchanged.
    /// </summary>
    public static class SwampEdges
    {
        /// <summary>Largest sideways push of the mask sample at strength 1 (blocks).</summary>
        public const double WarpBlocks = 28;
        /// <summary>Largest share of the edge weight removed at strength 1.</summary>
        public const double InsetShare = 0.6;
        const double WarpLong = 72, WarpShort = 26, InsetWave = 18;

        /// <summary>Where the swamp mask is sampled for world column (x, z): the column itself at strength 0.</summary>
        public static (double X, double Z) Warp(long seed, double x, double z, double strength)
        {
            double k = Math.Clamp(double.IsNaN(strength) ? 0 : strength, 0, 1) * WarpBlocks;
            if (k <= 0) return (x, z);
            double dx = 0.7 * Signed(seed ^ 0x51A3D7L, x / WarpLong, z / WarpLong, 1) + 0.3 * Signed(seed ^ 0x51A3D7L, x / WarpShort, z / WarpShort, 2);
            double dz = 0.7 * Signed(seed ^ 0x2C9B61L, x / WarpLong, z / WarpLong, 3) + 0.3 * Signed(seed ^ 0x2C9B61L, x / WarpShort, z / WarpShort, 4);
            return (x + dx * k, z + dz * k);
        }

        /// <summary>Share of the edge weight removed at world column (x, z): 0..InsetShare x strength.</summary>
        public static double Inset(long seed, double x, double z, double strength)
        {
            double s = Math.Clamp(double.IsNaN(strength) ? 0 : strength, 0, 1);
            if (s <= 0) return 0;
            double n = 0.65 * WaterRules.ValueNoise(seed ^ 0x7E11A5L, x / InsetWave, z / InsetWave, 5)
                     + 0.35 * WaterRules.ValueNoise(seed ^ 0x7E11A5L, x / (InsetWave * 0.45), z / (InsetWave * 0.45), 6);
            return InsetShare * s * Math.Clamp(n, 0, 1);
        }

        /// <summary>
        /// The edge weight after the inset: (fade - inset) / (1 - inset), clamped to 0..1. Never above the old fade, 0 where the
        /// old fade was 0 (locked ground stays locked), and 1 deep inside where the old fade was 1.
        /// </summary>
        public static double Shape(double fade, double inset)
        {
            if (!(fade > 0)) return 0;
            if (!(inset > 0)) return Math.Min(1, fade);
            if (inset >= 1) return fade >= 1 ? 1 : 0;
            return Math.Clamp((fade - inset) / (1 - inset), 0, Math.Min(1, fade));
        }

        /// <summary>1.1.0-dev.27: how far the full-weight line moves in toward locked ground per unit of inset (see EdgeWeight).</summary>
        public const double ReachPerInset = 1.4;

        /// <summary>
        /// 1.1.0-dev.27 (5199,3573: rectangular swamps on flat ground): the swamp weight at <paramref name="dist"/> blocks from the
        /// nearest locked column. Before, Shape only lowered the weight inside the fade band; the full weight (and so, on flat
        /// ground where the cut is a single block, the whole ground drop) still began exactly <paramref name="margin"/> blocks
        /// from locked ground, so the drop ran as a straight wall parallel to a structure keep-out rectangle, a river band or the
        /// coast. Now the full weight is reached at margin x (1 - ReachPerInset x inset) (at least 1 block), so the noise moves
        /// the drop line itself in and out; Shape then trims the weak edge as before. 0 at or inside locked ground (dist &lt;= 0),
        /// never above 1, and the old Shape(Fade(dist, margin), 0) when inset is 0. Pure.
        /// </summary>
        public static double EdgeWeight(double dist, double margin, double inset)
        {
            if (double.IsNaN(dist) || dist <= 0) return 0;
            if (margin <= 0) return 1;
            double i = double.IsNaN(inset) ? 0 : Math.Clamp(inset, 0, 1);
            double fullAt = Math.Max(1, margin * (1 - ReachPerInset * i));
            return Shape(TerrainGuard.Fade(dist, fullAt), i);
        }

        static double Signed(long seed, double x, double z, int salt) => 2 * WaterRules.ValueNoise(seed, x, z, salt) - 1;
    }
}
