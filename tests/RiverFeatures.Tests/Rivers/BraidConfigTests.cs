using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>1.1.0-dev.16: braid keys in riverfeatures-rivers.json (BraidNet) and the Braided delta share.</summary>
    public class BraidConfigTests
    {
        [Fact]
        public void Keys_ReachThePlanner()
        {
            var c = new HierarchyConfig { BraidSpacing = 90, BraidFlatSlope = 0.05, BraidSideFlowShare = 0.5, BraidSinuosity = 1.3, BraidBeltRatio = 4 };
            var o = c.BraidNet(0.7);
            Assert.Equal(0.7, o.Chance);
            Assert.Equal(90, o.Spacing);
            Assert.Equal(0.05, o.MaxSlope);
            Assert.Equal(0.35, o.SideFlowMin, 6);
            Assert.Equal(0.65, o.SideFlowMax, 6);
            Assert.Equal(1.3, o.Sinuosity);
            Assert.Equal(4, o.BeltRatio);
            Assert.Equal(new BraidNetOptions().Clearance, o.Clearance);
            Assert.Equal(System.Math.Max(8, c.DeltaArmGap * 0.75), c.BraidNet(1, delta: true).Clearance);
        }

        [Fact]
        public void Sanitize_ClampsOutOfRange_AndRestoresNaN()
        {
            var c = new HierarchyConfig { BraidRiverChance = 3, BraidFlatSlope = double.NaN, BraidSinuosity = 0.5, BraidSpacing = -1, BraidSideFlowShare = 2, DeltaBraidedShare = -1 };
            c.Sanitize();
            Assert.Equal(1, c.BraidRiverChance);
            Assert.Equal(0.05, c.BraidFlatSlope);   // 1.1.0-dev.25 default
            Assert.Equal(1, c.BraidSinuosity);
            Assert.Equal(0, c.BraidSpacing);
            Assert.Equal(0.8, c.BraidSideFlowShare);
            Assert.Equal(0, c.DeltaBraidedShare);
        }

        [Fact]
        public void OldBraidKeys_AreDropped_NewKeysGetDefaults()
        {
            var old = JsonConvert.DeserializeObject<HierarchyConfig>("{\"ConfigVersion\":13,\"BraidsEnabled\":true,\"BraidKeepClear\":120,\"BraidMaxPerDelta\":2,\"BraidMainStem\":false}");
            Assert.True(old.Migrate());
            old.Sanitize();
            Assert.Equal(HierarchyConfig.CurrentVersion, old.ConfigVersion);
            Assert.True(old.BraidsEnabled);
            Assert.True(old.BraidOnRivers);
            Assert.Equal(96, old.BraidSpacing);   // 1.1.0-dev.25 default
            var back = JObject.Parse(JsonConvert.SerializeObject(old));
            foreach (var key in new[] { "BraidKeepClear", "BraidMaxPerDelta", "BraidMainStem" }) Assert.Null(back[key]);
            foreach (var key in new[] { "BraidOnRivers", "BraidRiverChance", "BraidFlatSlope", "BraidSideFlowShare", "BraidSinuosity", "BraidBeltRatio", "BraidSpacing", "BraidedApexReach", "DeltaBraidedShare" })
                Assert.NotNull(back[key]);
        }

        [Fact]
        public void BraidedDeltas_OnlyWithBraidsEnabled()
        {
            var off = new HierarchyConfig { BraidsEnabled = false };
            Assert.Equal(0, off.DeltaKindShares().braided);
            Assert.Equal(0, off.Delta().BraidedShare);
            var on = new HierarchyConfig { BraidsEnabled = true };
            var (s, h, c, b) = on.DeltaKindShares();
            Assert.Equal(1, s + h + c + b, 6);
            Assert.InRange(b, 0.24, 0.26);   // 0.333 next to three weights adding up to 1
            Assert.Equal(b, on.Delta().BraidedShare, 6);
            // The three keep their relative split.
            var (s0, h0, c0) = on.DeltaTypeShares();
            Assert.Equal(s0 / c0, s / c, 6);
            Assert.Equal(h0 / c0, h / c, 6);
        }

        [Fact]
        public void RollKind_CoversBraided()
        {
            var o = new HierarchyConfig { BraidsEnabled = true, DeltaSmallShare = 0, DeltaShallowShare = 0, DeltaCarvingShare = 0.5, DeltaBraidedShare = 0.5 }.Delta();
            Assert.Equal(DeltaKind.Braided, RiverNet.RollKind(o, 0.2));
            Assert.Equal(DeltaKind.Carving, RiverNet.RollKind(o, 0.8));
        }
    }
}
