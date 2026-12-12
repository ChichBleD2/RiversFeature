using System;
using System.Collections.Generic;
using System.Linq;
using RiverFeatures.Rivers;
using Xunit;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>1.1.0-dev.18: Braided deltas read as a net of channels (many narrow arms of varying width, cross-links, bars).</summary>
    public class BraidedDeltaTests
    {
        static List<NetNode> River()
        {
            var net = new List<NetNode>();
            var at = new P2(5000, 0);
            for (int i = 0; i < 6; i++) { var end = at + new P2(0, 250); net.Add(new NetNode { Start = at, End = end, Parent = i - 1, StartSize = 40, EndSize = 40 }); at = end; }
            return net;
        }

        static double Ocean(P2 q) => q.Z < 300 ? 255 : 0;

        static DeltaOptions Braided() => new DeltaOptions { Chance = 1, MinLength = 200, MaxLength = 200, SpreadDegrees = 45, SmallShare = 0, ShallowShare = 0, BraidedShare = 1, ArmGap = 12 };

        [Fact]
        public void BraidedDelta_HasManyNarrowArms_OfVaryingWidth()
        {
            bool varied = false; int most = 0; float widest = 0;
            for (int s = 1; s <= 12; s++)
            {
                var net = River();
                var ch = RiverNet.CoastDelta(net, RiverNet.Classify(net), 0, 50, Braided(), Ocean, 30, null, salt => RiverNet.Hash01(s, 3, 5, salt));
                if (ch.Count == 0) continue;
                Assert.All(ch, c => Assert.Equal(DeltaKind.Braided, c.Kind));
                // 1.1.0-dev.24: each arm carries an even share of the flow: at most 2 x WidthShare x river / sqrt(4 arms + stem).
                Assert.All(ch, c => Assert.True(c.Size <= 40 * 0.5f * 2f / (float)Math.Sqrt(5) + 1e-3, "arm half-width " + c.Size));
                widest = Math.Max(widest, ch.Max(c => c.Size));
                most = Math.Max(most, ch.Count);
                if (ch.Select(c => c.Size).Distinct().Count() > 1) varied = true;
            }
            Assert.True(most >= 3, "most arms " + most);
            Assert.True(varied);
            // 1.1.0-dev.24 (901,-5373): no longer a quarter of the river (10 here) at most: a wide river feeds wide arms.
            Assert.True(widest > 40 * 0.5f * 0.5f, "widest arm " + widest);
        }

        [Fact]
        public void BraidedDelta_PlansFourToEightArms_EvenWithLowBranching()
        {
            // CHANGELOG 1.1.0-dev.18: Braided deltas plan 4 to 8 arms. A low-branching climate (extra = -1) used to roll 3.
            foreach (double branching in new[] { 0.0, 0.5, 1.0 })
                for (int s = 1; s <= 40; s++)
                {
                    var net = River();
                    RiverNet.CoastDelta(net, RiverNet.Classify(net), 0, 50, Braided(), Ocean, 30, null, salt => RiverNet.Hash01(s, 7, 11, salt),
                        out _, out int rolled, 24, 1.0, branching);
                    if (rolled == 0) continue;
                    Assert.InRange(rolled, 4, 8);
                }
        }

        static List<List<P2>> Fan(P2 apex, int n, double len, double spreadDeg)
        {
            var arms = new List<List<P2>>();
            for (int i = 0; i < n; i++)
            {
                double a = (-spreadDeg / 2 + spreadDeg * i / (n - 1)) * Math.PI / 180;
                var dir = new P2(Math.Sin(a), -Math.Cos(a));   // the sea lies toward -Z
                var p = new List<P2>();
                for (double t = 0; t <= len; t += 8) p.Add(apex + dir * t);
                arms.Add(p);
            }
            return arms;
        }

        [Fact]
        public void CrossLinks_JoinNeighbours_HeadSeaward_AndKeepLandBetween()
        {
            var apex = new P2(1000, 1000);
            var arms = Fan(apex, 4, 400, 90);
            var sizes = arms.Select(_ => 8f).ToList();
            var links = DeltaLinks.Plan(arms, sizes, arms.Select(_ => true).ToList(), apex, new P2(0, -1), 10, 2, 2.5f, s => RiverNet.Hash01(9, 1, 1, s), null);
            Assert.NotEmpty(links);
            double cosMax = Math.Cos(DeltaLinks.MaxHeadingDegrees * Math.PI / 180);
            foreach (var l in links)
            {
                Assert.Equal(1, Math.Abs(l.From - l.To));                       // neighbouring arms only
                Assert.True(l.Size < 8);
                for (int k = 0; k + 1 < l.Points.Count; k++)
                    Assert.True(P2.Dot((l.Points[k] - l.Points[k + 1]).Normalized(), new P2(0, -1)) >= cosMax - 1e-9);   // no transverse cut
                for (int j = 0; j < arms.Count; j++)
                    if (j != l.From && j != l.To)
                        Assert.All(l.Points, p => Assert.True(BraidNet.DistToPolyline(p, arms[j]) >= 10 + 8 + l.Size - 1e-6));
            }
            // Links in both directions: an anastomosing net, not a ladder.
            Assert.Contains(links, l => l.From < l.To);
            Assert.Contains(links, l => l.From > l.To);
        }

        [Fact]
        public void CrossLinks_NeverOnDryArms_OrHighGround()
        {
            var apex = new P2(1000, 1000);
            var arms = Fan(apex, 3, 400, 90);
            var sizes = arms.Select(_ => 8f).ToList();
            Assert.DoesNotContain(DeltaLinks.Plan(arms, sizes, new List<bool> { true, false, true }, apex, new P2(0, -1), 10, 2, 2.5f, s => 0.5, null),
                l => l.From == 1 || l.To == 1);
            Assert.Empty(DeltaLinks.Plan(arms, sizes, arms.Select(_ => true).ToList(), apex, new P2(0, -1), 10, 2, 2.5f, s => 0.5, pts => true));
        }

        [Fact]
        public void ForBraided_GivesBarsNotMarsh()
        {
            var t = new DeltaTraits(1.2, DeltaBank.Mud, 0.9, 0.8, 0.5);
            Assert.Equal(DeltaLook.Overgrown, t.Look);
            var b = DeltaTraitRules.ForBraided(t);
            Assert.Equal(DeltaBank.Sand, b.Bank);
            Assert.Equal(DeltaLook.Sandy, b.Look);
            Assert.Equal(t.Moisture, b.Moisture);
            Assert.Equal(t.Scale, b.Scale);
        }

        [Fact]
        public void DeltaArm_GetsSideChannels_WithDeltaOptions()
        {
            // A 360-block delta arm of half-width 10, flat (no slope check, as Braided deltas): the delta options fit braids on it.
            var line = new List<P2>(); var sizes = new List<float>();
            for (double x = 0; x <= 360; x += 8) { line.Add(new P2(1000 + x, 1000)); sizes.Add(10); }
            var o = new HierarchyConfig { BraidDeltaChance = 1 }.BraidNet(1, delta: true);
            int placed = 0;
            for (int s = 1; s <= 6; s++)
                placed += BraidNet.PlanLine(line, sizes, 24, 32, o, null, null, null, null, salt => RiverNet.Hash01(s, 2, 2, salt)).Count;
            Assert.True(placed > 0);
        }
    }
}
