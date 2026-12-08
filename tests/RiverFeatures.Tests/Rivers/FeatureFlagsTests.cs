using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>1.1 prep: planned feature flags in riverfeatures-rivers.json are off by default and survive a save/load.</summary>
    public class FeatureFlagsTests
    {
        [Fact]
        public void Flags_DefaultOff()
        {
            var c = new HierarchyConfig();
            Assert.False(c.BraidsEnabled);
            Assert.False(c.RapidsEnabled);
            Assert.False(c.FansEnabled);
            Assert.False(c.LagoonsEnabled);
        }

        [Fact]
        public void Version8File_UpgradesToCurrent_WithFlagsOff_AndOtherValuesKept()
        {
            var c = JsonConvert.DeserializeObject<HierarchyConfig>("{\"ConfigVersion\":8,\"OxbowChance\":0.4}");
            Assert.True(c.Migrate());
            Assert.Equal(HierarchyConfig.CurrentVersion, c.ConfigVersion);
            Assert.Equal(0.4, c.OxbowChance);
            Assert.False(c.BraidsEnabled || c.RapidsEnabled || c.FansEnabled || c.LagoonsEnabled);
        }

        [Fact]
        public void Flags_AreWrittenAndReadBack()
        {
            var c = new HierarchyConfig { BraidsEnabled = true, LagoonsEnabled = true };
            var o = JObject.Parse(JsonConvert.SerializeObject(c));
            foreach (var key in new[] { "BraidsEnabled", "RapidsEnabled", "FansEnabled", "LagoonsEnabled" }) Assert.NotNull(o[key]);
            var back = JsonConvert.DeserializeObject<HierarchyConfig>(o.ToString());
            Assert.True(back.BraidsEnabled);
            Assert.False(back.RapidsEnabled);
            Assert.False(back.FansEnabled);
            Assert.True(back.LagoonsEnabled);
            Assert.Null(back.UnknownKeys?.Count > 0 ? back.UnknownKeys : null);
        }
    }
}
