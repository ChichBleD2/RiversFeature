using System;
using System.Linq;
using RiverFeatures;
using Xunit;

namespace RiverFeatures.Tests
{
    /// <summary>Organic swamp outlines (SwampEdges): warp of the mask sample and the edge inset.</summary>
    public class SwampEdgeTests
    {
        [Fact]
        public void Strength_zero_keeps_the_old_shapes()
        {
            Assert.Equal((100.0, -40.0), SwampEdges.Warp(7, 100, -40, 0));
            Assert.Equal(0, SwampEdges.Inset(7, 100, -40, 0));
            Assert.Equal(0.37, SwampEdges.Shape(0.37, 0), 9);
        }

        [Fact]
        public void Warp_moves_samples_by_at_most_the_limit_and_varies_smoothly()
        {
            double maxMove = 0, maxStep = 0, moved = 0;
            var prev = SwampEdges.Warp(11, 0, 0, 1);
            for (int x = 1; x <= 4000; x++)
            {
                var (px, pz) = SwampEdges.Warp(11, x, 3 * x % 977, 1);
                double m = Math.Sqrt((px - x) * (px - x) + (pz - 3 * x % 977) * (pz - 3 * x % 977));
                maxMove = Math.Max(maxMove, m);
                if (m > 4) moved++;
            }
            for (int x = 1; x <= 2000; x++)
            {
                var cur = SwampEdges.Warp(11, x, 50, 1);
                maxStep = Math.Max(maxStep, Math.Abs((cur.X - x) - (prev.X - (x - 1))));
                prev = SwampEdges.Warp(11, x, 50, 1);
            }
            Assert.True(maxMove <= SwampEdges.WarpBlocks * Math.Sqrt(2) + 1e-9, "move " + maxMove);
            Assert.True(moved > 2000, "most samples are pushed noticeably");
            Assert.True(maxStep < 3, "neighbouring columns warp almost alike (no speckle): " + maxStep);
        }

        [Fact]
        public void Inset_only_shrinks_the_edge_and_never_unlocks_ground()
        {
            for (int k = 0; k <= 100; k++)
            {
                double fade = k / 100.0;
                for (int j = 0; j <= 10; j++)
                {
                    double inset = j * SwampEdges.InsetShare / 10;
                    double w = SwampEdges.Shape(fade, inset);
                    Assert.InRange(w, 0, fade + 1e-12);   // never more swamp than before
                }
            }
            Assert.Equal(0, SwampEdges.Shape(0, 0.3));      // locked stays locked
            Assert.Equal(1, SwampEdges.Shape(1, 0.6), 9);   // the core stays full
            Assert.Equal(0, SwampEdges.Shape(0.4, 0.5));    // a weak edge column drops out where the inset is high
        }

        [Fact]
        public void Inset_varies_along_a_straight_edge()
        {
            // Along a straight river band (constant fade), the kept weight wanders between columns a few dozen blocks apart.
            double lo = 1, hi = 0;
            for (int x = 0; x < 400; x += 4)
            {
                double w = SwampEdges.Shape(0.5, SwampEdges.Inset(3, x, 1000, 1));
                lo = Math.Min(lo, w); hi = Math.Max(hi, w);
            }
            Assert.True(hi - lo > 0.3, "edge weight range " + lo + ".." + hi);
            Assert.True(SwampEdges.Inset(3, 5, 5, 1) <= SwampEdges.InsetShare + 1e-12);
        }

        [Fact]
        public void GroundDrop_Line_Wanders_AlongAStraightLockedEdge()
        {
            // 1.1.0-dev.27 (5199,3573): on flat ground the swamp cut is a single block, taken only at full weight, and full
            // weight began exactly FadeMargin blocks from locked ground: the drop ran as a straight wall beside a structure
            // keep-out rectangle or a river band. Locked ground here is x < 0; for each z, find the first x with full weight.
            const int margin = 8;
            int least = int.MaxValue, most = int.MinValue;
            for (int z = 0; z < 400; z += 2)
            {
                double inset = SwampEdges.Inset(11, 4, z, 0.6);
                int first = -1;
                for (int x = 0; x <= margin + 1; x++)
                    if (SwampEdges.EdgeWeight(x + 1, margin, inset) >= 1) { first = x; break; }
                Assert.True(first >= 0, "no full weight within the margin at z " + z);
                least = Math.Min(least, first); most = Math.Max(most, first);
            }
            Assert.True(most - least >= 3, "drop line moves only " + least + ".." + most + " blocks");
            Assert.Equal(margin - 1, Enumerable.Range(0, margin + 2).First(x => SwampEdges.EdgeWeight(x + 1, margin, 0) >= 1));   // no noise: as before
        }

        [Fact]
        public void EdgeWeight_IsZeroOnLockedGround_RisesWithDistance_AndMatchesTheOldRuleWithoutNoise()
        {
            Assert.Equal(0, SwampEdges.EdgeWeight(0, 8, 0.3));
            Assert.Equal(0, SwampEdges.EdgeWeight(double.NaN, 8, 0.3));
            Assert.Equal(1, SwampEdges.EdgeWeight(3, 0, 0.3));
            foreach (double inset in new[] { 0.0, 0.1, 0.2, 0.36, 0.6 })
            {
                double prev = 0;
                for (double d = 0.5; d <= 12; d += 0.5)
                {
                    double w = SwampEdges.EdgeWeight(d, 8, inset);
                    Assert.InRange(w, 0, 1);
                    Assert.True(w >= prev - 1e-12, "falls at " + d);
                    prev = w;
                }
                Assert.Equal(1, SwampEdges.EdgeWeight(8, 8, inset), 9);   // full weight never starts further out than before
            }
            for (double d = 0.5; d <= 10; d += 0.5)
                Assert.Equal(SwampEdges.Shape(TerrainGuard.Fade(d, 8), 0), SwampEdges.EdgeWeight(d, 8, 0), 12);
        }

        [Fact]
        public void The_key_is_in_the_config_with_a_clamp()
        {
            Assert.Equal(0.6, new TerrainWatersConfig().SwampEdgeNoise);
            Assert.Equal(1.0, TerrainWatersConfig.Parse("{ \"SwampEdgeNoise\": 4 }", null).SwampEdgeNoise);
            Assert.Equal(0.0, TerrainWatersConfig.Parse("{ \"SwampEdgeNoise\": 0 }", null).Resolve(new WorldScale(256, 110, 1.0)).SwampEdgeNoise);
        }
    }
}
