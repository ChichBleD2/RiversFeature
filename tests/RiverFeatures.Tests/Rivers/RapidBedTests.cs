using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>
    /// Phase 2.2a regression: the rapid band's depth cap must leave water over the bed. Rivers fills carved air below sea
    /// with water, top block sea - 1, so the bed top must be at most sea - 2 (in-game: a dam of gravel at map 3264,-15645).
    /// </summary>
    public class RapidBedTests
    {
        public static TheoryData<int, int, int> Worlds => new TheoryData<int, int, int>
        {
            // sea, map height, heightBoost
            { 138, 320, 8 }, { 110, 256, 8 }, { 110, 256, 0 }, { 138, 320, 4 }, { 138, 320, 16 }, { 200, 512, 12 }, { 63, 128, 3 },
        };

        [Theory]
        [MemberData(nameof(Worlds))]
        public void BandBed_StaysUnderWater(int sea, int height, int boost)
        {
            int above = height - sea;
            for (int depth = 1; depth <= 3; depth++)
            {
                int top = Rapids.BedTop(Rapids.BedCap(boost, above, depth), sea, boost, above);
                Assert.True(top <= sea - 2, $"bed top {top} at sea {sea}, boost {boost}, depth {depth}");
                Assert.Equal(sea - 1 - depth, top);
            }
        }

        [Theory]
        [MemberData(nameof(Worlds))]
        public void Ramps_OnlyDeepen_OneBlockPerBlock(int sea, int height, int boost)
        {
            int above = height - sea;
            double cap = Rapids.BedCap(boost, above, 1);
            double rate = Rapids.RisePerBlock(8, above);
            int prev = Rapids.BedTop(Rapids.BandCap(40, 40, 80, cap, rate, rate), sea, boost, above);
            for (int along = 39; along >= 0; along--)
            {
                int top = Rapids.BedTop(Rapids.BandCap(along, 40, 80, cap, rate, rate), sea, boost, above);
                Assert.True(top <= sea - 2);
                Assert.InRange(prev - top, 0, 1);
                prev = top;
            }
        }

        [Fact]
        public void BedTop_MatchesRiversArithmetic()
        {
            // Rivers: solid while posY <= sea + boost - (int)(bank x above).
            Assert.Equal(138 + 8 - 28, Rapids.BedTop(28.4 / 182, 138, 8, 182));
            Assert.Equal(138 + 8, Rapids.BedTop(0, 138, 8, 182));
        }
    }
}
