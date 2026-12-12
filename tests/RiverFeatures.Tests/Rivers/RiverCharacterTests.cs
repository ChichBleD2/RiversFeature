using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using RiverFeatures;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>1.1 sandy and rocky river character: Layer A classification and the Layer C per-column rules (pure).</summary>
    public class RiverCharacterTests
    {
        [Fact]
        public void Config_OffByDefault_ClampedAndInTheExperimentalGroup()
        {
            var c = new HierarchyConfig();
            Assert.False(c.RiverCharacterEnabled);
            Assert.Equal(3, c.RiverCharacterBankWidth);
            Assert.Equal(0, c.RiverCharacterRockyBias);
            var bad = JsonConvert.DeserializeObject<HierarchyConfig>("{\"RiverCharacterBankWidth\": 40, \"RiverCharacterRockyBias\": -5}");
            bad.Sanitize();
            Assert.Equal(6, bad.RiverCharacterBankWidth);
            Assert.Equal(-1, bad.RiverCharacterRockyBias);
            var old = JsonConvert.DeserializeObject<HierarchyConfig>("{\"ConfigVersion\":12}");
            old.Migrate();
            Assert.False(old.RiverCharacterEnabled);                          // an upgrade never turns it on
            foreach (var k in new[] { "RiverCharacterEnabled", "RiverCharacterBankWidth", "RiverCharacterRockyBias" })
                Assert.Equal("Experimental (1.1)", SettingsDraft.RiversGroup(k));
            var (missing, stale) = SettingsSheet.Check(typeof(HierarchyConfig), SettingsSheet.Rivers);
            Assert.Empty(missing); Assert.Empty(stale);
        }

        [Fact]
        public void Rockiness_SteepHighSmallHeadwatersAreRocky_FlatLowWideLowlandsSandy()
        {
            double rocky = RiverCharacter.Rockiness(0.2, 60, 0.1, 0.9, 0.5, 0);
            double sandy = RiverCharacter.Rockiness(0.005, 2, 0.9, 0.05, 0.5, 0);
            Assert.Equal(RiverCharacterKind.Rocky, RiverCharacter.Classify(rocky));
            Assert.Equal(RiverCharacterKind.Sandy, RiverCharacter.Classify(sandy));
            Assert.InRange(rocky, 0, 1); Assert.InRange(sandy, 0, 1);
        }

        [Fact]
        public void Rockiness_IsMonotoneInSlope_AndBiasShiftsIt()
        {
            double prev = -1;
            foreach (var s in new[] { 0.0, 0.02, 0.05, 0.08, 0.12, 0.3 })
            {
                double v = RiverCharacter.Rockiness(s, 10, 0.5, 0.5, 0.5, 0);
                Assert.True(v >= prev);
                prev = v;
            }
            double mid = RiverCharacter.Rockiness(0.05, 10, 0.5, 0.5, 0.5, 0);
            Assert.True(RiverCharacter.Rockiness(0.05, 10, 0.5, 0.5, 0.5, 0.3) > mid);
            Assert.True(RiverCharacter.Rockiness(0.05, 10, 0.5, 0.5, 0.5, -0.3) < mid);
            Assert.Equal(1, RiverCharacter.Rockiness(1, 100, 0, 1, 1, 1));
            Assert.Equal(0, RiverCharacter.Rockiness(0, 0, 1, 0, 0, -1));
        }

        [Fact]
        public void Rockiness_UnknownTerrainStaysInRange()
        {
            double v = RiverCharacter.Rockiness(double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN);
            Assert.InRange(v, 0, 1);
        }

        [Fact]
        public void Classify_HasAMixedBandBetweenSandyAndRocky()
        {
            Assert.Equal(RiverCharacterKind.Sandy, RiverCharacter.Classify(RiverCharacter.SandyBelow - 0.01));
            Assert.Equal(RiverCharacterKind.Mixed, RiverCharacter.Classify(0.5));
            Assert.Equal(RiverCharacterKind.Rocky, RiverCharacter.Classify(RiverCharacter.RockyFrom));
        }

        /// <summary>Main stem 0 -> 1 -> 2 (2 upstream), tributary 3 joining node 0's upstream end.</summary>
        static (List<NetNode>, Hierarchy) Tree()
        {
            var net = new List<NetNode>
            {
                new NetNode { Start = new P2(0, 0), End = new P2(0, 100), Parent = -1, StartSize = 20, EndSize = 18 },
                new NetNode { Start = new P2(0, 100), End = new P2(0, 200), Parent = 0, StartSize = 18, EndSize = 16 },
                new NetNode { Start = new P2(0, 200), End = new P2(0, 300), Parent = 1, StartSize = 16, EndSize = 14 },
                new NetNode { Start = new P2(0, 100), End = new P2(100, 150), Parent = 0, StartSize = 8, EndSize = 6 },
            };
            return (net, RiverNet.Classify(net));
        }

        [Fact]
        public void Joints_MainStemNodesMeetAtTheSameValue()
        {
            var (net, h) = Tree();
            var v = new[] { 0.2, 0.6, 0.9, 0.7 };
            var j = RiverCharacter.Joints(net, h, v);
            Assert.Equal(0.2, j[0].start, 6);                    // mouth: no parent
            Assert.Equal(j[0].end, j[1].start, 6);               // join 0|1
            Assert.Equal(j[1].end, j[2].start, 6);               // join 1|2
            Assert.Equal(0.9, j[2].end, 6);                      // source: no child
            Assert.Equal((0.7 + 0.2) / 2, j[3].start, 6);        // tributary leans toward the stem at the confluence
        }

        [Fact]
        public void Joints_NaNNodesAreSkipped()
        {
            var (net, h) = Tree();
            var j = RiverCharacter.Joints(net, h, new[] { 0.3, double.NaN, 0.8, 0.5 });
            Assert.Equal(0.3, j[0].end, 6);
            Assert.True(double.IsNaN(j[1].start));
            Assert.Equal(0.8, j[2].start, 6);
        }

        [Fact]
        public void Headwater_IsZeroAtTheMouthAndRisesUpstream()
        {
            var (net, h) = Tree();
            Assert.Equal(0, RiverCharacter.Headwater(h, 0), 6);
            Assert.True(RiverCharacter.Headwater(h, 2) > RiverCharacter.Headwater(h, 1));
            Assert.InRange(RiverCharacter.Headwater(h, 3), 0, 1);
        }

        [Fact]
        public void RockLean_SoftRockSandier_HardRockStonier_UnknownNeutral()
        {
            Assert.True(RiverCharacter.RockLean("sandstone") < 0);
            Assert.True(RiverCharacter.RockLean("chalk") < 0);
            Assert.True(RiverCharacter.RockLean("granite") > 0);
            Assert.True(RiverCharacter.RockLean("basalt") > 0);
            Assert.Equal(0, RiverCharacter.RockLean("halite"));
            Assert.Equal(0, RiverCharacter.RockLean(null));
        }

        [Fact]
        public void Along_InterpolatesAndIsContinuous()
        {
            Assert.Equal(0.2, RiverCharacter.Along(0.2, 0.8, 0, 0, 0.5), 6);
            Assert.Equal(0.8, RiverCharacter.Along(0.2, 0.8, 1, 0, 0.5), 6);
            Assert.Equal(0.5, RiverCharacter.Along(0.2, 0.8, 0.5, 0, 0.5), 6);
            double prev = RiverCharacter.Along(0.2, 0.8, 0, 0, 0.5);
            for (double t = 0.01; t <= 1; t += 0.01)
            {
                double v = RiverCharacter.Along(0.2, 0.8, t, 0, 0.5);
                Assert.True(Math.Abs(v - prev) < 0.01);
                prev = v;
            }
            Assert.InRange(RiverCharacter.Along(0.95, 0.95, 0.5, 0.15, 1), 0, 1);
        }

        [Fact]
        public void BankWidth_VariesWithNoise_WiderWhenSandy_ZeroWhenOff()
        {
            Assert.Equal(0, RiverCharacter.BankWidth(0, 0.5, 0.5));
            double lo = RiverCharacter.BankWidth(3, 0, 0.5), hi = RiverCharacter.BankWidth(3, 1, 0.5);
            Assert.True(hi > lo);
            Assert.Equal(3 * 0.6, lo, 6);
            Assert.Equal(3 * 1.4, hi, 6);
            Assert.True(RiverCharacter.BankWidth(3, 0.5, 0) > RiverCharacter.BankWidth(3, 0.5, 1));
        }

        [Fact]
        public void InStrip_FullInside_RaggedLastBlock_NoneBeyond()
        {
            Assert.True(RiverCharacter.InStrip(1, 3, 0.99));
            Assert.True(RiverCharacter.InStrip(2, 3, 0.99));
            Assert.False(RiverCharacter.InStrip(3.2, 3, 0.0));
            Assert.False(RiverCharacter.InStrip(0, 3, 0));               // the water column itself
            Assert.True(RiverCharacter.InStrip(2.5, 3, 0.3));            // last block: chance 0.5
            Assert.False(RiverCharacter.InStrip(2.5, 3, 0.7));
            Assert.False(RiverCharacter.InStrip(1, 0, 0));
            // The ragged edge: about half the columns at 2.5 of a 3-block strip are in.
            var rnd = new Random(7);
            int n = Enumerable.Range(0, 2000).Count(_ => RiverCharacter.InStrip(2.5, 3, rnd.NextDouble()));
            Assert.InRange(n, 850, 1150);
        }

        [Fact]
        public void Bed_SandyIsMostlySand_RockyIsGravelAndCrackedRock()
        {
            var sandy = Enumerable.Range(0, 100).Select(k => RiverCharacter.Bed(0.1, k / 100.0)).ToList();
            Assert.True(sandy.Count(m => m == CharacterMaterial.Sand) >= 80);
            Assert.DoesNotContain(CharacterMaterial.Cracked, sandy);
            var rocky = Enumerable.Range(0, 100).Select(k => RiverCharacter.Bed(0.9, k / 100.0)).ToList();
            Assert.DoesNotContain(CharacterMaterial.Sand, rocky);
            Assert.Contains(CharacterMaterial.Cracked, rocky);
            Assert.Contains(CharacterMaterial.Gravel, rocky);
            var mixed = Enumerable.Range(0, 100).Select(k => RiverCharacter.Bed(0.5, k / 100.0)).ToList();
            Assert.Contains(CharacterMaterial.Sand, mixed); Assert.Contains(CharacterMaterial.Gravel, mixed);
        }

        [Fact]
        public void Bank_SandyIsSand_MixedSandAtTheWater_RockyGravelAndRock()
        {
            Assert.Equal(CharacterMaterial.Sand, RiverCharacter.Bank(0.1, 3, 0.9));
            Assert.Equal(CharacterMaterial.Sand, RiverCharacter.Bank(0.5, 1, 0.9));
            Assert.Equal(CharacterMaterial.Gravel, RiverCharacter.Bank(0.5, 3, 0.9));
            Assert.Equal(CharacterMaterial.Gravel, RiverCharacter.Bank(0.9, 1, 0.2));
            Assert.Equal(CharacterMaterial.Rock, RiverCharacter.Bank(0.9, 1, 0.9));
        }

        [Fact]
        public void Loose_OnlyOnRockyBanks_AndSparse()
        {
            Assert.Equal(CharacterLoose.None, RiverCharacter.Loose(0.1, 0.0));
            Assert.Equal(CharacterLoose.None, RiverCharacter.Loose(0.5, 0.0));
            Assert.Equal(CharacterLoose.Boulders, RiverCharacter.Loose(0.9, 0.01));
            Assert.Equal(CharacterLoose.Stones, RiverCharacter.Loose(0.9, 0.05));
            int n = Enumerable.Range(0, 1000).Count(k => RiverCharacter.Loose(0.9, k / 1000.0) != CharacterLoose.None);
            Assert.InRange(n, 60, 80);
        }

        [Fact]
        public void Codes_UseVerifiedPatternsWithGraniteFallbacks()
        {
            Assert.Equal(new[] { "sand-sandstone", "sand-granite" }, RiverCharacter.Codes(CharacterMaterial.Sand, "sandstone"));
            Assert.Equal(new[] { "gravel-basalt", "gravel-granite" }, RiverCharacter.Codes(CharacterMaterial.Gravel, "basalt"));
            Assert.Equal(new[] { "crackedrock-halite", "crackedrock-granite", "gravel-halite", "gravel-granite" }, RiverCharacter.Codes(CharacterMaterial.Cracked, "halite"));
            // 1.1.0-dev.30: no cobblestone anywhere (a player-made block in Vintage Story).
            foreach (CharacterMaterial m in Enum.GetValues(typeof(CharacterMaterial)))
                foreach (var code in RiverCharacter.Codes(m, "granite")) Assert.DoesNotContain("cobble", code);
            Assert.Equal("rock-andesite", RiverCharacter.Codes(CharacterMaterial.Rock, "andesite")[0]);
            Assert.Equal("gravel-granite", RiverCharacter.Codes(CharacterMaterial.Gravel, null)[0]);
            Assert.Empty(RiverCharacter.Codes(CharacterMaterial.None, "granite"));
        }

        [Fact]
        public void Zone_FollowsTheCarvedPolyline_NotTheStraightChord()
        {
            // A dog-leg node: straight chord (0,0) -> (0,100), carved line bent 40 blocks out at the middle.
            var z = new CharacterZone(new[] { new P2(0, 0), new P2(40, 50), new P2(0, 100) }, 10, 6, 0.2, 0.8, 8);
            var (d, t) = z.Nearest(40, 50);
            Assert.Equal(0, d, 6);
            Assert.Equal(0.5, t, 6);
            var (edge, _) = z.Edge(0, 50);                       // on the chord, far from the carved channel
            Assert.True(edge > 20);
            Assert.Equal(10, z.HalfAt(0), 6); Assert.Equal(6, z.HalfAt(1), 6); Assert.Equal(8, z.HalfAt(0.5), 6);
            // Clamped at the ends: a point past the source tip is not "beside" the channel.
            var (dEnd, tEnd) = z.Nearest(0, 160);
            Assert.Equal(60, dEnd, 6);
            Assert.Equal(1, tEnd, 6);
            Assert.True(z.MinX <= -18 && z.MaxX >= 58);
        }

        [Fact]
        public void Zones_RebuiltRegionReplacesNodes_AndNearFindsThem()
        {
            CharacterZones.Clear();
            try
            {
                var a = new CharacterZone(new[] { new P2(1000, 1000), new P2(1300, 1000) }, 10, 10, 0.3, 0.3, 8);
                CharacterZones.Add(a);
                CharacterZones.Add(new CharacterZone(new[] { new P2(1000, 1000), new P2(1300, 1000) }, 10, 10, 0.7, 0.7, 8));
                Assert.Equal(1, CharacterZones.Count);
                var near = CharacterZones.Near(1100, 990, 1131, 1021);
                Assert.Single(near);
                Assert.Equal(0.7, near[0].RockStart);
                Assert.Null(CharacterZones.Near(5000, 5000, 5031, 5031));
            }
            finally { CharacterZones.Clear(); }
        }
    }
}
