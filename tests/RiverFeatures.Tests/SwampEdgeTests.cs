using System;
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
        public void The_key_is_in_the_config_with_a_clamp()
        {
            Assert.Equal(0.6, new TerrainWatersConfig().SwampEdgeNoise);
            Assert.Equal(1.0, TerrainWatersConfig.Parse("{ \"SwampEdgeNoise\": 4 }", null).SwampEdgeNoise);
            Assert.Equal(0.0, TerrainWatersConfig.Parse("{ \"SwampEdgeNoise\": 0 }", null).Resolve(new WorldScale(256, 110, 1.0)).SwampEdgeNoise);
        }
    }
}
