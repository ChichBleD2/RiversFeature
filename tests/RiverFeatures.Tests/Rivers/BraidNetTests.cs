using System;
using System.Collections.Generic;
using System.Linq;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>1.1.0-dev.16: BraidNet, the braided-channel planner (Layer A).</summary>
    public class BraidNetTests
    {
        static (List<P2> line, List<float> sizes) Straight(double length, float size, double step = 50)
        {
            var line = new List<P2>(); var sizes = new List<float>();
            for (double x = 0; x <= length + 1e-9; x += step) { line.Add(new P2(1000 + x, 1000)); sizes.Add(size); }
            return (line, sizes);
        }

        static Func<int, double> Rnd(int s) => salt => RiverNet.Hash01(7, s, 3, salt);

        static List<BraidSet> Plan(List<P2> line, List<float> sizes, BraidNetOptions o, Func<IReadOnlyList<P2>, double, double> slope = null,
            IReadOnlyList<(P2 a, P2 b, float size)> others = null, int s = 1, BraidNetStats stats = null)
            => BraidNet.PlanLine(line, sizes, 0, 0, o, others, null, null, slope ?? ((p, e) => 0.0), Rnd(s), r => stats?.Add(r));

        [Fact]
        public void BraidLength_ComesFromTheConfig_AndTheMultiplierScalesIt()
        {
            // 1.1.0-dev.23: braid length is max(BraidMinLength, BraidLengthWidths x width) x BraidLengthMultiplier
            // (was a fixed max(120, 16 x width) x a random 1..1.6).
            var c = new HierarchyConfig();
            var o = c.BraidNet(1);
            Assert.Equal(64, o.ReachMin); Assert.Equal(8, o.ReachWidths); Assert.Equal(1, o.ReachMultiplier);
            var d = c.BraidNet(1, delta: true);
            Assert.Equal(64, d.ReachMin); Assert.Equal(8, d.ReachWidths);
            var big = new HierarchyConfig { BraidMinLength = 300, BraidLengthWidths = 30 }.BraidNet(1, delta: true);
            Assert.Equal(80, big.ReachMin); Assert.Equal(10, big.ReachWidths);   // delta braids stay at most 80 blocks / 10 widths
            var bad = new HierarchyConfig { BraidLengthMultiplier = 99 }; bad.Sanitize();
            Assert.Equal(3, bad.BraidLengthMultiplier);

            var (line, sizes) = Straight(6000, 8);
            static double Len(BraidSet b) => (b.Reach[^1] - b.Reach[0]).Length;
            var oldO = c.BraidNet(1); oldO.ReachMin = 120; oldO.ReachWidths = 16; oldO.ReachMultiplier = 1.3;
            var now = Plan(line, sizes, o); var before = Plan(line, sizes, oldO);
            Assert.NotEmpty(now); Assert.NotEmpty(before);
            Assert.True(now.Average(Len) < 0.9 * before.Average(Len), now.Average(Len) + " vs " + before.Average(Len));
            Assert.True(now.Count > before.Count);
            // No randomness: every braid is its base length x the multiplier, unless the low-angle retry lengthened it (x1.8).
            foreach (var m in new[] { 1.0, 2.0 })
            {
                var om = c.BraidNet(1); om.ReachMultiplier = m;
                double basis = Math.Max(64, 8 * 2 * 8) * m;
                foreach (var b in Plan(line, sizes, om))
                {
                    double l = Len(b);
                    if (b.Reach[^1].X > line[^1].X - 1) continue;   // the last braid may be cut short by the end of the line
                    Assert.True(Math.Abs(l - basis) < 1 || Math.Abs(l - basis * 1.8) < 1 || Math.Abs(l - basis * 1.8 * 1.8) < 1, m + ": " + l);
                }
            }
        }

        [Fact]
        public void CrossLinks_JoinNeighbouringChannels_DownstreamAndAcrossBars()
        {
            // 1.1.0-dev.24: cross-links between neighbouring channels of a braid (BraidLinkChance, BraidLinksPerPair).
            var (line, sizes) = Straight(6000, 10);
            var c = new HierarchyConfig { BraidLinkChance = 1, BraidLinksPerPair = 3 };
            var o = c.BraidNet(1);
            Assert.Equal(1, o.LinkChance); Assert.Equal(3, o.LinksPerPair);
            var sets = Plan(line, sizes, o);
            Assert.NotEmpty(sets);
            int links = sets.Sum(b => b.Links.Count);
            Assert.True(links > 0, "no cross-links in " + sets.Count + " braids");
            foreach (var b in sets)
                foreach (var l in b.Links)
                {
                    Assert.Equal(0, l.FlowShare);
                    // Downstream end first: the line runs downstream to upstream along +X, so the link's first point lies at lower X.
                    Assert.True(l.Points[0].X < l.Points[^1].X, "link runs against the flow");
                    // Both ends sit on channels of this braid (the river or a side channel).
                    var chans = b.Channels.Select(ch => ch.Points).Append(b.Reach).ToList();
                    Assert.Contains(chans, ch => BraidNet.DistToPolyline(l.Points[0], ch) < 1.5);
                    Assert.Contains(chans, ch => BraidNet.DistToPolyline(l.Points[^1], ch) < 1.5);
                    Assert.True(BraidNet.MaxTurn(l.Points) <= o.MaxTurnDegrees + 1e-6);
                }
            // Off: no links, and the braids themselves are unchanged.
            var none = Plan(line, sizes, new HierarchyConfig { BraidLinkChance = 0 }.BraidNet(1));
            Assert.All(none, b => Assert.Empty(b.Links));
            Assert.Equal(none.Count, Plan(line, sizes, new HierarchyConfig { BraidLinkChance = 0 }.BraidNet(1)).Count);
            Assert.Equal(none.Select(b => b.Channels.Count), sets.Select(b => b.Channels.Count).Take(none.Count));
        }

        [Fact]
        public void Omega_MatchesSinuosity()
        {
            Assert.Equal(0, BraidNet.OmegaForSinuosity(1));
            foreach (var k in new[] { 1.05, 1.15, 1.5 })
            {
                double w = BraidNet.OmegaForSinuosity(k);
                Assert.Equal(k, 1 / BraidNet.J0(w), 4);
            }
            Assert.True(BraidNet.OmegaForSinuosity(1.5) > BraidNet.OmegaForSinuosity(1.15));
        }

        [Fact]
        public void SineMeander_HasTheAskedBelt_AndIsCentred()
        {
            var y = BraidNet.SineMeander(600, 4, 1.15, 40, 0.3);
            Assert.Equal(151, y.Length);
            Assert.InRange(y.Max() - y.Min(), 28, 46);
            Assert.InRange(Math.Abs(y.Average()), 0, 1e-6);
            Assert.All(BraidNet.SineMeander(600, 4, 1.0, 40, 0), v => Assert.Equal(0, v));
        }

        [Fact]
        public void Smoothing_KeepsEnds_AndCalmsZigzags()
        {
            var v = Enumerable.Range(0, 21).Select(i => i % 2 == 0 ? 5.0 : -5.0).ToArray();
            var s = BraidNet.SmoothValues(v, 3, 0.8, 3);
            Assert.Equal(v[0], s[0]); Assert.Equal(v[^1], s[^1]);
            Assert.True(s.Skip(1).Take(19).All(x => Math.Abs(x) < 2.5));
        }

        [Fact]
        public void Shares_AddUp_AndGiveDifferentWidths()
        {
            var sh = BraidNet.Shares(3, 0.45, j => new[] { 0.1, 0.9, 0.5 }[j]);
            Assert.Equal(0.45, sh.Sum(), 9);
            Assert.True(sh[1] > sh[2] && sh[2] > sh[0]);
            Assert.Equal(10f, BraidNet.WidthFor(20, 0.25), 4);
        }

        [Fact]
        public void LongFlatReach_GetsSeveralSmoothBraids_WithoutACap()
        {
            var (line, sizes) = Straight(8000, 14);
            var o = new BraidNetOptions { Chance = 1 };
            var st = new BraidNetStats();
            var sets = Plan(line, sizes, o, stats: st);
            Assert.True(sets.Count >= 3, "braids: " + sets.Count + " " + st);
            foreach (var b in sets)
            {
                Assert.NotEmpty(b.Channels);
                foreach (var ch in b.Channels)
                {
                    Assert.Equal(b.Reach[0], ch.Points[0]);
                    Assert.Equal(b.Reach[^1], ch.Points[^1]);
                    Assert.True(BraidNet.MaxTurn(ch.Points) <= o.MaxTurnDegrees + 1e-6);
                    Assert.Equal(ch.Points.Count, ch.HalfWidths.Count);
                    Assert.True(ch.HalfWidths.Max() < b.ParentSize);
                    // Low angle at the split: the first piece heads along the parent.
                    var d = (ch.Points[1] - ch.Points[0]).Normalized();
                    Assert.True(Math.Abs(d.Z) < Math.Sin(o.HeadingDegrees * Math.PI / 180));
                    // Off to its side in the middle, clear of the parent's bank.
                    var mid = ch.Points[ch.Points.Count / 2];
                    Assert.True(Math.Abs(mid.Z - 1000) > b.ParentSize + ch.HalfWidths[ch.Points.Count / 2]);
                }
                Assert.InRange(b.Channels.Sum(c => c.FlowShare), o.SideFlowMin - 1e-9, o.SideFlowMax + 1e-9);
            }
            // Braids follow one another with at least Spacing of free parent between them.
            for (int k = 1; k < sets.Count; k++) Assert.True(sets[k].Reach[0].X - sets[k - 1].Reach[^1].X >= o.Spacing - 1e-6);
        }

        [Fact]
        public void SideChannels_HaveUnequalWidths()
        {
            var (line, sizes) = Straight(4000, 20);
            var o = new BraidNetOptions { Chance = 1, MinChannels = 2, MaxChannels = 3 };
            bool unequal = false;
            for (int s = 1; s < 6 && !unequal; s++)
                foreach (var b in Plan(line, sizes, o, s: s))
                    if (b.Channels.Count > 1 && Math.Abs(b.Channels[0].FlowShare - b.Channels[1].FlowShare) > 0.01) unequal = true;
            Assert.True(unequal);
        }

        [Fact]
        public void SteepGround_GetsNoBraid()
        {
            var (line, sizes) = Straight(3000, 14);
            var stats = new BraidNetStats();
            Assert.Empty(Plan(line, sizes, new BraidNetOptions { Chance = 1 }, (p, e) => 0.2, stats: stats));
            Assert.True(stats[BraidNetStats.Reason.Slope] > 0);
        }

        [Fact]
        public void OneSteepSide_PutsChannelsOnTheFlatSide()
        {
            var (line, sizes) = Straight(3000, 14);
            // Ground north of the river (Z > 1000) is steep.
            var sets = Plan(line, sizes, new BraidNetOptions { Chance = 1 }, (p, e) => p.Average(q => q.Z) > 1001 ? 0.3 : 0.0);
            Assert.NotEmpty(sets);
            foreach (var b in sets) foreach (var ch in b.Channels) Assert.True(ch.Points.All(q => q.Z <= 1000 + 1e-6));
        }

        [Fact]
        public void OtherChannelsNearby_AreKeptClear()
        {
            var (line, sizes) = Straight(3000, 14);
            var o = new BraidNetOptions { Chance = 1 };
            // Other rivers 60 blocks either side, all the way along: no room.
            var others = new List<(P2 a, P2 b, float size)> { (new P2(900, 1060), new P2(4100, 1060), 8f), (new P2(900, 940), new P2(4100, 940), 8f) };
            var stats = new BraidNetStats();
            Assert.Empty(Plan(line, sizes, o, null, others, stats: stats));
            Assert.True(stats[BraidNetStats.Reason.OtherGap] > 0);
            // With room, every side channel keeps Clearance from them.
            var far = new List<(P2 a, P2 b, float size)> { (new P2(900, 1400), new P2(4100, 1400), 8f) };
            foreach (var b in Plan(line, sizes, o, null, far))
                foreach (var ch in b.Channels)
                    foreach (var p in BraidNet.Dense(ch.Points, 4))
                        Assert.True(1400 - p.Z - 8 - ch.HalfWidths.Max() >= o.Clearance - 1e-6);
        }

        [Fact]
        public void BendingParent_StillSmooth_AndAlongItsHeading()
        {
            // A wide gentle arc (radius 1500, 100 degrees).
            var line = new List<P2>(); var sizes = new List<float>();
            for (int k = 0; k <= 60; k++) { double a = k / 60.0 * 100 * Math.PI / 180; line.Add(new P2(1000 + 1500 * Math.Sin(a), 1000 + 1500 * (1 - Math.Cos(a)))); sizes.Add(14); }
            var o = new BraidNetOptions { Chance = 1 };
            var sets = Plan(line, sizes, o);
            Assert.NotEmpty(sets);
            foreach (var b in sets) foreach (var ch in b.Channels) Assert.True(BraidNet.MaxTurn(ch.Points) <= o.MaxTurnDegrees + 1e-6);
        }

        [Fact]
        public void NarrowParent_GetsNoBraid()
        {
            var (line, sizes) = Straight(3000, 3);
            var stats = new BraidNetStats();
            Assert.Empty(Plan(line, sizes, new BraidNetOptions { Chance = 1 }, stats: stats));
            Assert.True(stats[BraidNetStats.Reason.Narrow] > 0);
        }

        [Fact]
        public void Plan_IsDeterministic()
        {
            var (line, sizes) = Straight(3000, 14);
            var o = new BraidNetOptions { Chance = 0.6 };
            var a = Plan(line, sizes, o, s: 4); var b = Plan(line, sizes, o, s: 4);
            Assert.Equal(a.Count, b.Count);
            for (int k = 0; k < a.Count; k++)
                Assert.Equal(a[k].Channels.SelectMany(c => c.Points), b[k].Channels.SelectMany(c => c.Points));
        }

        [Fact]
        public void Stats_CountEveryReason()
        {
            var s = new BraidNetStats();
            s.Add(BraidNetStats.Reason.Placed); s.Add(BraidNetStats.Reason.Placed); s.Add(BraidNetStats.Reason.Slope);
            Assert.Equal("Slope 1, Placed 2", s.ToString());
            s.Clear();
            Assert.Equal("none", s.ToString());
        }

        [Fact]
        public void Offset_ShiftsLeftOfTravel()
        {
            var o = Polylines.Offset(new List<P2> { new P2(0, 0), new P2(10, 0) }, 3);
            Assert.Equal(3, o[0].Z, 9); Assert.Equal(3, o[1].Z, 9);
        }
    }
}
