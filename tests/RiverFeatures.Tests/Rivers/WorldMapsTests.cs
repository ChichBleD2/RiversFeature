using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>1.1.0-dev.19: map layers from the game's GenMaps, or from Watersheds' replacement where the game's are unset.</summary>
    public class WorldMapsTests
    {
        sealed class FakeMaps   // the public fields the game's GenMaps and Watersheds' WatershedsGenMaps share
        {
            public object landformsGen, oceanGen, climateGen;
            public int noiseSizeLandform, noiseSizeOcean, noiseSizeClimate;
        }

        static readonly object L = new object(), O = new object(), C = new object(), WL = new object(), WO = new object(), WC = new object();

        [Fact]
        public void Vanilla_UsesTheGameMaps()
        {
            var s = WorldMaps.Choose(WorldMaps.Read(new FakeMaps { landformsGen = L, noiseSizeLandform = 128, oceanGen = O, noiseSizeOcean = 64, climateGen = C, noiseSizeClimate = 32 }, "game"), null);
            Assert.Same(L, s.Landforms.Gen); Assert.Equal(128, s.Landforms.Size);
            Assert.Same(O, s.Ocean.Gen); Assert.Same(C, s.Climate.Gen);
            Assert.Equal("landforms game, ocean game, climate game", WorldMaps.Describe(s));
        }

        [Fact]
        public void Watersheds_FillsWhatTheGameMapsLack_OceanSharedForRiversWins()
        {
            // Watersheds skips the game's GenMaps setup but copies its ocean layer there for Rivers (ShareOceanMap).
            var game = WorldMaps.Read(new FakeMaps { oceanGen = O, noiseSizeOcean = 64 }, "game");
            var ws = WorldMaps.Read(new FakeMaps { landformsGen = WL, noiseSizeLandform = 128, oceanGen = WO, noiseSizeOcean = 64, climateGen = WC, noiseSizeClimate = 32 }, "Watersheds");
            var s = WorldMaps.Choose(game, ws);
            Assert.Same(WL, s.Landforms.Gen);
            Assert.Same(O, s.Ocean.Gen);            // the very layer Rivers reads
            Assert.Same(WC, s.Climate.Gen);
            Assert.Equal("landforms Watersheds, ocean game, climate Watersheds", WorldMaps.Describe(s));
        }

        [Fact]
        public void Watersheds_BeforeItSharedTheOcean_UsesItsOwnOcean()
        {
            var s = WorldMaps.Choose(WorldMaps.Read(new FakeMaps(), "game"),
                WorldMaps.Read(new FakeMaps { landformsGen = WL, noiseSizeLandform = 128, oceanGen = WO, noiseSizeOcean = 64 }, "Watersheds"));
            Assert.Same(WO, s.Ocean.Gen);
            Assert.False(s.Climate.Ok);
        }

        [Fact]
        public void LayerWithoutSize_IsNotUsed()
        {
            var s = WorldMaps.Choose(WorldMaps.Read(new FakeMaps { landformsGen = L, noiseSizeLandform = 0 }, "game"), null);
            Assert.False(s.Landforms.Ok);
            Assert.Equal("landforms none, ocean none, climate none", WorldMaps.Describe(s));
            Assert.Null(WorldMaps.Read(null, "game"));
            Assert.False(WorldMaps.Choose(null, null).Ocean.Ok);
        }

        [Fact]
        public void RetryBind_OnlyForMissingMaps_AndOnlyAFewTimes()
        {
            Assert.True(WorldMaps.RetryBind(false, true, 1));
            Assert.True(WorldMaps.RetryBind(false, true, WorldMaps.MaxBindAttempts - 1));
            Assert.False(WorldMaps.RetryBind(false, true, WorldMaps.MaxBindAttempts));
            Assert.False(WorldMaps.RetryBind(false, false, 1));   // another failure (an exception, an unreadable list): no retry
            Assert.False(WorldMaps.RetryBind(true, true, 1));
        }

        [Fact]
        public void SetupNote_WarnsAboutRiversExtendedWithWatersheds()
        {
            Assert.Contains("do not work together", WorldMaps.SetupNote(true));
            Assert.DoesNotContain("Rivers Extended", WorldMaps.SetupNote(false));
        }
    }
}
