using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>
    /// Plains and Valleys 1.0.13 (content mod: adds landforms by JSON patch). River Features reads the game's landform list
    /// after patches, so its landforms go through the same terrain estimate as vanilla ones. These use its real curves
    /// (terrainYKeyPositions / terrainYKeyThresholds copied from its landforms.json) on a 256-high world, sea level 110.
    /// </summary>
    public class PlainsAndValleysTests
    {
        const int MapY = 256, Sea = 110;

        static float[] Curve(float[] pos, float[] thr) => TerrainModel.KeyThresholds(pos, thr, MapY);

        static readonly float[] CoastalFlatlands = Curve(new[] { 0.4275f, 0.45f }, new[] { 1f, 0f });
        static readonly float[] Wetlands = Curve(new[] { 0.39f, 0.41f, 0.42f, 0.432f, 0.5f }, new[] { 1f, 0.99f, 0.9f, 0.1f, 0f });
        static readonly float[] FlatLowlands = Curve(new[] { 0.430f, 0.500f, 0.518f, 0.567f, 0.600f }, new[] { 1f, 0.712f, 0.699f, 0.371f, 0f });
        static readonly float[] LargeIslands = Curve(new[] { 0.271f, 0.433f, 0.455f, 0.460f, 0.611f, 0.725f }, new[] { 0.767f, 0.368f, 0.288f, 0.240f, 0.093f, 0f });
        static readonly float[] RealisticMountains = Curve(new[] { 0.450f, 0.535f, 0.630f, 0.805f, 0.963f, 1.000f }, new[] { 1f, 0.596f, 0.304f, 0.160f, 0.045f, 0f });
        static readonly float[] TallMillionStep = Curve(
            new[] { 0.513f, 0.598f, 0.647f, 0.652f, 0.682f, 0.692f, 0.720f, 0.730f, 0.757f, 0.765f, 0.787f, 0.792f, 0.815f, 0.822f, 0.845f, 0.852f, 0.882f, 0.943f, 0.992f },
            new[] { 1f, 0.532f, 0.530f, 0.482f, 0.480f, 0.442f, 0.442f, 0.402f, 0.402f, 0.370f, 0.370f, 0.340f, 0.340f, 0.307f, 0.303f, 0.270f, 0.270f, 0.007f, 0f });

        /// <summary>Estimated highest ground on a uniform landform, far from any river (no valley blending).</summary>
        static double High(float[] land)
        {
            var m = new TerrainModel { SeaLevel = Sea, Land = (x, z) => land };
            Assert.True(m.At(0, 0, 1000, out _, out double hi));
            return hi;
        }

        [Fact]
        public void Every_curve_shape_is_read()
        {
            // 2 keys, 19 keys, a first threshold below 1 (large islands): all readable, so none counts as unknown terrain.
            foreach (var c in new[] { CoastalFlatlands, Wetlands, FlatLowlands, LargeIslands, RealisticMountains, TallMillionStep })
            {
                Assert.NotNull(c);
                Assert.Equal(MapY, c.Length);
            }
            Assert.Equal(0.767f, LargeIslands[0], 3);   // below its first key the curve stays at the first threshold
        }

        [Fact]
        public void Coastal_flatlands_and_wetlands_are_low_enough_for_deltas()
        {
            // DeltaMaxRise default 6: a delta channel is kept where the estimated banks stand at most 6 blocks above the sea.
            Assert.InRange(High(CoastalFlatlands) - Sea, 0, 6);
            Assert.InRange(High(Wetlands) - Sea, 0, 6);
        }

        [Fact]
        public void Heights_order_from_coast_to_mountains()
        {
            double coast = High(CoastalFlatlands), low = High(FlatLowlands), mount = High(RealisticMountains), steps = High(TallMillionStep);
            Assert.True(coast < low, "coastal flatlands below flat lowlands");
            Assert.True(low < mount, "flat lowlands below realistic mountains");
            Assert.True(steps - Sea > 8, "stepped mountains stand above the headwater limit (8), so steep source tips are trimmed there");
        }

        [Fact]
        public void A_malformed_curve_counts_as_unknown_terrain()
        {
            // The safeguard GameTerrain logs: keys of different length cannot be read, and unknown terrain is never "flat".
            Assert.Null(TerrainModel.KeyThresholds(new[] { 0.4f, 0.5f }, new[] { 1f }, MapY));
            var m = new TerrainModel { SeaLevel = Sea, Land = (x, z) => null };
            Assert.False(m.At(0, 0, 1000, out _, out _));
        }
    }
}
