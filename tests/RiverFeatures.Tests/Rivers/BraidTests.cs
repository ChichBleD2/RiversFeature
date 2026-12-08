using System;
using System.Collections.Generic;
using System.Linq;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>1.1: braided reaches (Braids.Plan), pure planner.</summary>
    public class BraidTests
    {
        const float RiversMax = 50f;

        /// <summary>A straight main stem from (1000, 1000) heading +Z: <paramref name="count"/> nodes of <paramref name="len"/> blocks.</summary>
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

        static Func<int, double> Rnd(long seed) => salt => RiverNet.Hash01(seed, 7, 11, salt);
        static double Flat(IReadOnlyList<P2> pts, double edge) => 0;

        static List<BraidReach> Plan(List<NetNode> net, Func<IReadOnlyList<P2>, double, double> slope = null, BraidOptions o = null,
            long seed = 1, bool[] exclude = null, IReadOnlyList<P2> keep = null, Func<List<P2>, float, double> clearance = null)
            => Braids.Plan(net, RiverNet.Classify(net), RiversMax, o ?? new BraidOptions(), slope ?? Flat, clearance, keep, exclude, Rnd(seed));

        static double DistToStem(P2 p, List<NetNode> net) => net.Min(n => RiverNet.DistToSegment(p, n.Start, n.End));

        [Fact]
        public void WideFlatLongRiver_GetsOneBraid()
        {
            var b = Assert.Single(Plan(Stem(8)));
            Assert.Equal(b.Count - 1, b.Channels.Count);
            Assert.True(b.Nodes.Count > 0);
        }

        [Fact]
        public void Plan_IsDeterministic()
        {
            var a = Plan(Stem(8), seed: 42); var b = Plan(Stem(8), seed: 42);
            Assert.Equal(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.Equal(a[i].Reach, b[i].Reach);
                Assert.Equal(a[i].Channels.Count, b[i].Channels.Count);
                for (int j = 0; j < a[i].Channels.Count; j++) Assert.Equal(a[i].Channels[j], b[i].Channels[j]);
            }
        }

        [Fact]
        public void SubChannels_StartAndEnd_OnTheStem()
        {
            var net = Stem(8);
            for (long seed = 1; seed <= 20; seed++)
                foreach (var b in Plan(net, seed: seed))
                {
                    Assert.True(DistToStem(b.Reach[0], net) < 1e-6);
                    Assert.True(DistToStem(b.Reach[^1], net) < 1e-6);
                    foreach (var ch in b.Channels)
                    {
                        Assert.Equal(b.Reach[0], ch[0]);
                        Assert.Equal(b.Reach[^1], ch[^1]);
                    }
                }
        }

        [Fact]
        public void MinGap_Holds_BetweenStemAndSubChannels_AndBetweenSubChannels()
        {
            var net = Stem(8);
            var o = new BraidOptions();
            int checkedBraids = 0;
            for (long seed = 1; seed <= 30; seed++)
                foreach (var b in Plan(net, o: o, seed: seed))
                {
                    checkedBraids++;
                    double gap = Braids.MinGap(b.SubSize, o), ramp = o.EndZone * 2 * b.StemSize;
                    for (int j = 0; j < b.Channels.Count; j++)
                        foreach (var p in Braids.Dense(b.Channels[j], 4))
                        {
                            if ((p - b.Reach[0]).Length < ramp || (p - b.Reach[^1]).Length < ramp) continue;
                            Assert.True(DistToStem(p, net) - b.StemSize - b.SubSize >= gap - 1e-6);
                            for (int k = 0; k < b.Channels.Count; k++)
                                if (k != j) Assert.True(Braids.DistToPolyline(p, b.Channels[k]) - 2 * b.SubSize >= gap - 1e-6);
                        }
                }
            Assert.True(checkedBraids > 0);
        }

        [Fact]
        public void Count_AndSubWidth_InBounds()
        {
            var net = Stem(8);
            var seen = new HashSet<int>();
            for (long seed = 1; seed <= 60; seed++)
                foreach (var b in Plan(net, seed: seed))
                {
                    Assert.InRange(b.Count, 2, 4);
                    Assert.Equal(b.Count - 1, b.Channels.Count);
                    Assert.Equal(b.StemSize / b.Count * 1.1f, b.SubSize, 4);
                    seen.Add(b.Count);
                }
            Assert.True(seen.Count >= 2);   // more than one count is rolled
        }

        [Fact]
        public void TooSteep_OrUnknownTerrain_GivesNoBraid()
        {
            Assert.Empty(Plan(Stem(8), slope: (p, e) => 0.05));
            Assert.Empty(Plan(Stem(8), slope: (p, e) => double.NaN));
            // Flat on the centre line but a steep valley side: still none.
            Assert.Empty(Plan(Stem(8), slope: (p, e) => e > 0 ? 0.05 : 0));
        }

        [Fact]
        public void NarrowRiver_GivesNoBraid() => Assert.Empty(Plan(Stem(8, size: 20)));

        [Fact]
        public void ShortRiver_GivesNoBraid() => Assert.Empty(Plan(Stem(2)));   // 500 blocks: no 300-block reach 200 from both ends

        [Fact]
        public void Reach_KeepsClear_OfMouthAndSource()
        {
            var net = Stem(8);
            for (long seed = 1; seed <= 20; seed++)
                foreach (var b in Plan(net, seed: seed))
                {
                    Assert.True(Braids.DistToPolyline(net[0].Start, b.Reach) >= 200 - 1e-6);
                    Assert.True(Braids.DistToPolyline(net[^1].End, b.Reach) >= 200 - 1e-6);
                }
        }

        [Fact]
        public void Confluences_EveryFewHundredBlocks_LeaveNoRoom()
        {
            // Tributaries leave the stem at every joint (250 blocks apart): no 300-block reach keeps 200 from each.
            var net = Stem(8);
            int stem = net.Count;
            for (int i = 0; i < stem - 1; i++)
                net.Add(new NetNode { Start = net[i].End, End = net[i].End + new P2(400, 0), Parent = i, StartSize = 10, EndSize = 10 });
            Assert.Empty(Plan(net));
        }

        [Fact]
        public void Reach_KeepsClear_OfCallerFeatures()
        {
            var net = Stem(8);
            var keep = new List<P2> { new P2(1000, 1500), new P2(1000, 1250) };
            foreach (var b in Plan(net, keep: keep))
                foreach (var k in keep) Assert.True(Braids.DistToPolyline(k, b.Reach) >= 200 - 1e-6);
        }

        [Fact]
        public void BlockedByCallerClearance_GivesNoBraid() => Assert.Empty(Plan(Stem(8), clearance: (pts, w) => 5));

        [Fact]
        public void DryStem_GivesNoBraid() => Assert.Empty(Plan(Stem(8), exclude: Enumerable.Repeat(true, 8).ToArray()));

        [Fact]
        public void ZeroChance_OrZeroPerRiver_GivesNothing()
        {
            Assert.Empty(Plan(Stem(8), o: new BraidOptions { Chance = 0 }));
            Assert.Empty(Plan(Stem(8), o: new BraidOptions { MaxPerRiver = 0 }));
        }

        [Fact]
        public void SubChannels_StayClear_OfOtherTreeNodes()
        {
            // A tributary running parallel 60 blocks beside the stem's middle (joined far downstream): any braid must keep
            // TreeClearance of land from it.
            var net = Stem(8);
            net.Add(new NetNode { Start = net[0].End, End = net[0].End + new P2(90, 300), Parent = 0, StartSize = 10, EndSize = 10 });
            net.Add(new NetNode { Start = net[^1].End, End = net[^1].End + new P2(0, 1200), Parent = net.Count - 1, StartSize = 10, EndSize = 10 });
            var o = new BraidOptions();
            foreach (var b in Plan(net, o: o))
                foreach (var ch in b.Channels)
                    foreach (var p in Braids.Dense(ch, 4))
                    {
                        var t = net[^1];
                        Assert.True(RiverNet.DistToSegment(p, t.Start, t.End) - t.StartSize - b.SubSize >= o.TreeClearance - 1e-6);
                    }
        }
    }
}
