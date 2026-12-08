using System;
using System.Collections.Generic;
using System.Linq;
using OpenTK.Mathematics;
using RiverFeatures.Rivers;
using Xunit;
using Rock = RiverFeatures.Rivers.RapidRocks.Rock;

namespace RiverFeatures.Tests.Rivers
{
    /// <summary>1.1 rapids, lateral flow: the corridor leans to one bank (RapidCorridor, Layer B groove, Layer C lane and rocks).</summary>
    public class RapidCorridorTests
    {
        static IEnumerable<RapidCorridor> Many()
        {
            foreach (double half in new[] { 6.0, 8, 10, 14, 20, 25, 30 })
                foreach (double band in new[] { 24.0, 40, 64 })
                    foreach (double rin in new[] { 8.0, 16 })
                        for (int k = 0; k < 12; k++)
                            yield return RapidCorridor.Make(half, rin, rin + band, 2,
                                RiverNet.Hash01(7, k, (long)half, 1), RiverNet.Hash01(7, k, (long)band, 2), RiverNet.Hash01(7, k, (long)rin, 3));
        }

        static double End(RapidCorridor c) => c.BandTo + 16;

        [Fact]
        public void Side_SplitsAboutEvenly_AndIsDeterministic()
        {
            var o = new RapidOptions { Chance = 1 };
            int left = 0, right = 0;
            for (long seed = 1; seed <= 400; seed++)
            {
                var net = new List<NetNode>();
                var at = new P2(1000, 1000);
                for (int i = 0; i < 12; i++) { var e = at + new P2(0, 250); net.Add(new NetNode { Start = at, End = e, Parent = i - 1, StartSize = 20, EndSize = 20 }); at = e; }
                Func<int, int, double> rnd = (i, salt) => RiverNet.Hash01(seed, i, 3, salt);
                var a = Rapids.Plan(net, RiverNet.Classify(net), o, i => 0.2, null, null, rnd);
                var b = Rapids.Plan(net, RiverNet.Classify(net), o, i => 0.2, null, null, rnd);
                for (int r = 0; r < a.Count; r++)
                {
                    Assert.Equal(a[r].Corridor.Offset, b[r].Corridor.Offset);
                    if (a[r].Corridor.Bias > 0) left++; else if (a[r].Corridor.Bias < 0) right++;
                }
            }
            double share = left / (double)(left + right);
            Assert.True(left + right > 300);
            Assert.InRange(share, 0.4, 0.6);
        }

        [Fact]
        public void Corridor_KeepsClearanceFromTheBanks()
        {
            foreach (var c in Many())
                for (double a = -5; a <= End(c); a += 0.25)
                {
                    double edge = Math.Abs(c.Centre(a)) + RapidCorridor.CorridorHalf(c.Half);
                    double clear = c.Half - edge;
                    Assert.True(clear >= RapidCorridor.Clearance(c.Half) - 1e-9 || Math.Abs(c.Centre(a)) < 1e-9,
                        $"half {c.Half}: corridor edge {edge:0.00} leaves {clear:0.00}");
                }
        }

        [Fact]
        public void Offset_IsAShareOfTheWidth_AndZeroOnNarrowChannels()
        {
            foreach (var c in Many())
            {
                double mag = Math.Abs(c.Offset);
                Assert.True(mag <= RapidCorridor.MaxShare * c.Half + 1e-9);
                Assert.True(mag <= RapidCorridor.MaxOffset(c.Half) + 1e-9);
            }
            Assert.Equal(0, RapidCorridor.Make(6, 8, 48, 2, 0.1, 0.9, 0.3).Offset);
            var wide = RapidCorridor.Make(20, 8, 72, 2, 0.1, 0.0, 0.3);
            Assert.True(wide.Offset >= RapidCorridor.MinShare * 20 - 1e-9);
            Assert.True(RapidCorridor.Make(20, 8, 72, 2, 0.9, 0.5, 0.3).Offset < 0);
        }

        [Fact]
        public void Corridor_EasesIn_NoJumpAtBandEnds()
        {
            foreach (var c in Many())
            {
                Assert.Equal(0, c.Centre(c.BandFrom));
                Assert.Equal(0, c.Centre(c.BandTo));
                Assert.Equal(0, c.Centre(c.BandFrom - 3));
                for (double a = 0; a < End(c); a += 0.5)
                    Assert.True(Math.Abs(c.Centre(a + 0.5) - c.Centre(a)) <= 0.55, $"drift at {a}");
            }
        }

        /// <summary>Bed top under the band and ramps (cap + groove, Rivers' arithmetic): under water and never a step over one block.</summary>
        [Fact]
        public void Bed_StaysUnderWater_AndContinuous()
        {
            const int sea = 138, boost = 8, above = 182;
            foreach (var c in Many())
            {
                double rin = c.BandFrom, rout = 16;
                double cap = Rapids.BedCap(boost, above, 1);
                double rIn = Rapids.RisePerBlock(rin, above), rOut = Rapids.RisePerBlock(rout, above);
                int half = (int)c.Half;
                int Top(int a, int s) => Rapids.BedTop(Rapids.BandCap(a, c.BandFrom, c.BandTo, cap, rIn, rOut) + c.GrooveAt(a + 0.5, s) / above, sea, boost, above);
                for (int a = 0; a <= (int)End(c); a++)
                    for (int s = -half; s <= half; s++)
                    {
                        int t = Top(a, s);
                        Assert.True(t <= sea - 2, $"bed {t} at {a},{s}");
                        if (s < half) Assert.InRange(Math.Abs(t - Top(a, s + 1)), 0, 1);
                        if (a < (int)End(c)) Assert.InRange(Math.Abs(t - Top(a + 1, s)), 0, 1);
                    }
            }
        }

        [Fact]
        public void Groove_FollowsTheCorridor()
        {
            var c = RapidCorridor.Make(20, 8, 72, 2, 0.1, 0.8, 0.5);
            double mid = 40, centre = c.Centre(mid);
            Assert.True(centre > 3);
            Assert.Equal(2, c.GrooveAt(mid, centre), 9);
            Assert.Equal(0, c.GrooveAt(mid, centre + RapidCorridor.GrooveHalf));
            Assert.True(c.GrooveAt(mid, 0) < c.GrooveAt(mid, centre));
        }

        [Fact]
        public void CorridorGroove_UsesTheSignedSideOfTheNodeAxis()
        {
            var c = RapidCorridor.Make(20, 8, 72, 2, 0.1, 0.8, 0.5);   // leans to +side (left of Start -> End)
            var info = new DryChannels.Info { Start = new Vector2d(0, 0), End = new Vector2d(0, 200), Corridor = c, CorridorFrom = 10, BankPerBlock = 1 };
            double centre = c.Centre(40);
            // Axis +Z: the left (+side) of it is -X (cross(u, p) = ux * pz - uz * px).
            Assert.Equal(2, DryChannels.CorridorGroove(info, new Vector2d(-centre, 50)), 6);
            Assert.Equal(0, DryChannels.CorridorGroove(info, new Vector2d(centre, 50)), 6);
        }

        [Fact]
        public void RapidZone_SignedSide_MatchesTheNodeConvention()
        {
            var z = new RapidZone(0, 0, 0, 100, 10, 70, 20);
            Assert.True(z.FrameSigned(-5, 40).side > 0);
            Assert.True(z.FrameSigned(5, 40).side < 0);
        }

        [Fact]
        public void Rocks_LaneFollowsCorridor_OppositeSideDenser()
        {
            int denser = 0, total = 0;
            foreach (var c in Many().Where(c => c.Bias != 0 && c.Half >= 10))
            {
                int half = (int)Math.Ceiling(c.Half);
                double from = c.BandFrom;
                int len = (int)Math.Ceiling(c.BandTo - from);
                var g = RapidRocks.Place(len, half, 99 + total, 0.35, row => c.Centre(from + row + 0.5), c.Bias, c.Lane, 8, 8);
                int rocks = 0, corridorSide = 0, otherSide = 0;
                for (int a = 0; a < len; a++)
                {
                    double centre = c.Centre(from + a + 0.5);
                    int run = 0, best = 0;
                    for (int s = 0; s < 2 * half + 1; s++)
                    {
                        int x = s - half;
                        if (RapidRocks.RockFree(x, centre, c.Lane)) Assert.Equal(Rock.None, g[a, s]);
                        if (g[a, s] != Rock.None)
                        {
                            rocks++;
                            if (Math.Sign(x) == c.Bias) corridorSide++; else if (x != 0) otherSide++;
                        }
                        run = g[a, s] == Rock.Boulder ? 0 : run + 1;
                        best = Math.Max(best, run);
                    }
                    Assert.True(best >= 5);
                }
                double share = rocks / (double)g.Length;
                Assert.InRange(share, 0.1, 0.45);
                total++;
                if (otherSide > corridorSide) denser++;
            }
            Assert.True(total > 50);
            Assert.True(denser >= total * 0.95, $"opposite side denser in {denser} of {total}");
        }
    }
}
