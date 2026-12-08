using System;
using System.Collections.Generic;
using System.Linq;
using RiverFeatures.Rivers;
using Xunit;
using Stage = RiverFeatures.Rivers.BraidStats.Stage;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>1.1: braid diagnostics (BraidStats): which rule stopped a river, per river and per candidate reach.</summary>
    public class BraidStatsTests
    {
        const float RiversMax = 50f;

        static List<NetNode> Stem(int count, double len = 250, float size = 32)
        {
            var net = new List<NetNode>();
            var at = new P2(1000, 1000);
            for (int i = 0; i < count; i++)
            {
                var end = at + new P2(0, len);
                net.Add(new NetNode { Start = at, End = end, Parent = i - 1, StartSize = size, EndSize = size });
                at = end;
            }
            return net;
        }

        static BraidStats Run(List<NetNode> net, Func<IReadOnlyList<P2>, double, double> slope = null, BraidOptions o = null,
            IReadOnlyList<P2> keep = null, bool[] exclude = null, Func<List<P2>, float, double> clearance = null)
        {
            var st = new BraidStats();
            Braids.Plan(net, RiverNet.Classify(net), RiversMax, o ?? new BraidOptions(), slope ?? ((p, e) => 0), clearance, keep, exclude,
                salt => RiverNet.Hash01(1, 7, 11, salt), st);
            return st;
        }

        static Stage Only(BraidStats st)
        {
            Assert.Equal(1, st.Rivers);
            Assert.Equal(1, st.RiverStage.Sum());
            return (Stage)Array.FindIndex(st.RiverStage, v => v == 1);
        }

        [Fact] public void WideFlatLong_IsPlaced() => Assert.Equal(Stage.Placed, Only(Run(Stem(8))));
        [Fact] public void ZeroChance_StopsAtChance() => Assert.Equal(Stage.Chance, Only(Run(Stem(8), o: new BraidOptions { Chance = 0 })));
        [Fact] public void Short_StopsAtStemLength() => Assert.Equal(Stage.StemTooShort, Only(Run(Stem(2))));
        [Fact] public void Dry_StopsAtDry() => Assert.Equal(Stage.Dry, Only(Run(Stem(8), exclude: Enumerable.Repeat(true, 8).ToArray())));
        [Fact] public void Narrow_StopsAtWidth() => Assert.Equal(Stage.Narrow, Only(Run(Stem(8, size: 20))));
        [Fact] public void Steep_StopsAtCentreSlope() => Assert.Equal(Stage.CentreSlope, Only(Run(Stem(8), slope: (p, e) => 0.05)));
        [Fact] public void Unknown_StopsAtSlopeUnknown() => Assert.Equal(Stage.SlopeUnknown, Only(Run(Stem(8), slope: (p, e) => double.NaN)));
        [Fact] public void SteepValley_StopsAtValleySlope() => Assert.Equal(Stage.ValleySlope, Only(Run(Stem(8), slope: (p, e) => e > 0 ? 0.05 : 0)));
        [Fact] public void Blocked_StopsAtClearance() => Assert.Equal(Stage.Clearance, Only(Run(Stem(8), clearance: (pts, w) => 5)));

        [Fact]
        public void FeaturesEverywhere_StopAtNearFeature()
        {
            var keep = Enumerable.Range(0, 21).Select(k => new P2(1000, 1000 + 100 * k)).ToList();
            Assert.Equal(Stage.NearFeature, Only(Run(Stem(8), keep: keep)));
        }

        [Fact]
        public void Candidates_AreCounted_AndRecordsHoldTheNumbersSeen()
        {
            var st = Run(Stem(8), slope: (p, e) => 0.05);
            Assert.True(st.Rejected[(int)Stage.CentreSlope] > 1);           // every candidate start was tried
            Assert.Equal(0.05, st.MinCentreSlope, 9);
            Assert.True(double.IsNaN(st.MinValleySlope));
            Assert.Equal(32, st.MaxStemSize, 3);
            Assert.Equal(30, st.NeededSize, 3);
            Assert.Equal(2000, st.MaxStemLength, 3);
            Assert.Contains("CentreSlope", st.ToString());
        }

        [Fact]
        public void Merge_AddsCounts_AndKeepsExtremes()
        {
            var a = Run(Stem(8)); var b = Run(Stem(8, size: 20));
            var all = new BraidStats(); all.Merge(a); all.Merge(b); all.Merge(null);
            Assert.Equal(2, all.Rivers);
            Assert.Equal(1, all.RiverStage[(int)Stage.Placed]);
            Assert.Equal(1, all.RiverStage[(int)Stage.Narrow]);
            Assert.Equal(32, all.MaxStemSize, 3);
        }

        [Fact]
        public void Stats_DoNotChangeThePlan()
        {
            var net = Stem(8);
            var plain = Braids.Plan(net, RiverNet.Classify(net), RiversMax, new BraidOptions(), (p, e) => 0, null, null, null, salt => RiverNet.Hash01(1, 7, 11, salt));
            var withStats = Braids.Plan(net, RiverNet.Classify(net), RiversMax, new BraidOptions(), (p, e) => 0, null, null, null, salt => RiverNet.Hash01(1, 7, 11, salt), new BraidStats());
            Assert.Equal(plain.Count, withStats.Count);
            for (int i = 0; i < plain.Count; i++) Assert.Equal(plain[i].Reach, withStats[i].Reach);
        }
    }
}
