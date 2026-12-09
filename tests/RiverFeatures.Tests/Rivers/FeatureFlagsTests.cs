using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>
    /// Feature flags in riverfeatures-rivers.json: braids and rapids are on by default since 1.1.0-dev.22, the paused flags
    /// (fans, lagoons) stay off, and a value written in a file is always kept.
    /// </summary>
    public class FeatureFlagsTests
    {
        [Fact]
        public void Flags_Defaults()
        {
            var c = new HierarchyConfig();
            Assert.True(c.BraidsEnabled);
            Assert.True(c.RapidsEnabled);
            Assert.False(c.FansEnabled);
            Assert.False(c.LagoonsEnabled);
        }

        [Fact]
        public void Version8File_UpgradesToCurrent_MissingFlagsTakeTheDefaults_AndOtherValuesKept()
        {
            var c = JsonConvert.DeserializeObject<HierarchyConfig>("{\"ConfigVersion\":8,\"OxbowChance\":0.4}");
            Assert.True(c.Migrate());
            Assert.Equal(HierarchyConfig.CurrentVersion, c.ConfigVersion);
            Assert.Equal(0.4, c.OxbowChance);
            Assert.True(c.BraidsEnabled && c.RapidsEnabled);
            Assert.False(c.FansEnabled || c.LagoonsEnabled);
        }

        [Fact]
        public void ExistingFile_WithFlagsOff_KeepsThemOff()
        {
            // 1.1.0-dev.22: the new defaults never override a value a player's file already has.
            var c = JsonConvert.DeserializeObject<HierarchyConfig>("{\"ConfigVersion\":14,\"BraidsEnabled\":false,\"RapidsEnabled\":false}");
            c.Migrate(); c.Sanitize();
            Assert.False(c.BraidsEnabled);
            Assert.False(c.RapidsEnabled);
        }

        [Fact]
        public void Flags_AreWrittenAndReadBack()
        {
            var c = new HierarchyConfig { BraidsEnabled = true, RapidsEnabled = false, LagoonsEnabled = true };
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
