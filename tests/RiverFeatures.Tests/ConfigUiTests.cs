using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RiverFeatures;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests
{
    /// <summary>The model behind the optional ConfigLib settings page (SettingsDraft): no ConfigLib or ImGui needed.</summary>
    public class ConfigUiTests
    {
        static SettingsDraft Fresh() => new SettingsDraft(new HierarchyConfig(), new TerrainWatersConfig());

        [Fact]
        public void Draft_ListsEveryKeyOfBothFilesExceptHiddenOnes()
        {
            var d = Fresh();
            var (riverKeys, _) = SettingsSheet.Check(typeof(HierarchyConfig), new Dictionary<string, SettingsSheet.Entry>());
            var (lakeKeys, _) = SettingsSheet.Check(typeof(TerrainWatersConfig), new Dictionary<string, SettingsSheet.Entry>());
            foreach (var k in riverKeys.Where(k => !SettingsDraft.HiddenRivers.Contains(k)))
                Assert.NotNull(d.Row(SettingsFile.Rivers, k));
            foreach (var k in lakeKeys.Where(k => !SettingsDraft.HiddenLakes.Contains(k)))
                Assert.NotNull(d.Row(SettingsFile.Lakes, k));
            Assert.Null(d.Row(SettingsFile.Rivers, nameof(HierarchyConfig.ConfigVersion)));
            Assert.Null(d.Row(SettingsFile.Lakes, nameof(TerrainWatersConfig.RiverSpawnChance)));
            Assert.Null(d.Row(SettingsFile.Lakes, nameof(TerrainWatersConfig.RiverLakeChance)));
        }

        [Fact]
        public void Draft_EveryRowHasRangeMeaningAndAKnownGroup()
        {
            foreach (var r in Fresh().Rows)
            {
                Assert.False(string.IsNullOrEmpty(r.Range), r.Name + " has no range");
                Assert.False(string.IsNullOrEmpty(r.Meaning), r.Name + " has no meaning");
                Assert.NotEqual("Other", r.Group);
            }
        }

        [Fact]
        public void Draft_PausedTogglesStayOff_BraidsAndRapidsOnByDefault()
        {
            var d = Fresh();
            Assert.Equal(false, d.Row(SettingsFile.Rivers, nameof(HierarchyConfig.FansEnabled)).Value);
            Assert.Equal(true, d.Row(SettingsFile.Rivers, nameof(HierarchyConfig.BraidsEnabled)).Value);   // 1.1.0-dev.22
            Assert.Equal(true, d.Row(SettingsFile.Rivers, nameof(HierarchyConfig.RapidsEnabled)).Value);
            d.ToDefaults();
            Assert.Equal(false, d.Row(SettingsFile.Rivers, nameof(HierarchyConfig.FansEnabled)).Value);
            Assert.Equal(true, d.Row(SettingsFile.Rivers, nameof(HierarchyConfig.BraidsEnabled)).Value);
            Assert.False(d.HasChanges);
        }

        [Fact]
        public void BuildRivers_UnchangedDraftGivesTheSameFile()
        {
            var cfg = JsonConvert.DeserializeObject<HierarchyConfig>("{\"ConfigVersion\": 12, \"OxbowChance\": 0.4, \"SomeFutureKey\": [1, 2], \"TributaryWidthShare\": 0.55}");
            cfg.Sanitize();
            var before = JObject.FromObject(cfg);
            var notes = new List<string>();
            var after = JObject.FromObject(new SettingsDraft(cfg, new TerrainWatersConfig()).BuildRivers(notes));
            Assert.True(JToken.DeepEquals(before, after), after.ToString());
            Assert.Empty(notes);
            Assert.Equal(new JArray(1, 2), after["SomeFutureKey"]);
            Assert.Equal(12, (int)after["ConfigVersion"]);
        }

        [Fact]
        public void BuildRivers_ClampsLikeTheFileAndSaysSo()
        {
            var d = Fresh();
            d.Row(SettingsFile.Rivers, nameof(HierarchyConfig.DeltaChance)).Value = 3.0;
            d.Row(SettingsFile.Rivers, nameof(HierarchyConfig.TributaryWidthShare)).Value = 0.75f;
            var notes = new List<string>();
            var cfg = d.BuildRivers(notes);
            Assert.Equal(1.0, cfg.DeltaChance);
            Assert.Equal(0.75f, cfg.TributaryWidthShare);
            Assert.Single(notes);
            Assert.Contains("DeltaChance", notes[0]);
        }

        [Fact]
        public void BuildLakes_ClampsAndKeepsLists()
        {
            var d = Fresh();
            d.Row(SettingsFile.Lakes, nameof(TerrainWatersConfig.SwampChance)).Value = -2.0;
            d.Row(SettingsFile.Lakes, nameof(TerrainWatersConfig.SwampPlantCodes)).Value = SettingsDraft.SplitList(" a-free, ,b-free ");
            d.Row(SettingsFile.Lakes, nameof(TerrainWatersConfig.OceanBuffer)).Value = 14;
            var notes = new List<string>();
            var cfg = d.BuildLakes(notes);
            Assert.Equal(0.0, cfg.SwampChance);
            Assert.Equal(new[] { "a-free", "b-free" }, cfg.SwampPlantCodes);
            Assert.Equal(14, cfg.OceanBuffer);
            Assert.NotEmpty(notes);
            Assert.Equal(-1, cfg.RiverSpawnChance); // hidden keys keep their loaded values
        }

        [Fact]
        public void Changes_RevertAndDefaults()
        {
            var cfg = new HierarchyConfig { OxbowChance = 0.2 };
            var d = new SettingsDraft(cfg, new TerrainWatersConfig());
            var row = d.Row(SettingsFile.Rivers, nameof(HierarchyConfig.OxbowChance));
            Assert.False(d.HasChanges);
            Assert.False(row.IsDefault);
            row.Value = 0.3;
            Assert.True(d.Changed(SettingsFile.Rivers));
            Assert.False(d.Changed(SettingsFile.Lakes));
            d.Revert();
            Assert.Equal(0.2, row.Value);
            d.ToDefaults();
            Assert.Equal(new HierarchyConfig().OxbowChance, row.Value);
            Assert.True(d.HasChanges);
        }

        [Fact]
        public void MarkSaved_ShowsStoredValuesButKeepsNewerEdits()
        {
            var d = Fresh();
            var chance = d.Row(SettingsFile.Rivers, nameof(HierarchyConfig.DeltaChance));
            var oxbow = d.Row(SettingsFile.Rivers, nameof(HierarchyConfig.OxbowChance));
            chance.Value = 5.0;
            oxbow.Value = 0.5;
            var sent = d.Snapshot();
            var stored = d.BuildRivers(null);
            oxbow.Value = 0.45; // edited again while the save ran
            d.MarkSaved(stored, null, sent);
            Assert.Equal(1.0, chance.Value);
            Assert.False(chance.Changed);
            Assert.Equal(0.45, oxbow.Value);
            Assert.True(oxbow.Changed);
            Assert.False(d.Changed(SettingsFile.Lakes));
        }

        [Fact]
        public void Groups_ByKeyFamily()
        {
            Assert.Equal("Experimental (1.1)", SettingsDraft.RiversGroup("RapidsEnabled"));
            Assert.Equal("Oxbows and traces", SettingsDraft.RiversGroup("DryOxbowShare"));
            Assert.Equal("Dry rivers", SettingsDraft.RiversGroup("DryRiverChance"));
            Assert.Equal("Source lakes", SettingsDraft.RiversGroup("VariedSourceLakes"));
            Assert.Equal("Swamps", SettingsDraft.LakesGroup("SwampPlantCodes"));
        }
    }
}

namespace RiverFeatures.Tests
{
    /// <summary>Version 13 keys: the three-way delta type split and the rapids tuning keys.</summary>
    public class ConfigV13Tests
    {
        [Fact]
        public void DeltaSplit_DefaultsMatchTheOldTwoKeySplit()
        {
            var c = new HierarchyConfig { BraidsEnabled = false };   // 1.1.0-dev.22: braids are on by default; without them the old split holds
            var (s, h, k) = c.DeltaTypeShares();
            Assert.Equal(0.334, s, 3);
            Assert.Equal(0.333, h, 3);
            Assert.Equal(0.333, k, 3);
            var d = c.Delta();
            Assert.Equal(0.334, d.SmallShare, 3);
            Assert.Equal(0.333, d.ShallowShare, 3);
        }

        [Fact]
        public void DeltaSplit_DefaultsWithBraidsOn_AreAQuarterEach()
        {
            var (s, h, k, b) = new HierarchyConfig().DeltaKindShares();   // 1.1.0-dev.22: BraidsEnabled is on by default
            Assert.Equal(0.25, s, 2); Assert.Equal(0.25, h, 2); Assert.Equal(0.25, k, 2); Assert.Equal(0.25, b, 2);
        }

        [Fact]
        public void DeltaSplit_WeightsAreNormalised()
        {
            var c = new HierarchyConfig { DeltaSmallShare = 0, DeltaShallowShare = 1, DeltaCarvingShare = 1 };
            var (s, h, k) = c.DeltaTypeShares();
            Assert.Equal(0, s, 6);
            Assert.Equal(0.5, h, 6);
            Assert.Equal(0.5, k, 6);
            var zero = new HierarchyConfig { DeltaSmallShare = 0, DeltaShallowShare = 0, DeltaCarvingShare = 0 };
            zero.Sanitize();
            Assert.Equal(0.334, zero.DeltaTypeShares().small, 3);
        }

        [Fact]
        public void Migrate_OldFileKeepsItsSplit()
        {
            var c = Newtonsoft.Json.JsonConvert.DeserializeObject<HierarchyConfig>("{\"ConfigVersion\": 12, \"DeltaSmallShare\": 0.5, \"DeltaShallowShare\": 0.2}");
            Assert.True(c.Migrate());
            c.Sanitize();
            Assert.Equal(HierarchyConfig.CurrentVersion, c.ConfigVersion);
            Assert.Equal(0.3, c.DeltaCarvingShare, 6);
            var (s, h, k) = c.DeltaTypeShares();
            Assert.Equal(0.5, s, 6);
            Assert.Equal(0.2, h, 6);
            Assert.Equal(0.3, k, 6);
        }

        [Fact]
        public void Rapids_KeysReachTheOptionsAndDefaultsAreUnchanged()
        {
            var def = new RapidOptions();
            var o = new HierarchyConfig().Rapids();
            Assert.Equal(def.Chance, o.Chance);
            Assert.Equal(def.MinSlope, o.MinSlope);
            Assert.Equal(def.MaxSlope, o.MaxSlope);
            Assert.Equal(def.MinRiverSize, o.MinRiverSize);
            Assert.Equal(def.MaxPerRiver, o.MaxPerRiver);
            Assert.Equal(def.KeepClear, o.KeepClear);
            var c = new HierarchyConfig { RapidChance = 2, RapidMinSlope = 0.5, RapidMaxSlope = 0.1, RapidMaxPerRiver = 99 };
            c.Sanitize();
            Assert.Equal(1, c.RapidChance);
            Assert.Equal(0.5, c.RapidMaxSlope); // never below the minimum
            Assert.Equal(20, c.Rapids().MaxPerRiver);
        }

        [Fact]
        public void Page_ShowsTheNewKeysAndTheSplit()
        {
            var d = new SettingsDraft(new HierarchyConfig(), new TerrainWatersConfig());
            Assert.NotNull(d.Row(SettingsFile.Rivers, nameof(HierarchyConfig.DeltaCarvingShare)));
            Assert.Equal(SettingsDraft.DeltaGroup, d.Row(SettingsFile.Rivers, nameof(HierarchyConfig.DeltaCarvingShare)).Group);
            Assert.NotNull(d.Row(SettingsFile.Rivers, nameof(HierarchyConfig.RapidKeepClear)));
            Assert.Equal("Delta type split with these weights: small 25%, shallow 25%, carving 25%, braided 25%.", d.DeltaSplitText());
            d.Row(SettingsFile.Rivers, nameof(HierarchyConfig.DeltaSmallShare)).Value = 0.0;
            Assert.Equal("Delta type split with these weights: small 0%, shallow 33%, carving 33%, braided 33%.", d.DeltaSplitText());
        }
    }
}
