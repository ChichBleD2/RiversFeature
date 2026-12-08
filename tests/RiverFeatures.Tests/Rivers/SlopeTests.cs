using System;
using System.Collections.Generic;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>1.1 prep: TerrainRules.SlopeAlong, ground slope along a chain from the terrain estimate (hi estimate).</summary>
    public class SlopeTests
    {
        const int MapY = 256, Sea = 110;
        /// <summary>Far beyond MaxValleyWidth, so the estimate is the landform alone (no valley blend).</summary>
        const double FarFromChannel = 1000;

        // Same landform shape as TerrainTests: median surface at `surface`, noise band `band` blocks. With NoiseShare 1 the
        // hi estimate is surface + 0.6 x band.
        static float[] Landform(double surface, double band)
        {
            float lo = (float)((surface - band) / MapY), hi = (float)((surface + band) / MapY);
            return TerrainModel.KeyThresholds(new[] { lo, hi }, new[] { 1f, 0f }, MapY);
        }

        static TerrainModel Model(Func<double, double, float[]> land) => new TerrainModel
        {
            SeaLevel = Sea, Land = land, River = Landform(Sea + 2, 1), Strength = (x, z) => 0.02, NoiseShare = 1,
        };

        static List<P2> Line(double x0, double x1, double z = 0) => new List<P2> { new P2(x0, z), new P2(x1, z) };

        [Fact]
        public void FlatGround_HasNoSlope()
        {
            var m = Model((x, z) => Landform(125, 4));
            Assert.True(TerrainRules.SlopeAlong(Line(1000, 1200), m, new P2(0, 0), FarFromChannel, out double max, out double mean));
            Assert.Equal(0, max, 6);
            Assert.Equal(0, mean, 6);
        }

        [Fact]
        public void LinearRamp_GivesItsSlope_OverSeveralSegments()
        {
            // Ground rises 0.05 blocks per block along X (world coordinates); the chain is local, the origin shifts it.
            var m = Model((x, z) => Landform(120 + 0.05 * (x - 1000), 4));
            var chain = new List<P2> { new P2(0, 0), new P2(55, 0), new P2(200, 0) };
            Assert.True(TerrainRules.SlopeAlong(chain, m, new P2(1000, 0), FarFromChannel, out double max, out double mean));
            Assert.Equal(0.05, max, 3);
            Assert.Equal(0.05, mean, 3);
        }

        [Fact]
        public void Step_IsCapturedByMax_AndAveragedByMean()
        {
            // A 10-block step at x = 1050 on a 100-block chain sampled every 10 blocks.
            var m = Model((x, z) => Landform(x < 1050 ? 120 : 130, 4));
            Assert.True(TerrainRules.SlopeAlong(Line(1000, 1100), m, new P2(0, 0), FarFromChannel, out double max, out double mean));
            Assert.Equal(1.0, max, 3);    // 10 blocks of height over one 10-block sample step
            Assert.Equal(0.1, mean, 3);   // 10 blocks of height over 100 blocks of chain
        }

        [Fact]
        public void UnknownTerrain_ReturnsFalseAndNaN()
        {
            var m = Model((x, z) => x < 1050 ? Landform(120, 4) : null);
            Assert.False(TerrainRules.SlopeAlong(Line(1000, 1100), m, new P2(0, 0), FarFromChannel, out double max, out double mean));
            Assert.True(double.IsNaN(max));
            Assert.True(double.IsNaN(mean));
        }

        [Fact]
        public void ShortOrEmptyChains_ReturnFalse()
        {
            var m = Model((x, z) => Landform(120, 4));
            Assert.False(TerrainRules.SlopeAlong(null, m, new P2(0, 0), FarFromChannel, out _, out _));
            Assert.False(TerrainRules.SlopeAlong(new List<P2> { new P2(1000, 0) }, m, new P2(0, 0), FarFromChannel, out _, out _));
            Assert.False(TerrainRules.SlopeAlong(new List<P2> { new P2(1000, 0), new P2(1000, 0) }, m, new P2(0, 0), FarFromChannel, out double max, out _));
            Assert.True(double.IsNaN(max));
        }

        [Fact]
        public void ChainShorterThanOneStep_StillMeasuresItsEnds()
        {
            var m = Model((x, z) => Landform(120 + 0.2 * (x - 1000), 4));
            Assert.True(TerrainRules.SlopeAlong(Line(1000, 1005), m, new P2(0, 0), FarFromChannel, out double max, out double mean));
            Assert.Equal(0.2, max, 3);
            Assert.Equal(0.2, mean, 3);
        }
    }
}
