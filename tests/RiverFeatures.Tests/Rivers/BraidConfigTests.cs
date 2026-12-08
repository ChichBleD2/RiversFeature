using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>1.1: braid tuning keys in riverfeatures-rivers.json (BraidKeepClear and friends).</summary>
    public class BraidConfigTests
    {
        [Fact]
        public void Defaults_MatchThePlannerDefaults()
        {
            var o = new HierarchyConfig().Braids();
            var d = new BraidOptions();
            Assert.Equal(d.KeepClear, o.KeepClear);
            Assert.Equal(d.MinWidthShare, o.MinWidthShare);
            Assert.Equal(d.MaxSlope, o.MaxSlope);
            Assert.Equal(d.ValleyFlatWidth, o.ValleyFlatWidth);
            Assert.Equal(d.MinReach, o.MinReach);
            Assert.Equal(d.Chance, o.Chance);
            Assert.Equal(d.TreeClearance, o.TreeClearance);
        }

        [Fact]
        public void Keys_ReachThePlanner()
        {
            var c = new HierarchyConfig { BraidKeepClear = 80, BraidMinWidthShare = 0.3, BraidMaxSlope = 0.1, BraidValleyFlatWidth = 1, BraidMinReach = 200 };
            var o = c.Braids();
            Assert.Equal(80, o.KeepClear);
            Assert.Equal(0.3, o.MinWidthShare);
            Assert.Equal(0.1, o.MaxSlope);
            Assert.Equal(1, o.ValleyFlatWidth);
            Assert.Equal(200, o.MinReach);
        }

        [Fact]
        public void Sanitize_ClampsOutOfRange_AndRestoresNaN()
        {
            var c = new HierarchyConfig { BraidKeepClear = -5, BraidMinWidthShare = 3, BraidMaxSlope = double.NaN, BraidValleyFlatWidth = 99, BraidMinReach = 1 };
            c.Sanitize();
            Assert.Equal(0, c.BraidKeepClear);
            Assert.Equal(1, c.BraidMinWidthShare);
            Assert.Equal(0.02, c.BraidMaxSlope);
            Assert.Equal(10, c.BraidValleyFlatWidth);
            Assert.Equal(50, c.BraidMinReach);
        }

        [Fact]
        public void Keys_AreWrittenAndReadBack_AndOldFilesGetDefaults()
        {
            var o = JObject.Parse(JsonConvert.SerializeObject(new HierarchyConfig { BraidKeepClear = 120 }));
            foreach (var key in new[] { "BraidKeepClear", "BraidMinWidthShare", "BraidMaxSlope", "BraidValleyFlatWidth", "BraidMinReach" }) Assert.NotNull(o[key]);
            Assert.Equal(120, JsonConvert.DeserializeObject<HierarchyConfig>(o.ToString()).BraidKeepClear);

            var old = JsonConvert.DeserializeObject<HierarchyConfig>("{\"ConfigVersion\":9,\"BraidsEnabled\":true}");
            Assert.True(old.Migrate());
            Assert.Equal(HierarchyConfig.CurrentVersion, old.ConfigVersion);
            Assert.True(old.BraidsEnabled);
            Assert.Equal(200, old.BraidKeepClear);
        }

        [Fact]
        public void LowerKeepClear_LetsABraidThroughBetweenFeatures()
        {
            // A 2000-block stem with features every 400 blocks: nothing at 200, a braid at 50 with a short reach.
            var net = new System.Collections.Generic.List<NetNode>();
            var at = new P2(1000, 1000);
            for (int i = 0; i < 8; i++) { var e = at + new P2(0, 250); net.Add(new NetNode { Start = at, End = e, Parent = i - 1, StartSize = 32, EndSize = 32 }); at = e; }
            var keep = new System.Collections.Generic.List<P2>();
            for (int k = 0; k <= 5; k++) keep.Add(new P2(1000, 1000 + 400 * k));
            System.Func<int, double> rnd = salt => RiverNet.Hash01(1, 7, 11, salt);
            var strict = new HierarchyConfig().Braids();
            var loose = new HierarchyConfig { BraidKeepClear = 50, BraidMinReach = 200 }.Braids();
            Assert.Empty(Braids.Plan(net, RiverNet.Classify(net), 50f, strict, (p, e) => 0, null, keep, null, rnd));
            Assert.Single(Braids.Plan(net, RiverNet.Classify(net), 50f, loose, (p, e) => 0, null, keep, null, rnd));
        }
    }
}
