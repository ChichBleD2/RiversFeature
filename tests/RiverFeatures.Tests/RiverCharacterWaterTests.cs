using RiverFeatures;
using Xunit;

namespace RiverFeatures.Tests
{
    /// <summary>1.1.0-dev.29: the character pass finds the bed of rivers whose water lies at sea level.</summary>
    public class RiverCharacterWaterTests
    {
        const int Sea = 110;

        [Fact]
        public void SeaLevelRiver_BedBelowSea_GetsTheWaterLevel()
        {
            // The exclusion scan reports nothing (-1) for ground at or below sea level; the water itself is at sea - 1.
            Assert.Equal(Sea - 1, RiverCharacterSurface.WaterLevel(-1, Sea - 4, Sea, y => y <= Sea - 1));
            Assert.Equal(Sea, RiverCharacterSurface.WaterLevel(-1, Sea - 4, Sea, y => y <= Sea));
        }

        [Fact]
        public void ScannedRiverWater_IsKept_AndDryOrHighGroundHasNone()
        {
            Assert.Equal(140, RiverCharacterSurface.WaterLevel(140, 137, Sea, y => true));
            Assert.Equal(-1, RiverCharacterSurface.WaterLevel(-1, Sea + 3, Sea, y => true));    // above sea: only the scan counts
            Assert.Equal(-1, RiverCharacterSurface.WaterLevel(-1, Sea - 3, Sea, y => false));   // no water standing on it
            Assert.Equal(-1, RiverCharacterSurface.WaterLevel(-1, -1, Sea, y => true));         // unknown height
            Assert.Equal(-1, RiverCharacterSurface.WaterLevel(-1, Sea - 1, Sea, y => y <= Sea - 1)); // water not above the ground
        }
    }
}
