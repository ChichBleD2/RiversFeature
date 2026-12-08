using System.Collections.Generic;
using Xunit;

namespace RiverFeatures.Tests
{
    /// <summary>1.1: gravel bars between braided channels (BraidZone.Between, BraidSurface.Decide).</summary>
    public class BraidSurfaceTests
    {
        // Two channels running north, centre lines at x = 0 (half-width 10) and x = 40 (half-width 6).
        static BraidZone TwoChannels()
        {
            var z = new BraidZone();
            z.AddChannel(new List<(double, double)> { (0, 0), (0, 200) }, 10);
            z.AddChannel(new List<(double, double)> { (40, 0), (40, 200) }, 6);
            return z;
        }

        [Fact]
        public void LandBetweenChannels_IsBetween_WithEdgeToTheNearerChannel()
        {
            Assert.True(TwoChannels().Between(20, 100, out double edge));
            Assert.Equal(10, edge, 6);   // 20 - 10 from the first channel's edge (the second is 14 away)
            Assert.True(TwoChannels().Between(32, 100, out edge));
            Assert.Equal(2, edge, 6);    // 8 - 6 from the second channel's edge
        }

        [Fact]
        public void OutsideTheBraid_OrInsideAChannel_IsNotBetween()
        {
            Assert.False(TwoChannels().Between(-30, 100, out double e1));   // beyond the first channel
            Assert.True(double.IsNaN(e1));
            Assert.False(TwoChannels().Between(60, 100, out _));            // beyond the second channel
            Assert.False(TwoChannels().Between(4, 100, out _));             // in the water of the first
        }

        [Fact]
        public void SingleChannel_HasNoBars()
        {
            var z = new BraidZone();
            z.AddChannel(new List<(double, double)> { (0, 0), (0, 200) }, 10);
            Assert.False(z.Between(20, 100, out _));
        }

        [Fact]
        public void Decide_GravelOnLowBars_SandAtTheWater_NothingHigher()
        {
            const int sea = 110;
            Assert.Equal(BraidSurface.Surface.Gravel, BraidSurface.Decide(6, sea + 1, sea));
            Assert.Equal(BraidSurface.Surface.Sand, BraidSurface.Decide(1, sea, sea));
            Assert.Equal(BraidSurface.Surface.None, BraidSurface.Decide(6, sea + 2, sea));
            Assert.Equal(BraidSurface.Surface.None, BraidSurface.Decide(6, sea - 2, sea));
            Assert.Equal(BraidSurface.Surface.None, BraidSurface.Decide(double.NaN, sea, sea));
        }
    }
}
